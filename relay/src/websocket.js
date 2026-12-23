import { createHash } from 'node:crypto';

const OPCODE = { more: 0x0, text: 0x1, bytes: 0x2, close: 0x8, ping: 0x9, pong: 0xa };
const TEXT_LIMIT = 8 * 1024;
const CONTROL_LIMIT = 125;
const LONGEST_HEADER = 14;
const NOTHING = Buffer.alloc(0);

export function upgrade(request, socket) {
  const key = request.headers['sec-websocket-key'];
  if (request.headers.upgrade?.toLowerCase() !== 'websocket' || request.headers['sec-websocket-version'] !== '13' || !key) return null;
  socket.setNoDelay(true);
  socket.write([
    'HTTP/1.1 101 Switching Protocols',
    'Upgrade: websocket',
    'Connection: Upgrade',
    `Sec-WebSocket-Accept: ${createHash('sha1').update(`${key}258EAFA5-E914-47DA-95CA-C5AB0DC85B11`).digest('base64')}`,
    '\r\n',
  ].join('\r\n'));
  return new Line(socket);
}

function readHeader(bytes) {
  if (bytes.length < 2) return undefined;
  const short = bytes[1] & 0x7f;
  const size = 6 + (short === 126 ? 2 : short === 127 ? 8 : 0);
  if (bytes.length < size) return undefined;
  return {
    size,
    last: (bytes[0] & 0x80) !== 0,
    opcode: bytes[0] & 0x0f,
    valid: (bytes[0] & 0x70) === 0 && (bytes[1] & 0x80) !== 0,
    left: short === 126 ? bytes.readUInt16BE(2) : short === 127 ? Number(bytes.readBigUInt64BE(2)) : short,
    mask: Buffer.from(bytes.subarray(size - 4, size)),
    turn: 0,
    parts: [],
  };
}

function writeHeader(opcode, length) {
  if (length < 126) return Buffer.from([0x80 | opcode, length]);
  if (length < 65536) return Buffer.from([0x80 | opcode, 126, length >> 8, length & 0xff]);
  const header = Buffer.alloc(10);
  header[0] = 0x80 | opcode;
  header[1] = 127;
  header.writeBigUInt64BE(BigInt(length), 2);
  return header;
}

class Line {
  #socket;
  #header = NOTHING;
  #frame = null;
  #continuing = false;
  #closed = false;
  #heard = Date.now();
  #beat;

  onText = () => this.close(1003);
  onBytes = () => this.close(1003);
  onClose = () => {};

  constructor(socket) {
    this.#socket = socket;
    socket.on('data', chunk => this.receive(chunk));
    socket.on('error', () => socket.destroy());
    socket.on('end', () => socket.destroy());
    socket.on('close', () => this.#end());
  }

  get closed() {
    return this.#closed;
  }

  tell(message) {
    this.#write(OPCODE.text, Buffer.from(JSON.stringify(message)));
  }

  send(bytes) {
    return this.#write(OPCODE.bytes, bytes);
  }

  drained(done) {
    this.#socket.once('drain', done);
  }

  pause() {
    this.#socket.pause();
  }

  resume() {
    this.#socket.resume();
  }

  beat(seconds) {
    clearTimeout(this.#beat);
    const quiet = Date.now() - this.#heard;
    if (quiet > seconds * 2500) return this.#socket.destroy();
    const due = quiet >= seconds * 1000;
    if (due) this.#write(OPCODE.ping, NOTHING);
    this.#beat = setTimeout(() => this.beat(seconds), due ? seconds * 1000 : seconds * 1000 - quiet);
  }

  close(code = 1000) {
    if (this.#closed) return;
    this.#write(OPCODE.close, Buffer.from([code >> 8, code & 0xff]));
    this.#socket.end();
    setTimeout(() => this.#socket.destroy(), 1000).unref();
    this.#end();
  }

  receive(chunk) {
    this.#heard = Date.now();
    while (chunk.length && !this.#closed) {
      if (!this.#frame) {
        const known = this.#header.length;
        const header = known ? Buffer.concat([this.#header, chunk.subarray(0, LONGEST_HEADER - known)]) : chunk.subarray(0, LONGEST_HEADER);
        const frame = readHeader(header);
        if (!frame) {
          this.#header = Buffer.from(header);
          return;
        }
        if (!this.#allowed(frame)) return this.close(1002);
        this.#header = NOTHING;
        this.#frame = frame;
        chunk = chunk.subarray(frame.size - known);
      }
      chunk = this.#consume(this.#frame, chunk);
    }
  }

  #allowed(frame) {
    if (!frame.valid) return false;
    if (frame.opcode === OPCODE.more) return this.#continuing;
    if (frame.opcode === OPCODE.bytes) return !this.#continuing;
    if (frame.opcode === OPCODE.text) return !this.#continuing && frame.last && frame.left <= TEXT_LIMIT;
    return Object.values(OPCODE).includes(frame.opcode) && frame.last && frame.left <= CONTROL_LIMIT;
  }

  #consume(frame, chunk) {
    const part = chunk.subarray(0, frame.left);
    for (let index = 0; index < part.length; index++) part[index] ^= frame.mask[(frame.turn + index) & 3];
    frame.turn += part.length;
    frame.left -= part.length;
    const passing = frame.opcode === OPCODE.bytes || frame.opcode === OPCODE.more;
    if (!passing) frame.parts.push(part);
    else if (part.length) this.onBytes(part);
    if (frame.left === 0) {
      this.#frame = null;
      if (passing) this.#continuing = !frame.last;
      else this.#finish(frame.opcode, Buffer.concat(frame.parts));
    }
    return chunk.subarray(part.length);
  }

  #finish(opcode, payload) {
    if (opcode === OPCODE.close) this.close();
    else if (opcode === OPCODE.ping) {
      if (!this.#socket.writableNeedDrain) this.#write(OPCODE.pong, payload);
    }
    else if (opcode === OPCODE.text) {
      let message;
      try {
        message = JSON.parse(payload);
      } catch {
        return this.close(1007);
      }
      if (message === null || typeof message !== 'object' || Object.values(message).some(value => typeof value === 'object')) return this.close(1007);
      this.onText(message);
    }
  }

  #write(opcode, payload) {
    if (this.#closed || !this.#socket.writable) return true;
    this.#socket.cork();
    this.#socket.write(writeHeader(opcode, payload.length));
    const ready = this.#socket.write(payload);
    this.#socket.uncork();
    return ready;
  }

  #end() {
    if (this.#closed) return;
    this.#closed = true;
    clearTimeout(this.#beat);
    this.onClose();
  }
}
