import assert from 'node:assert/strict';
import { createHash, randomBytes } from 'node:crypto';
import http from 'node:http';
import net from 'node:net';
import { after, before, describe, it } from 'node:test';
import {
  CLOSE_CODES,
  MAX_BYTES_PER_WINDOW,
  MAX_FRAME_BYTES,
  MAX_FRAMES_PER_WINDOW,
  PAIRED_IDLE_MS,
  RATE_WINDOW_MS,
  READY_MESSAGE,
  Room,
  SOLO_IDLE_MS,
  parseRoomRequest,
} from '../src/room.js';
import worker, { RoomDurableObject } from '../src/worker.js';
import { createRelayServer } from '../local.mjs';

const VALID_ROOM = '1660a02cdfcd9a41465338065b4b6f29068e74bc380b720fc06f87e460106572';

function makeRoomPath(room, role) {
  return `/v1/room/${room}?role=${role}`;
}

function encodeClientFrame(opcode, payload, { fin = true, masked = true } = {}) {
  const data = Buffer.isBuffer(payload) ? payload : Buffer.from(payload);
  const len = data.length;
  const maskFlag = masked ? 0x80 : 0;
  let header;
  if (len < 126) {
    header = Buffer.allocUnsafe(2);
    header[0] = (fin ? 0x80 : 0) | opcode;
    header[1] = maskFlag | len;
  } else if (len < 65536) {
    header = Buffer.allocUnsafe(4);
    header[0] = (fin ? 0x80 : 0) | opcode;
    header[1] = maskFlag | 126;
    header.writeUInt16BE(len, 2);
  } else {
    header = Buffer.allocUnsafe(10);
    header[0] = (fin ? 0x80 : 0) | opcode;
    header[1] = maskFlag | 127;
    header.writeBigUInt64BE(BigInt(len), 2);
  }
  if (!masked) {
    return Buffer.concat([header, data]);
  }
  const mask = randomBytes(4);
  const out = Buffer.allocUnsafe(len);
  for (let i = 0; i < len; i += 1) {
    out[i] = data[i] ^ mask[i & 3];
  }
  return Buffer.concat([header, mask, out]);
}

function httpRequest(port, method, path) {
  return new Promise((resolve, reject) => {
    const req = http.request({ host: '127.0.0.1', port, method, path }, (res) => {
      res.resume();
      res.on('end', () => resolve({ status: res.statusCode, headers: res.headers }));
    });
    req.on('error', reject);
    req.end();
  });
}

function connectWs(port, path) {
  return new Promise((resolve, reject) => {
    const socket = net.connect(port, '127.0.0.1');
    const key = randomBytes(16).toString('base64');
    let upgraded = false;
    let raw = Buffer.alloc(0);
    const frames = [];
    const waiters = [];
    let closeCode = null;
    let closeResolved = false;
    let resolveClose;
    const closedPromise = new Promise((done) => {
      resolveClose = (code) => {
        if (!closeResolved) {
          closeResolved = true;
          done(code);
        }
      };
    });

    function pushFrame(frame) {
      if (waiters.length > 0) {
        waiters.shift()(frame);
      } else {
        frames.push(frame);
      }
    }

    function parseServerFrames() {
      let offset = 0;
      while (raw.length - offset >= 2) {
        const b0 = raw[offset];
        const b1 = raw[offset + 1];
        const opcode = b0 & 0x0f;
        const len7 = b1 & 0x7f;
        let headerLen = 2;
        let payloadLen;
        if (len7 < 126) {
          payloadLen = len7;
        } else if (len7 === 126) {
          if (raw.length - offset < 4) {
            break;
          }
          payloadLen = raw.readUInt16BE(offset + 2);
          headerLen = 4;
        } else {
          if (raw.length - offset < 10) {
            break;
          }
          payloadLen = Number(raw.readBigUInt64BE(offset + 2));
          headerLen = 10;
        }
        if (raw.length - offset < headerLen + payloadLen) {
          break;
        }
        const payload = Buffer.from(raw.subarray(offset + headerLen, offset + headerLen + payloadLen));
        offset += headerLen + payloadLen;
        if (opcode === 0x8) {
          closeCode = payload.length >= 2 ? payload.readUInt16BE(0) : null;
          resolveClose(closeCode);
          socket.end();
          continue;
        }
        pushFrame({
          opcode,
          data: payload,
          text: opcode === 0x1 ? payload.toString('utf8') : null,
        });
      }
      raw = offset === 0 ? raw : offset >= raw.length ? Buffer.alloc(0) : raw.subarray(offset);
    }

    const client = {
      status: 101,
      sendBinary(payload) {
        socket.write(encodeClientFrame(0x2, payload));
      },
      sendText(text) {
        socket.write(encodeClientFrame(0x1, Buffer.from(text, 'utf8')));
      },
      sendPing(payload) {
        socket.write(encodeClientFrame(0x9, payload));
      },
      sendRaw(opcode, payload, options) {
        socket.write(encodeClientFrame(opcode, payload, options));
      },
      sendClose(code = 1000) {
        const payload = Buffer.allocUnsafe(2);
        payload.writeUInt16BE(code, 0);
        socket.end(encodeClientFrame(0x8, payload));
      },
      nextFrame() {
        if (frames.length > 0) {
          return Promise.resolve(frames.shift());
        }
        return new Promise((done, fail) => {
          const timer = setTimeout(() => fail(new Error('Timed out waiting for frame')), 5000);
          waiters.push((frame) => {
            clearTimeout(timer);
            done(frame);
          });
        });
      },
      waitForClose() {
        return new Promise((done, fail) => {
          const timer = setTimeout(() => fail(new Error('Timed out waiting for close')), 5000);
          closedPromise.then((code) => {
            clearTimeout(timer);
            done(code);
          });
        });
      },
    };

    socket.on('connect', () => {
      socket.write(
        `GET ${path} HTTP/1.1\r\n`
        + `Host: 127.0.0.1:${port}\r\n`
        + 'Upgrade: websocket\r\n'
        + 'Connection: Upgrade\r\n'
        + `Sec-WebSocket-Key: ${key}\r\n`
        + 'Sec-WebSocket-Version: 13\r\n\r\n',
      );
    });

    socket.on('data', (chunk) => {
      raw = raw.length ? Buffer.concat([raw, chunk]) : chunk;
      if (!upgraded) {
        const boundary = raw.indexOf('\r\n\r\n');
        if (boundary === -1) {
          return;
        }
        const headText = raw.subarray(0, boundary).toString('utf8');
        raw = raw.subarray(boundary + 4);
        const lines = headText.split('\r\n');
        const status = Number(lines[0].split(' ')[1]);
        if (status !== 101) {
          socket.destroy();
          resolve({ status });
          return;
        }
        const expectedAccept = createHash('sha1')
          .update(`${key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11`)
          .digest('base64');
        const acceptLine = lines.find((line) => line.toLowerCase().startsWith('sec-websocket-accept:'));
        assert.equal(acceptLine?.split(':')[1]?.trim(), expectedAccept);
        upgraded = true;
        parseServerFrames();
        resolve(client);
        return;
      }
      parseServerFrames();
    });

    socket.on('close', () => {
      resolveClose(closeCode);
    });

    socket.on('error', (error) => {
      if (!upgraded) {
        reject(error);
      } else {
        resolveClose(closeCode);
      }
    });
  });
}

class MockDoSocket {
  constructor() {
    this.readyState = 1;
    this.attachment = null;
    this.sent = [];
    this.closedCode = null;
  }

  serializeAttachment(value) {
    this.attachment = structuredClone(value);
  }

  deserializeAttachment() {
    return this.attachment === null ? null : structuredClone(this.attachment);
  }

  send(data) {
    this.sent.push(data);
  }

  close(code = 1000) {
    this.readyState = 3;
    this.closedCode = code;
  }
}

function createMockDoContext() {
  const state = {
    accepted: [],
    alarm: null,
    failSetAlarm: false,
    counts: { getAlarm: 0, setAlarm: 0, deleteAlarm: 0 },
  };
  state.ctx = {
    acceptWebSocket(ws, tags) {
      ws.tags = tags;
      state.accepted.push(ws);
    },
    getWebSockets() {
      return state.accepted.filter((ws) => ws.readyState !== 3);
    },
    storage: {
      async getAlarm() {
        state.counts.getAlarm += 1;
        return state.alarm;
      },
      async setAlarm(time) {
        state.counts.setAlarm += 1;
        if (state.failSetAlarm) {
          throw new Error('alarm write failed');
        }
        state.alarm = time;
      },
      async deleteAlarm() {
        state.counts.deleteAlarm += 1;
        state.alarm = null;
      },
      async put() {
        throw new Error('storage.put must not be called');
      },
    },
  };
  return state;
}

async function withWorkerGlobals(fn) {
  const RealResponse = globalThis.Response;
  const RealWebSocketPair = globalThis.WebSocketPair;
  globalThis.WebSocketPair = class {
    constructor() {
      this[0] = new MockDoSocket();
      this[1] = new MockDoSocket();
    }
  };
  globalThis.Response = class {
    constructor(body, init = {}) {
      if (init.status === 101) {
        return { status: 101, webSocket: init.webSocket };
      }
      return new RealResponse(body, init);
    }
  };
  try {
    return await fn();
  } finally {
    globalThis.Response = RealResponse;
    if (RealWebSocketPair === undefined) {
      delete globalThis.WebSocketPair;
    } else {
      globalThis.WebSocketPair = RealWebSocketPair;
    }
  }
}

describe('parseRoomRequest', () => {
  it('accepts valid 64 lowercase hex rooms for phone and pc roles', () => {
    assert.deepEqual(
      parseRoomRequest(makeRoomPath(VALID_ROOM, 'phone')),
      { room: VALID_ROOM, role: 'phone' },
    );
    assert.deepEqual(
      parseRoomRequest(`https://relay.example.com${makeRoomPath(VALID_ROOM, 'pc')}`),
      { room: VALID_ROOM, role: 'pc' },
    );
  });

  it('rejects invalid paths, room ids, and roles', () => {
    const invalid = [
      `/v1/room/${VALID_ROOM.toUpperCase()}?role=phone`,
      `/v1/room/${VALID_ROOM.slice(0, 63)}?role=phone`,
      `/v1/room/${VALID_ROOM}0?role=phone`,
      `/v1/room/${'g'.repeat(64)}?role=phone`,
      `/v2/room/${VALID_ROOM}?role=phone`,
      `/v1/room/${VALID_ROOM}/?role=phone`,
      `/v1/room/${VALID_ROOM}/extra?role=phone`,
      `//evil.example/v1/room/${VALID_ROOM}?role=phone`,
      `/v1/room/${VALID_ROOM}`,
      `/v1/room/${VALID_ROOM}?role=tablet`,
      `/v1/room/${VALID_ROOM}?role=PC`,
      `/v1/room/${VALID_ROOM}?role=phone&role=pc`,
      `/v1/room/${VALID_ROOM}?role=phone&extra=1`,
      `/v1/room/${VALID_ROOM}?role=phone#frag`,
    ];
    for (const candidate of invalid) {
      assert.equal(parseRoomRequest(candidate), null, candidate);
    }
  });
});

describe('Room state machine', () => {
  it('pairs phone and pc in either order and sends ready to both', () => {
    for (const [firstRole, secondRole] of [['phone', 'pc'], ['pc', 'phone']]) {
      const room = new Room();
      assert.deepEqual(room.attach('s1', firstRole, 1000), []);
      assert.equal(room.nextDeadline(), 1000 + SOLO_IDLE_MS);
      assert.deepEqual(room.attach('s2', secondRole, 2000), [
        { type: 'ready', socketId: 's1', payload: READY_MESSAGE },
        { type: 'ready', socketId: 's2', payload: READY_MESSAGE },
      ]);
      assert.equal(room.nextDeadline(), 2000 + PAIRED_IDLE_MS);
    }
  });

  it('forwards binary frames in both directions up to exact 64 KiB', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    room.attach('c1', 'pc', 10);
    assert.deepEqual(room.frame('p1', 0, false, 20), [{ type: 'forward', socketId: 'c1' }]);
    assert.deepEqual(room.frame('c1', MAX_FRAME_BYTES, false, 30), [{ type: 'forward', socketId: 'p1' }]);
  });

  it('closes with 1009 on frames over 64 KiB and closes paired peer with 1001', () => {
    const solo = new Room();
    solo.attach('p1', 'phone', 0);
    assert.deepEqual(solo.frame('p1', MAX_FRAME_BYTES + 1, false, 10), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.MESSAGE_TOO_BIG },
    ]);
    assert.equal(solo.nextDeadline(), null);

    const paired = new Room();
    paired.attach('p1', 'phone', 0);
    paired.attach('c1', 'pc', 10);
    assert.deepEqual(paired.frame('p1', MAX_FRAME_BYTES + 1, false, 20), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.MESSAGE_TOO_BIG },
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.PEER_CLOSED },
    ]);
    assert.equal(paired.nextDeadline(), null);
  });

  it('closes with 1003 on client text frames both alone and paired', () => {
    const solo = new Room();
    solo.attach('p1', 'phone', 0);
    assert.deepEqual(solo.frame('p1', 5, true, 10), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.UNSUPPORTED_DATA },
    ]);

    const paired = new Room();
    paired.attach('p1', 'phone', 0);
    paired.attach('c1', 'pc', 10);
    assert.deepEqual(paired.frame('c1', 5, true, 20), [
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.UNSUPPORTED_DATA },
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.PEER_CLOSED },
    ]);
  });

  it('closes with 1002 on binary frame before ready', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    assert.deepEqual(room.frame('p1', 16, false, 10), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.PROTOCOL_ERROR },
    ]);
    assert.equal(room.nextDeadline(), null);
  });

  it('replaces a waiting socket with 4001 and ignores its late close event', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    assert.deepEqual(room.attach('p2', 'phone', 5000), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.REPLACED },
    ]);
    assert.equal(room.nextDeadline(), 5000 + SOLO_IDLE_MS);
    assert.deepEqual(room.close('p1'), []);
    assert.deepEqual(room.attach('c1', 'pc', 6000), [
      { type: 'ready', socketId: 'p2', payload: READY_MESSAGE },
      { type: 'ready', socketId: 'c1', payload: READY_MESSAGE },
    ]);
  });

  it('replaces a paired role with 4001 and closes the old peer with 1001 so no socket is reused', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    room.attach('c1', 'pc', 10);
    assert.deepEqual(room.attach('p2', 'phone', 20), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.REPLACED },
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.PEER_CLOSED },
    ]);
    assert.equal(room.nextDeadline(), 20 + SOLO_IDLE_MS);
    assert.deepEqual(room.attach('c2', 'pc', 30), [
      { type: 'ready', socketId: 'p2', payload: READY_MESSAGE },
      { type: 'ready', socketId: 'c2', payload: READY_MESSAGE },
    ]);
  });

  it('closes peer with 1001 when one side closes and requires two new sockets for the next session', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    room.attach('c1', 'pc', 10);
    assert.deepEqual(room.close('p1'), [
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.PEER_CLOSED },
    ]);
    assert.equal(room.nextDeadline(), null);
    assert.deepEqual(room.close('c1'), []);
    assert.deepEqual(room.attach('p2', 'phone', 20), []);
    assert.deepEqual(room.attach('c2', 'pc', 30), [
      { type: 'ready', socketId: 'p2', payload: READY_MESSAGE },
      { type: 'ready', socketId: 'c2', payload: READY_MESSAGE },
    ]);
  });

  it('enforces the 600 frames per 2 second sliding window per socket with 4029', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    room.attach('c1', 'pc', 0);
    for (let i = 0; i < 300; i += 1) {
      assert.deepEqual(room.frame('p1', 1, false, 1000), [{ type: 'forward', socketId: 'c1' }]);
    }
    for (let i = 0; i < MAX_FRAMES_PER_WINDOW; i += 1) {
      assert.deepEqual(room.frame('c1', 1, false, 1000), [{ type: 'forward', socketId: 'p1' }]);
    }
    for (let i = 0; i < 300; i += 1) {
      assert.deepEqual(room.frame('p1', 1, false, 2000), [{ type: 'forward', socketId: 'c1' }]);
    }
    assert.deepEqual(room.frame('p1', 1, false, 2999), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.RATE_LIMIT },
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.PEER_CLOSED },
    ]);

    const sliding = new Room();
    sliding.attach('p2', 'phone', 0);
    sliding.attach('c2', 'pc', 0);
    for (let i = 0; i < MAX_FRAMES_PER_WINDOW; i += 1) {
      assert.deepEqual(sliding.frame('p2', 1, false, 1000), [{ type: 'forward', socketId: 'c2' }]);
    }
    assert.deepEqual(sliding.frame('p2', 1, false, 1000 + RATE_WINDOW_MS), [
      { type: 'forward', socketId: 'c2' },
    ]);
  });

  it('enforces the 2 MiB per 2 second sliding window with 4029', () => {
    const room = new Room();
    room.attach('p1', 'phone', 0);
    room.attach('c1', 'pc', 0);
    const fullFrames = MAX_BYTES_PER_WINDOW / MAX_FRAME_BYTES;
    for (let i = 0; i < fullFrames; i += 1) {
      assert.deepEqual(room.frame('p1', MAX_FRAME_BYTES, false, 1000), [
        { type: 'forward', socketId: 'c1' },
      ]);
    }
    assert.deepEqual(room.frame('p1', 1, false, 1000 + RATE_WINDOW_MS - 1), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.RATE_LIMIT },
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.PEER_CLOSED },
    ]);

    const sliding = new Room();
    sliding.attach('p2', 'phone', 0);
    sliding.attach('c2', 'pc', 0);
    for (let i = 0; i < fullFrames; i += 1) {
      assert.deepEqual(sliding.frame('p2', MAX_FRAME_BYTES, false, 1000), [
        { type: 'forward', socketId: 'c2' },
      ]);
    }
    assert.deepEqual(sliding.frame('p2', MAX_FRAME_BYTES, false, 1000 + RATE_WINDOW_MS), [
      { type: 'forward', socketId: 'c2' },
    ]);
  });

  it('closes a solo socket after 10 minutes with 4008', () => {
    const room = new Room();
    room.attach('p1', 'phone', 1000);
    assert.deepEqual(room.tick(1000 + SOLO_IDLE_MS - 1), []);
    assert.deepEqual(room.tick(1000 + SOLO_IDLE_MS), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.IDLE },
    ]);
    assert.equal(room.nextDeadline(), null);
  });

  it('closes a paired room after 150 seconds of silence with 4008 and resets on activity', () => {
    const idle = new Room();
    idle.attach('p0', 'phone', 1000);
    idle.attach('c0', 'pc', 2000);
    assert.deepEqual(idle.tick(2000 + PAIRED_IDLE_MS - 1), []);
    assert.deepEqual(idle.tick(2000 + PAIRED_IDLE_MS), [
      { type: 'close', socketId: 'p0', code: CLOSE_CODES.IDLE },
      { type: 'close', socketId: 'c0', code: CLOSE_CODES.IDLE },
    ]);
    assert.equal(idle.nextDeadline(), null);

    const active = new Room();
    active.attach('p1', 'phone', 1000);
    active.attach('c1', 'pc', 2000);
    assert.deepEqual(active.frame('p1', 12, false, 100000), [{ type: 'forward', socketId: 'c1' }]);
    assert.deepEqual(active.tick(2000 + PAIRED_IDLE_MS), []);
    assert.equal(active.nextDeadline(), 100000 + PAIRED_IDLE_MS);
    assert.deepEqual(active.tick(100000 + PAIRED_IDLE_MS - 1), []);
    assert.deepEqual(active.tick(100000 + PAIRED_IDLE_MS), [
      { type: 'close', socketId: 'p1', code: CLOSE_CODES.IDLE },
      { type: 'close', socketId: 'c1', code: CLOSE_CODES.IDLE },
    ]);
    assert.equal(active.nextDeadline(), null);
  });

  it('restores solo and paired state from hibernation attachments', () => {
    const solo = Room.restore([
      { id: 'p1', role: 'phone', connectedAt: 500, ready: false, lastActivityAt: null },
    ]);
    assert.equal(solo.nextDeadline(), 500 + SOLO_IDLE_MS);

    const paired = Room.restore([
      { id: 'p1', role: 'phone', connectedAt: 500, ready: true, lastActivityAt: 9000 },
      { id: 'c1', role: 'pc', connectedAt: 1000, ready: true, lastActivityAt: 1000 },
    ]);
    assert.equal(paired.nextDeadline(), 9000 + PAIRED_IDLE_MS);
    assert.deepEqual(paired.frame('c1', 4, false, 12000), [{ type: 'forward', socketId: 'p1' }]);
  });
});

describe('Cloudflare Worker and RoomDurableObject', () => {
  it('validates method, path, role, and Upgrade header before touching Durable Objects', () => {
    let touched = false;
    const env = {
      ROOMS: {
        idFromName() {
          touched = true;
          return 'id';
        },
        get() {
          touched = true;
          return { fetch: () => new Response('ok') };
        },
      },
    };

    const badRequests = [
      new Request(`https://relay.example/v1/room/nothex?role=phone`, {
        headers: { Upgrade: 'websocket' },
      }),
      new Request(`https://relay.example/v1/room/${VALID_ROOM}?role=other`, {
        headers: { Upgrade: 'websocket' },
      }),
      new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`, {
        method: 'POST',
        headers: { Upgrade: 'websocket' },
      }),
    ];
    for (const req of badRequests) {
      assert.equal(worker.fetch(req, env).status, 400);
    }
    assert.equal(
      worker.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`), env).status,
      426,
    );
    assert.equal(touched, false);
  });

  it('routes valid upgrades to the room Durable Object by room id', () => {
    let seenRoom = null;
    const env = {
      ROOMS: {
        idFromName(name) {
          seenRoom = name;
          return `id:${name}`;
        },
        get(id) {
          assert.equal(id, `id:${VALID_ROOM}`);
          return { fetch: () => new Response(null, { status: 200 }) };
        },
      },
    };
    const res = worker.fetch(
      new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`, {
        headers: { Upgrade: 'websocket' },
      }),
      env,
    );
    assert.equal(res.status, 200);
    assert.equal(seenRoom, VALID_ROOM);
  });

  it('pairs, hibernates, forwards frames, fires idle alarms, and stores nothing', async () => {
    await withWorkerGlobals(async () => {
      const realNow = Date.now;
      let now = 10000;
      Date.now = () => now;
      try {
        const state = createMockDoContext();

        const first = new RoomDurableObject(state.ctx, {});
        const r1 = await first.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
        assert.equal(r1.status, 101);
        assert.equal(state.alarm, 10000 + SOLO_IDLE_MS);
        assert.equal(state.counts.getAlarm, 1);
        assert.equal(state.counts.setAlarm, 1);
        assert.equal(state.counts.deleteAlarm, 0);

        now = 20000;
        const wokeForSecond = new RoomDurableObject(state.ctx, {});
        const r2 = await wokeForSecond.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
        assert.equal(r2.status, 101);
        assert.equal(state.alarm, 20000 + PAIRED_IDLE_MS);
        assert.equal(state.counts.getAlarm, 2);
        assert.equal(state.counts.setAlarm, 2);
        const [phoneWs, pcWs] = state.accepted;
        assert.deepEqual(phoneWs.sent, [READY_MESSAGE]);
        assert.deepEqual(pcWs.sent, [READY_MESSAGE]);

        now = 70000;
        const wokeForMessage = new RoomDurableObject(state.ctx, {});
        const payload = new Uint8Array([1, 2, 3, 4]).buffer;
        await wokeForMessage.webSocketMessage(phoneWs, payload);
        assert.equal(pcWs.sent.length, 2);
        assert.deepEqual(new Uint8Array(pcWs.sent[1]), new Uint8Array([1, 2, 3, 4]));
        assert.equal(state.counts.getAlarm, 3);
        assert.equal(state.counts.setAlarm, 2);

        now = 20000 + PAIRED_IDLE_MS;
        state.alarm = null;
        const wokeForEarlyAlarm = new RoomDurableObject(state.ctx, {});
        await wokeForEarlyAlarm.alarm();
        assert.equal(phoneWs.closedCode, null);
        assert.equal(pcWs.closedCode, null);
        assert.equal(state.alarm, 70000 + PAIRED_IDLE_MS);
        assert.equal(state.counts.setAlarm, 3);

        now = 70000 + PAIRED_IDLE_MS;
        state.alarm = null;
        const wokeForIdleAlarm = new RoomDurableObject(state.ctx, {});
        await wokeForIdleAlarm.alarm();
        assert.equal(phoneWs.closedCode, CLOSE_CODES.IDLE);
        assert.equal(pcWs.closedCode, CLOSE_CODES.IDLE);
        assert.equal(state.alarm, null);
        assert.equal(state.counts.deleteAlarm, 0);
      } finally {
        Date.now = realNow;
      }
    });
  });

  it('closes the remaining peer with 1001 and deletes the alarm on hibernated close', async () => {
    await withWorkerGlobals(async () => {
      const state = createMockDoContext();
      const paired = new RoomDurableObject(state.ctx, {});
      await paired.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      await paired.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
      const [phoneWs, pcWs] = state.accepted;
      assert.notEqual(state.alarm, null);

      phoneWs.readyState = 3;
      const wokeForClose = new RoomDurableObject(state.ctx, {});
      await wokeForClose.webSocketClose(phoneWs, 1005);
      assert.equal(pcWs.closedCode, CLOSE_CODES.PEER_CLOSED);
      assert.equal(state.alarm, null);
      assert.equal(state.counts.deleteAlarm, 1);

      const wokeAfterEmpty = new RoomDurableObject(state.ctx, {});
      await wokeAfterEmpty.webSocketClose(pcWs, 1000);
      assert.equal(state.counts.deleteAlarm, 1);
    });
  });

  it('does not rewrite the alarm across hibernated wakes while the stored alarm is still valid', async () => {
    await withWorkerGlobals(async () => {
      const realNow = Date.now;
      let now = 1000;
      Date.now = () => now;
      try {
        const state = createMockDoContext();
        const initial = new RoomDurableObject(state.ctx, {});
        await initial.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
        await initial.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
        const [phoneWs, pcWs] = state.accepted;
        assert.equal(state.alarm, 1000 + PAIRED_IDLE_MS);
        assert.equal(state.counts.getAlarm, 1);
        assert.equal(state.counts.setAlarm, 2);
        assert.equal(state.counts.deleteAlarm, 0);

        now = 46000;
        await new RoomDurableObject(state.ctx, {}).webSocketMessage(phoneWs, new Uint8Array([1]).buffer);
        assert.equal(pcWs.sent.length, 2);
        assert.equal(state.counts.getAlarm, 2);
        assert.equal(state.counts.setAlarm, 2);
        assert.equal(state.counts.deleteAlarm, 0);

        now = 91000;
        await new RoomDurableObject(state.ctx, {}).webSocketMessage(pcWs, new Uint8Array([2]).buffer);
        assert.equal(phoneWs.sent.length, 2);
        assert.equal(state.counts.getAlarm, 3);
        assert.equal(state.counts.setAlarm, 2);
        assert.equal(state.counts.deleteAlarm, 0);

        now = 136000;
        await new RoomDurableObject(state.ctx, {}).webSocketMessage(phoneWs, new Uint8Array([3]).buffer);
        assert.equal(pcWs.sent.length, 3);
        assert.equal(state.counts.getAlarm, 4);
        assert.equal(state.counts.setAlarm, 2);
        assert.equal(state.counts.deleteAlarm, 0);
        assert.equal(state.alarm, 1000 + PAIRED_IDLE_MS);
      } finally {
        Date.now = realNow;
      }
    });
  });

  it('closes the peer with 1001 and deletes the alarm on webSocketError', async () => {
    await withWorkerGlobals(async () => {
      const state = createMockDoContext();
      const paired = new RoomDurableObject(state.ctx, {});
      await paired.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      await paired.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
      const [phoneWs, pcWs] = state.accepted;

      const wokeForError = new RoomDurableObject(state.ctx, {});
      await wokeForError.webSocketError(phoneWs);
      assert.equal(phoneWs.closedCode, CLOSE_CODES.PEER_CLOSED);
      assert.equal(pcWs.closedCode, CLOSE_CODES.PEER_CLOSED);
      assert.equal(state.alarm, null);
      assert.equal(state.counts.deleteAlarm, 1);
    });
  });

  it('replaces an existing role with 4001 and closes the old peer with 1001 inside the Durable Object', async () => {
    await withWorkerGlobals(async () => {
      const state = createMockDoContext();
      const initial = new RoomDurableObject(state.ctx, {});
      await initial.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      await initial.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));

      const wokeForReplace = new RoomDurableObject(state.ctx, {});
      const r3 = await wokeForReplace.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      assert.equal(r3.status, 101);
      const [p1, c1, p2] = state.accepted;
      assert.equal(p1.closedCode, CLOSE_CODES.REPLACED);
      assert.equal(c1.closedCode, CLOSE_CODES.PEER_CLOSED);
      assert.equal(p2.closedCode, null);
      assert.deepEqual(p2.sent, []);

      const wokeForRePair = new RoomDurableObject(state.ctx, {});
      const r4 = await wokeForRePair.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
      assert.equal(r4.status, 101);
      const c2 = state.accepted[3];
      assert.deepEqual(p2.sent, [READY_MESSAGE]);
      assert.deepEqual(c2.sent, [READY_MESSAGE]);
    });
  });

  it('closes the new socket with 1011 and the peer with 1001 when setAlarm fails during attach', async () => {
    await withWorkerGlobals(async () => {
      const soloState = createMockDoContext();
      soloState.failSetAlarm = true;
      const soloDo = new RoomDurableObject(soloState.ctx, {});
      const r1 = await soloDo.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      assert.equal(r1.status, 101);
      assert.equal(soloState.accepted[0].closedCode, 1011);

      soloState.failSetAlarm = false;
      await soloDo.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
      assert.deepEqual(soloState.accepted[1].sent, []);

      const pairState = createMockDoContext();
      const pairDo = new RoomDurableObject(pairState.ctx, {});
      await pairDo.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      pairState.failSetAlarm = true;
      const r2 = await pairDo.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'pc')}`));
      assert.equal(r2.status, 101);
      const [phoneWs, pcWs] = pairState.accepted;
      assert.equal(pcWs.closedCode, 1011);
      assert.equal(phoneWs.closedCode, CLOSE_CODES.PEER_CLOSED);

      pairState.failSetAlarm = false;
      await pairDo.fetch(new Request(`https://relay.example${makeRoomPath(VALID_ROOM, 'phone')}`));
      assert.deepEqual(pairState.accepted[2].sent, []);
    });
  });
});

describe('local.mjs loopback server', () => {
  let server;
  let port;

  before(async () => {
    server = createRelayServer();
    await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
    port = server.address().port;
  });

  after(async () => {
    await new Promise((resolve) => server.close(resolve));
  });

  it('binds to 127.0.0.1 and rejects bad requests with 400 and non-upgrade with 426', async () => {
    assert.equal(server.address().address, '127.0.0.1');
    assert.equal((await httpRequest(port, 'GET', '/v1/room/bad?role=phone')).status, 400);
    assert.equal((await httpRequest(port, 'POST', makeRoomPath(VALID_ROOM, 'phone'))).status, 400);
    assert.equal((await httpRequest(port, 'GET', makeRoomPath(VALID_ROOM, 'phone'))).status, 426);
    assert.equal((await connectWs(port, `/v1/room/${VALID_ROOM.toUpperCase()}?role=phone`)).status, 400);
    assert.equal((await connectWs(port, `/v1/room/${VALID_ROOM}?role=wrong`)).status, 400);
  });

  it('pairs two sockets, forwards binary frames unchanged and in order, and answers ping', async () => {
    const room = 'a'.repeat(64);
    const phone = await connectWs(port, makeRoomPath(room, 'phone'));
    const pc = await connectWs(port, makeRoomPath(room, 'pc'));
    assert.equal((await phone.nextFrame()).text, READY_MESSAGE);
    assert.equal((await pc.nextFrame()).text, READY_MESSAGE);

    const small = Buffer.from([0x16, 0x03, 0x01, 0x00, 0x05]);
    const exactMax = randomBytes(MAX_FRAME_BYTES);
    phone.sendBinary(small);
    phone.sendBinary(exactMax);
    const r1 = await pc.nextFrame();
    const r2 = await pc.nextFrame();
    assert.equal(r1.opcode, 0x2);
    assert.deepEqual(r1.data, small);
    assert.equal(r2.opcode, 0x2);
    assert.deepEqual(r2.data, exactMax);

    pc.sendRaw(0x2, Buffer.from([1, 2, 3]), { fin: false });
    pc.sendPing(Buffer.from('hi'));
    pc.sendRaw(0x0, Buffer.from([4, 5]), { fin: true });
    const pong = await pc.nextFrame();
    assert.equal(pong.opcode, 0xa);
    assert.deepEqual(pong.data, Buffer.from('hi'));
    const assembled = await phone.nextFrame();
    assert.equal(assembled.opcode, 0x2);
    assert.deepEqual(assembled.data, Buffer.from([1, 2, 3, 4, 5]));

    phone.sendClose(1000);
    assert.equal(await pc.waitForClose(), CLOSE_CODES.PEER_CLOSED);
    await phone.waitForClose();
  });

  it('enforces 4001 replacement, 1002 before ready, 1003 text, and 1009 oversize over loopback', async () => {
    const rReplace = 'b'.repeat(64);
    const p1 = await connectWs(port, makeRoomPath(rReplace, 'phone'));
    const c1 = await connectWs(port, makeRoomPath(rReplace, 'pc'));
    assert.equal((await p1.nextFrame()).text, READY_MESSAGE);
    assert.equal((await c1.nextFrame()).text, READY_MESSAGE);
    const p2 = await connectWs(port, makeRoomPath(rReplace, 'phone'));
    assert.equal(await p1.waitForClose(), CLOSE_CODES.REPLACED);
    assert.equal(await c1.waitForClose(), CLOSE_CODES.PEER_CLOSED);
    p2.sendBinary(Buffer.from([9]));
    assert.equal(await p2.waitForClose(), CLOSE_CODES.PROTOCOL_ERROR);

    const rText = 'c'.repeat(64);
    const tp = await connectWs(port, makeRoomPath(rText, 'phone'));
    const tc = await connectWs(port, makeRoomPath(rText, 'pc'));
    await tp.nextFrame();
    await tc.nextFrame();
    tp.sendText('hello');
    assert.equal(await tp.waitForClose(), CLOSE_CODES.UNSUPPORTED_DATA);
    assert.equal(await tc.waitForClose(), CLOSE_CODES.PEER_CLOSED);

    const rBig = 'd'.repeat(64);
    const bp = await connectWs(port, makeRoomPath(rBig, 'phone'));
    const bc = await connectWs(port, makeRoomPath(rBig, 'pc'));
    await bp.nextFrame();
    await bc.nextFrame();
    bp.sendBinary(Buffer.alloc(MAX_FRAME_BYTES + 1));
    assert.equal(await bp.waitForClose(), CLOSE_CODES.MESSAGE_TOO_BIG);
    assert.equal(await bc.waitForClose(), CLOSE_CODES.PEER_CLOSED);
  });

  it('enforces 4029 rate limits for both frame count and byte volume over loopback', async () => {
    const rFrames = 'e'.repeat(64);
    const fp = await connectWs(port, makeRoomPath(rFrames, 'phone'));
    const fc = await connectWs(port, makeRoomPath(rFrames, 'pc'));
    await fp.nextFrame();
    await fc.nextFrame();
    const tiny = Buffer.from([1]);
    for (let i = 0; i <= MAX_FRAMES_PER_WINDOW; i += 1) {
      fp.sendBinary(tiny);
    }
    assert.equal(await fp.waitForClose(), CLOSE_CODES.RATE_LIMIT);
    assert.equal(await fc.waitForClose(), CLOSE_CODES.PEER_CLOSED);

    const rBytes = 'f'.repeat(64);
    const bp = await connectWs(port, makeRoomPath(rBytes, 'phone'));
    const bc = await connectWs(port, makeRoomPath(rBytes, 'pc'));
    await bp.nextFrame();
    await bc.nextFrame();
    const full = Buffer.alloc(MAX_FRAME_BYTES);
    const count = MAX_BYTES_PER_WINDOW / MAX_FRAME_BYTES;
    for (let i = 0; i < count; i += 1) {
      bp.sendBinary(full);
    }
    bp.sendBinary(tiny);
    assert.equal(await bp.waitForClose(), CLOSE_CODES.RATE_LIMIT);
    assert.equal(await bc.waitForClose(), CLOSE_CODES.PEER_CLOSED);
  });

  it('rejects unmasked frames and 1-byte close payloads with 1002 and echoes valid close codes', async () => {
    const rUnmasked = '0'.repeat(64);
    const up = await connectWs(port, makeRoomPath(rUnmasked, 'phone'));
    const uc = await connectWs(port, makeRoomPath(rUnmasked, 'pc'));
    await up.nextFrame();
    await uc.nextFrame();
    up.sendRaw(0x2, Buffer.from([1, 2, 3]), { fin: true, masked: false });
    assert.equal(await up.waitForClose(), CLOSE_CODES.PROTOCOL_ERROR);
    assert.equal(await uc.waitForClose(), CLOSE_CODES.PEER_CLOSED);

    const rBadClose = '1'.repeat(64);
    const cp = await connectWs(port, makeRoomPath(rBadClose, 'phone'));
    const cc = await connectWs(port, makeRoomPath(rBadClose, 'pc'));
    await cp.nextFrame();
    await cc.nextFrame();
    cp.sendRaw(0x8, Buffer.from([0x03]), { fin: true, masked: true });
    assert.equal(await cp.waitForClose(), CLOSE_CODES.PROTOCOL_ERROR);
    assert.equal(await cc.waitForClose(), CLOSE_CODES.PEER_CLOSED);

    const rEcho = '2'.repeat(64);
    const ep = await connectWs(port, makeRoomPath(rEcho, 'phone'));
    const ec = await connectWs(port, makeRoomPath(rEcho, 'pc'));
    await ep.nextFrame();
    await ec.nextFrame();
    ep.sendClose(1008);
    assert.equal(await ep.waitForClose(), 1008);
    assert.equal(await ec.waitForClose(), CLOSE_CODES.PEER_CLOSED);
  });

  it('closes with 1009 on a fragmented message whose total exceeds 64 KiB', async () => {
    const rFrag = '3'.repeat(64);
    const fp = await connectWs(port, makeRoomPath(rFrag, 'phone'));
    const fc = await connectWs(port, makeRoomPath(rFrag, 'pc'));
    await fp.nextFrame();
    await fc.nextFrame();
    fp.sendRaw(0x2, Buffer.alloc(40000), { fin: false, masked: true });
    fp.sendRaw(0x0, Buffer.alloc(30000), { fin: true, masked: true });
    assert.equal(await fp.waitForClose(), CLOSE_CODES.MESSAGE_TOO_BIG);
    assert.equal(await fc.waitForClose(), CLOSE_CODES.PEER_CLOSED);
  });
});
