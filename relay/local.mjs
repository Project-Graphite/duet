import { createHash } from 'node:crypto';
import http from 'node:http';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { CLOSE_CODES, MAX_FRAME_BYTES, Room, parseRoomRequest } from './src/room.js';

function encodeFrame(opcode, payload) {
  const data = Buffer.isBuffer(payload) ? payload : Buffer.from(payload);
  const len = data.length;
  let header;
  if (len < 126) {
    header = Buffer.allocUnsafe(2);
    header[0] = 0x80 | opcode;
    header[1] = len;
  } else if (len < 65536) {
    header = Buffer.allocUnsafe(4);
    header[0] = 0x80 | opcode;
    header[1] = 126;
    header.writeUInt16BE(len, 2);
  } else {
    header = Buffer.allocUnsafe(10);
    header[0] = 0x80 | opcode;
    header[1] = 127;
    header.writeBigUInt64BE(BigInt(len), 2);
  }
  return Buffer.concat([header, data]);
}

function createConnection(id, socket, handlers) {
  let buffer = Buffer.alloc(0);
  let closed = false;
  let destroyTimer = null;
  let fragOpcode = 0;
  let fragChunks = [];
  let fragBytes = 0;

  function close(code) {
    if (closed) {
      return;
    }
    closed = true;
    if (!socket.destroyed && socket.writable) {
      const payload = typeof code === 'number' ? Buffer.allocUnsafe(2) : Buffer.alloc(0);
      if (typeof code === 'number') {
        payload.writeUInt16BE(code, 0);
      }
      socket.end(encodeFrame(0x8, payload));
      destroyTimer = setTimeout(() => socket.destroy(), 1000);
      destroyTimer.unref();
    } else if (!socket.destroyed) {
      socket.destroy();
    }
  }

  function protocolError() {
    close(CLOSE_CODES.PROTOCOL_ERROR);
    handlers.onClose(id);
  }

  function consume(chunk) {
    if (closed || !chunk.length) {
      return;
    }
    buffer = buffer.length ? Buffer.concat([buffer, chunk]) : chunk;
    let offset = 0;
    while (!closed && buffer.length - offset >= 2) {
      const b0 = buffer[offset];
      const b1 = buffer[offset + 1];
      const fin = (b0 & 0x80) !== 0;
      const opcode = b0 & 0x0f;
      if ((b0 & 0x70) !== 0 || (b1 & 0x80) === 0) {
        protocolError();
        return;
      }
      const isControl = opcode >= 0x8;
      if (isControl) {
        if (!fin || (opcode !== 0x8 && opcode !== 0x9 && opcode !== 0xa)) {
          protocolError();
          return;
        }
      } else if (opcode === 0x0) {
        if (fragOpcode === 0) {
          protocolError();
          return;
        }
      } else if (opcode === 0x1 || opcode === 0x2) {
        if (fragOpcode !== 0) {
          protocolError();
          return;
        }
      } else {
        protocolError();
        return;
      }
      const len7 = b1 & 0x7f;
      if (isControl && len7 >= 126) {
        protocolError();
        return;
      }
      let headerLen = 2;
      let payloadLen;
      if (len7 < 126) {
        payloadLen = len7;
      } else if (len7 === 126) {
        if (buffer.length - offset < 4) {
          break;
        }
        payloadLen = buffer.readUInt16BE(offset + 2);
        headerLen = 4;
      } else {
        if (buffer.length - offset < 10) {
          break;
        }
        const bigLen = buffer.readBigUInt64BE(offset + 2);
        if (bigLen > BigInt(MAX_FRAME_BYTES)) {
          handlers.onMessage(
            id,
            Buffer.alloc(0),
            MAX_FRAME_BYTES + 1,
            opcode === 0x1 || (opcode === 0x0 && fragOpcode === 0x1),
          );
          return;
        }
        payloadLen = Number(bigLen);
        headerLen = 10;
      }
      if (!isControl && fragBytes + payloadLen > MAX_FRAME_BYTES) {
        handlers.onMessage(
          id,
          Buffer.alloc(0),
          MAX_FRAME_BYTES + 1,
          opcode === 0x1 || (opcode === 0x0 && fragOpcode === 0x1),
        );
        return;
      }
      const frameLen = headerLen + 4 + payloadLen;
      if (buffer.length - offset < frameLen) {
        break;
      }
      const maskOffset = offset + headerLen;
      const dataOffset = maskOffset + 4;
      const payload = Buffer.allocUnsafe(payloadLen);
      for (let i = 0; i < payloadLen; i += 1) {
        payload[i] = buffer[dataOffset + i] ^ buffer[maskOffset + (i & 3)];
      }
      offset += frameLen;
      if (opcode === 0x8) {
        if (payload.length === 1) {
          protocolError();
          return;
        }
        const code = payload.length >= 2 ? payload.readUInt16BE(0) : undefined;
        close(
          (code >= 1000 && code <= 1003)
            || (code >= 1007 && code <= 1011)
            || (code >= 3000 && code <= 4999)
            ? code
            : 1000,
        );
        handlers.onClose(id);
        return;
      }
      if (opcode === 0x9) {
        if (!closed && socket.writable) {
          socket.write(encodeFrame(0xa, payload));
        }
        continue;
      }
      if (opcode === 0xa) {
        continue;
      }
      if (opcode !== 0x0 && fin) {
        handlers.onMessage(id, payload, payload.length, opcode === 0x1);
        continue;
      }
      if (opcode !== 0x0) {
        fragOpcode = opcode;
      }
      fragChunks.push(payload);
      fragBytes += payload.length;
      if (fin) {
        const message = Buffer.concat(fragChunks, fragBytes);
        const isText = fragOpcode === 0x1;
        fragOpcode = 0;
        fragChunks = [];
        fragBytes = 0;
        handlers.onMessage(id, message, message.length, isText);
      }
    }
    buffer = offset === 0 ? buffer : offset >= buffer.length ? Buffer.alloc(0) : buffer.subarray(offset);
  }

  socket.on('data', consume);
  socket.on('close', () => {
    if (destroyTimer) {
      clearTimeout(destroyTimer);
      destroyTimer = null;
    }
    closed = true;
    handlers.onClose(id);
  });
  socket.on('error', () => {
    closed = true;
    socket.destroy();
    handlers.onClose(id);
  });

  return {
    consume,
    close,
    sendText(text) {
      if (!closed && socket.writable) {
        socket.write(encodeFrame(0x1, Buffer.from(text, 'utf8')));
      }
    },
    sendBinary(payload) {
      if (!closed && socket.writable) {
        socket.write(encodeFrame(0x2, payload));
      }
    },
  };
}

export function createRelayServer(options = {}) {
  const now = options.now ?? Date.now;
  const rooms = new Map();
  let nextSocketId = 0;

  function applyActions(entry, actions, payload) {
    for (const action of actions) {
      const target = entry.sockets.get(action.socketId);
      if (!target) {
        continue;
      }
      if (action.type === 'ready') {
        target.sendText(action.payload);
      } else if (action.type === 'forward') {
        target.sendBinary(payload);
      } else if (action.type === 'close') {
        entry.sockets.delete(action.socketId);
        target.close(action.code);
      }
    }
  }

  function syncTimer(roomName, entry) {
    const deadline = entry.room.nextDeadline();
    if (deadline === null) {
      if (entry.timer) {
        clearTimeout(entry.timer);
        entry.timer = null;
        entry.timerDeadline = null;
      }
      if (entry.sockets.size === 0 && rooms.get(roomName) === entry) {
        rooms.delete(roomName);
      }
      return;
    }
    if (!entry.timer || deadline < entry.timerDeadline) {
      if (entry.timer) {
        clearTimeout(entry.timer);
      }
      entry.timerDeadline = deadline;
      entry.timer = setTimeout(() => {
        entry.timer = null;
        entry.timerDeadline = null;
        applyActions(entry, entry.room.tick(now()), null);
        syncTimer(roomName, entry);
      }, Math.max(0, deadline - now()));
      entry.timer.unref();
    }
  }

  const server = http.createServer((req, res) => {
    if (req.method !== 'GET' || !parseRoomRequest(req.url)) {
      res.writeHead(400);
      res.end();
      return;
    }
    res.writeHead(426, { Upgrade: 'websocket' });
    res.end();
  });

  server.on('upgrade', (req, socket, head) => {
    const parsed = req.method === 'GET' ? parseRoomRequest(req.url) : null;
    const key = typeof req.headers['sec-websocket-key'] === 'string' ? req.headers['sec-websocket-key'].trim() : '';
    if (
      !parsed
      || (req.headers.upgrade || '').toLowerCase() !== 'websocket'
      || !key
      || req.headers['sec-websocket-version'] !== '13'
    ) {
      socket.on('error', () => socket.destroy());
      socket.end('HTTP/1.1 400 Bad Request\r\nConnection: close\r\nContent-Length: 0\r\n\r\n');
      return;
    }
    socket.setNoDelay(true);
    socket.write(
      'HTTP/1.1 101 Switching Protocols\r\n'
      + 'Upgrade: websocket\r\n'
      + 'Connection: Upgrade\r\n'
      + `Sec-WebSocket-Accept: ${createHash('sha1').update(`${key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11`).digest('base64')}\r\n\r\n`,
    );
    let entry = rooms.get(parsed.room);
    if (!entry) {
      entry = {
        room: new Room(),
        sockets: new Map(),
        timer: null,
        timerDeadline: null,
      };
      rooms.set(parsed.room, entry);
    }
    nextSocketId += 1;
    const id = String(nextSocketId);
    const conn = createConnection(id, socket, {
      onMessage(socketId, payload, size, isText) {
        applyActions(entry, entry.room.frame(socketId, size, isText, now()), payload);
        syncTimer(parsed.room, entry);
      },
      onClose(socketId) {
        entry.sockets.delete(socketId);
        applyActions(entry, entry.room.close(socketId), null);
        syncTimer(parsed.room, entry);
      },
    });
    entry.sockets.set(id, conn);
    applyActions(entry, entry.room.attach(id, parsed.role, now()), null);
    syncTimer(parsed.room, entry);
    if (head && head.length > 0) {
      conn.consume(head);
    }
  });

  const stopServer = server.close.bind(server);
  server.close = (callback) => {
    for (const entry of rooms.values()) {
      if (entry.timer) {
        clearTimeout(entry.timer);
      }
      for (const conn of entry.sockets.values()) {
        conn.close(CLOSE_CODES.PEER_CLOSED);
      }
    }
    rooms.clear();
    return stopServer(callback);
  };

  return server;
}

if (
  process.argv[1]
  && (process.platform === 'win32'
    ? resolve(process.argv[1]).toLowerCase() === fileURLToPath(import.meta.url).toLowerCase()
    : resolve(process.argv[1]) === fileURLToPath(import.meta.url))
) {
  const port = process.argv[2] === undefined ? 8787 : Number(process.argv[2]);
  if (!Number.isInteger(port) || port < 0 || port > 65535) {
    process.stderr.write('Usage: node relay/local.mjs <port>\n');
    process.exit(1);
  }
  const server = createRelayServer();
  server.listen(port, '127.0.0.1', () => {
    process.stdout.write(`ws://127.0.0.1:${server.address().port}\n`);
  });
  process.on('SIGINT', () => server.close());
  process.on('SIGTERM', () => server.close());
}
