import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { once } from 'node:events';
import { createRelay } from '../src/relay.js';
import { Store } from '../src/store.js';

export async function start(options = {}) {
  const store = new Store(':memory:', options.now);
  const relay = createRelay({ store, host: 'duet.test', monthlyBytes: 1e9, bytesPerSecond: 1e9, ...options });
  relay.server.listen(0, '127.0.0.1');
  await once(relay.server, 'listening');
  const address = `127.0.0.1:${relay.server.address().port}`;
  return { ...relay, store, address, open: () => Wire.open(address) };
}

export class Device {
  #keys = generateKeyPairSync('ec', { namedCurve: 'P-256' });

  constructor(name) {
    this.name = name;
    this.key = this.#keys.publicKey.export({ format: 'der', type: 'spki' }).toString('base64');
    this.id = createHash('sha256').update(Buffer.from(this.key, 'base64')).digest('hex');
  }

  prove(nonce, purpose, subject, dsaEncoding = 'der', host = 'duet.test') {
    return sign('sha256', Buffer.from(['duet-relay-1', host, nonce, purpose, subject].join('\n')), { key: this.#keys.privateKey, dsaEncoding }).toString('base64');
  }

  async join(relay, link) {
    const wire = await relay.open();
    const invite = link.split('#')[1];
    return wire.ask({ t: 'join', key: this.key, name: this.name, invite, proof: this.prove(wire.nonce, 'join', createHash('sha256').update(invite).digest('hex')) });
  }

  async listen(relay) {
    const wire = await relay.open();
    return wire.ask({ t: 'listen', device: this.id, proof: this.prove(wire.nonce, 'listen', '', 'ieee-p1363') });
  }

  async call(relay, to, more = {}) {
    const wire = await relay.open();
    wire.tell({ t: 'call', device: this.id, to: to.id, proof: this.prove(wire.nonce, 'call', to.id), ...more });
    return wire;
  }
}

export class Wire {
  #waiting = [];
  #arrived = [];
  #socket;

  static async open(address) {
    const wire = new Wire();
    wire.#socket = new WebSocket(`ws://${address}/duet`);
    wire.#socket.binaryType = 'arraybuffer';
    wire.closed = new Promise(done => wire.#socket.addEventListener('close', event => done(event.code)));
    wire.#socket.addEventListener('message', ({ data }) => {
      const item = typeof data === 'string' ? JSON.parse(data) : Buffer.from(data);
      if (wire.#waiting.length) wire.#waiting.shift()(item);
      else wire.#arrived.push(item);
    });
    wire.nonce = (await wire.next()).nonce;
    return wire;
  }

  next() {
    return this.#arrived.length ? Promise.resolve(this.#arrived.shift()) : new Promise(done => this.#waiting.push(done));
  }

  async bytes(count) {
    const parts = [];
    for (let total = 0; total < count; total += parts.at(-1).length) parts.push(await this.next());
    return Buffer.concat(parts);
  }

  tell(message) {
    this.#socket.send(JSON.stringify(message));
  }

  send(bytes) {
    this.#socket.send(bytes);
  }

  async ask(message) {
    this.tell(message);
    this.first = await this.next();
    return this;
  }

  async request(message) {
    return (await this.ask({ id: 1, ...message })).first;
  }

  close() {
    this.#socket.close();
  }
}
