import { CLOSE_CODES, Room, parseRoomRequest } from './room.js';

export default {
  fetch(request, env) {
    if (request.method !== 'GET') {
      return new Response(null, { status: 400 });
    }
    const parsed = parseRoomRequest(request.url);
    if (!parsed) {
      return new Response(null, { status: 400 });
    }
    if ((request.headers.get('Upgrade') || '').toLowerCase() !== 'websocket') {
      return new Response(null, {
        status: 426,
        headers: { Upgrade: 'websocket' },
      });
    }
    return env.ROOMS.get(env.ROOMS.idFromName(parsed.room)).fetch(request);
  },
};

export class RoomDurableObject {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    this.room = null;
    this.sockets = null;
    this.meta = null;
    this.lastSyncedActivity = 0;
    this.scheduledAlarm = null;
    this.loadingState = null;
  }

  async ensureState() {
    if (this.room !== null) {
      return;
    }
    if (!this.loadingState) {
      this.loadingState = (async () => {
        const storedAlarm = await this.ctx.storage.getAlarm();
        this.scheduledAlarm = typeof storedAlarm === 'number' ? storedAlarm : null;
        this.sockets = new Map();
        this.meta = new Map();
        const live = [];
        for (const ws of this.ctx.getWebSockets()) {
          const info = ws.deserializeAttachment();
          if (!info || info.closed) {
            continue;
          }
          live.push({ ws, info });
        }
        if (live.length === 1 && live[0].info.ready) {
          this.closeSocket(live[0].ws, live[0].info, CLOSE_CODES.PEER_CLOSED);
          this.room = new Room();
          return;
        }
        for (const { ws, info } of live) {
          this.sockets.set(info.id, ws);
          this.meta.set(info.id, info);
        }
        this.room = Room.restore(live.map(({ info }) => info));
        this.lastSyncedActivity = this.room.lastActivityAt ?? 0;
      })();
    }
    try {
      await this.loadingState;
    } finally {
      if (this.room === null) {
        this.loadingState = null;
      }
    }
  }

  getInfo(ws) {
    const stored = ws.deserializeAttachment();
    if (!stored) {
      return null;
    }
    return this.meta.get(stored.id) ?? stored;
  }

  async fetch(request) {
    const parsed = parseRoomRequest(request.url);
    if (!parsed) {
      return new Response(null, { status: 400 });
    }
    await this.ensureState();
    const [client, server] = Object.values(new WebSocketPair());
    const id = crypto.randomUUID();
    const now = Date.now();
    const info = {
      id,
      role: parsed.role,
      connectedAt: now,
      ready: false,
      lastActivityAt: null,
      closed: false,
    };
    this.ctx.acceptWebSocket(server, [parsed.role]);
    server.serializeAttachment(info);
    this.sockets.set(id, server);
    this.meta.set(id, info);
    this.applyActions(this.room.attach(id, parsed.role, now), null, now);
    try {
      await this.syncAlarm();
    } catch {
      if (!info.closed) {
        this.closeSocket(server, info, 1011);
        this.applyActions(this.room.close(id), null, now);
      }
    }
    return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(ws, message) {
    await this.ensureState();
    const info = this.getInfo(ws);
    if (!info || info.closed || !this.sockets.has(info.id)) {
      return;
    }
    const isText = typeof message === 'string';
    const size = isText ? new TextEncoder().encode(message).byteLength : message.byteLength;
    const now = Date.now();
    this.applyActions(this.room.frame(info.id, size, isText, now), message, now);
    await this.syncAlarm();
  }

  async webSocketClose(ws, code) {
    await this.ensureState();
    const info = this.getInfo(ws);
    if (info && !info.closed) {
      this.closeSocket(
        ws,
        info,
        (code >= 1000 && code <= 1003)
          || (code >= 1007 && code <= 1011)
          || (code >= 3000 && code <= 4999)
          ? code
          : 1000,
      );
      this.applyActions(this.room.close(info.id), null, Date.now());
    }
    await this.syncAlarm();
  }

  async webSocketError(ws) {
    await this.ensureState();
    const info = this.getInfo(ws);
    if (info && !info.closed) {
      this.closeSocket(ws, info, CLOSE_CODES.PEER_CLOSED);
      this.applyActions(this.room.close(info.id), null, Date.now());
    }
    await this.syncAlarm();
  }

  async alarm() {
    await this.ensureState();
    this.scheduledAlarm = null;
    const now = Date.now();
    this.applyActions(this.room.tick(now), null, now);
    await this.syncAlarm();
  }

  applyActions(actions, payload, now) {
    for (const action of actions) {
      const ws = this.sockets.get(action.socketId);
      const info = this.meta.get(action.socketId);
      if (!ws || !info) {
        continue;
      }
      if (action.type === 'ready') {
        info.ready = true;
        info.lastActivityAt = now;
        ws.serializeAttachment(info);
        this.lastSyncedActivity = now;
        if (!this.sendOrClose(ws, info, action.payload, now)) {
          return;
        }
      } else if (action.type === 'forward') {
        if (!this.sendOrClose(ws, info, payload, now)) {
          return;
        }
        if (now - this.lastSyncedActivity >= 1000) {
          info.lastActivityAt = now;
          ws.serializeAttachment(info);
          this.lastSyncedActivity = now;
        }
      } else if (action.type === 'close') {
        this.closeSocket(ws, info, action.code);
      }
    }
  }

  sendOrClose(ws, info, data, now) {
    try {
      ws.send(data);
      return true;
    } catch {
      this.closeSocket(ws, info, CLOSE_CODES.PEER_CLOSED);
      this.applyActions(this.room.close(info.id), null, now);
      return false;
    }
  }

  closeSocket(ws, info, code) {
    this.sockets.delete(info.id);
    this.meta.delete(info.id);
    info.closed = true;
    if (ws.readyState !== 3) {
      ws.serializeAttachment(info);
      ws.close(code);
    }
  }

  async syncAlarm() {
    const deadline = this.room.nextDeadline();
    if (deadline === null) {
      if (this.scheduledAlarm !== null) {
        await this.ctx.storage.deleteAlarm();
        this.scheduledAlarm = null;
      }
      return;
    }
    if (this.scheduledAlarm === null || deadline < this.scheduledAlarm) {
      await this.ctx.storage.setAlarm(deadline);
      this.scheduledAlarm = deadline;
    }
  }
}
