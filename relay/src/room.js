export const READY_MESSAGE = '{"ready":true}';
export const MAX_FRAME_BYTES = 64 * 1024;
export const RATE_WINDOW_MS = 2000;
export const MAX_FRAMES_PER_WINDOW = 600;
export const MAX_BYTES_PER_WINDOW = 2 * 1024 * 1024;
export const SOLO_IDLE_MS = 10 * 60 * 1000;
export const PAIRED_IDLE_MS = 150 * 1000;

export const CLOSE_CODES = Object.freeze({
  PEER_CLOSED: 1001,
  PROTOCOL_ERROR: 1002,
  UNSUPPORTED_DATA: 1003,
  MESSAGE_TOO_BIG: 1009,
  REPLACED: 4001,
  IDLE: 4008,
  RATE_LIMIT: 4029,
});

export function parseRoomRequest(rawUrl) {
  if (typeof rawUrl !== 'string' || rawUrl.startsWith('//')) {
    return null;
  }
  let url;
  try {
    url = new URL(rawUrl, 'http://localhost');
  } catch {
    return null;
  }
  if (url.hash) {
    return null;
  }
  const match = /^\/v1\/room\/([0-9a-f]{64})$/.exec(url.pathname);
  if (!match) {
    return null;
  }
  const params = Array.from(url.searchParams.entries());
  if (params.length !== 1 || params[0][0] !== 'role') {
    return null;
  }
  const role = params[0][1];
  if (role !== 'phone' && role !== 'pc') {
    return null;
  }
  return { room: match[1], role };
}

function createSlot(id, role, connectedAt) {
  return {
    id,
    role,
    connectedAt,
    window: [],
    windowHead: 0,
    windowBytes: 0,
  };
}

export class Room {
  constructor() {
    this.slots = { phone: null, pc: null };
    this.ready = false;
    this.lastActivityAt = null;
  }

  static restore(entries) {
    const room = new Room();
    let isReady = false;
    let lastActivityAt = null;
    for (const entry of entries) {
      if (entry.role !== 'phone' && entry.role !== 'pc') {
        continue;
      }
      room.slots[entry.role] = createSlot(entry.id, entry.role, entry.connectedAt);
      if (entry.ready) {
        isReady = true;
      }
      if (entry.lastActivityAt !== null && (lastActivityAt === null || entry.lastActivityAt > lastActivityAt)) {
        lastActivityAt = entry.lastActivityAt;
      }
    }
    if (room.slots.phone && room.slots.pc && isReady) {
      room.ready = true;
      room.lastActivityAt = lastActivityAt ?? Math.max(room.slots.phone.connectedAt, room.slots.pc.connectedAt);
    }
    return room;
  }

  attach(socketId, role, now) {
    if (role !== 'phone' && role !== 'pc') {
      throw new RangeError(`Invalid role: ${role}`);
    }
    const actions = this.tick(now);
    const otherRole = role === 'phone' ? 'pc' : 'phone';
    const existing = this.slots[role];
    const peer = this.slots[otherRole];
    if (existing) {
      actions.push({ type: 'close', socketId: existing.id, code: CLOSE_CODES.REPLACED });
      if (this.ready && peer) {
        actions.push({ type: 'close', socketId: peer.id, code: CLOSE_CODES.PEER_CLOSED });
        this.slots[otherRole] = null;
        this.ready = false;
        this.lastActivityAt = null;
      }
      this.slots[role] = createSlot(socketId, role, now);
      return actions;
    }
    this.slots[role] = createSlot(socketId, role, now);
    if (peer) {
      this.ready = true;
      this.lastActivityAt = now;
      actions.push({ type: 'ready', socketId: peer.id, payload: READY_MESSAGE });
      actions.push({ type: 'ready', socketId, payload: READY_MESSAGE });
    }
    return actions;
  }

  frame(socketId, size, isText, now) {
    const actions = this.tick(now);
    const slot = this.findSlot(socketId);
    if (!slot) {
      return actions;
    }
    const peer = this.slots[slot.role === 'phone' ? 'pc' : 'phone'];
    if (size > MAX_FRAME_BYTES) {
      return this.failSocket(slot, peer, CLOSE_CODES.MESSAGE_TOO_BIG, actions);
    }
    if (isText) {
      return this.failSocket(slot, peer, CLOSE_CODES.UNSUPPORTED_DATA, actions);
    }
    if (!this.ready || !peer) {
      return this.failSocket(slot, peer, CLOSE_CODES.PROTOCOL_ERROR, actions);
    }
    const cutoff = now - RATE_WINDOW_MS;
    while (slot.windowHead < slot.window.length && slot.window[slot.windowHead].at <= cutoff) {
      slot.windowBytes -= slot.window[slot.windowHead].size;
      slot.windowHead += 1;
    }
    if (slot.windowHead === slot.window.length) {
      slot.window.length = 0;
      slot.windowHead = 0;
    } else if (slot.windowHead > MAX_FRAMES_PER_WINDOW) {
      slot.window = slot.window.slice(slot.windowHead);
      slot.windowHead = 0;
    }
    if (slot.window.length - slot.windowHead + 1 > MAX_FRAMES_PER_WINDOW || slot.windowBytes + size > MAX_BYTES_PER_WINDOW) {
      return this.failSocket(slot, peer, CLOSE_CODES.RATE_LIMIT, actions);
    }
    slot.window.push({ at: now, size });
    slot.windowBytes += size;
    this.lastActivityAt = now;
    actions.push({ type: 'forward', socketId: peer.id });
    return actions;
  }

  close(socketId) {
    const slot = this.findSlot(socketId);
    if (!slot) {
      return [];
    }
    const actions = [];
    const peer = this.slots[slot.role === 'phone' ? 'pc' : 'phone'];
    if (peer) {
      actions.push({ type: 'close', socketId: peer.id, code: CLOSE_CODES.PEER_CLOSED });
    }
    this.clear();
    return actions;
  }

  tick(now) {
    if (this.ready) {
      if (now - this.lastActivityAt < PAIRED_IDLE_MS) {
        return [];
      }
      const actions = [];
      if (this.slots.phone) {
        actions.push({ type: 'close', socketId: this.slots.phone.id, code: CLOSE_CODES.IDLE });
      }
      if (this.slots.pc) {
        actions.push({ type: 'close', socketId: this.slots.pc.id, code: CLOSE_CODES.IDLE });
      }
      this.clear();
      return actions;
    }
    const solo = this.slots.phone || this.slots.pc;
    if (solo && now - solo.connectedAt >= SOLO_IDLE_MS) {
      this.clear();
      return [{ type: 'close', socketId: solo.id, code: CLOSE_CODES.IDLE }];
    }
    return [];
  }

  nextDeadline() {
    if (this.ready) {
      return this.lastActivityAt + PAIRED_IDLE_MS;
    }
    const solo = this.slots.phone || this.slots.pc;
    return solo ? solo.connectedAt + SOLO_IDLE_MS : null;
  }

  findSlot(socketId) {
    if (this.slots.phone && this.slots.phone.id === socketId) {
      return this.slots.phone;
    }
    if (this.slots.pc && this.slots.pc.id === socketId) {
      return this.slots.pc;
    }
    return null;
  }

  failSocket(slot, peer, code, actions) {
    actions.push({ type: 'close', socketId: slot.id, code });
    if (this.ready && peer) {
      actions.push({ type: 'close', socketId: peer.id, code: CLOSE_CODES.PEER_CLOSED });
    }
    this.clear();
    return actions;
  }

  clear() {
    this.slots.phone = null;
    this.slots.pc = null;
    this.ready = false;
    this.lastActivityAt = null;
  }
}
