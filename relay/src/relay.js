import { createServer } from 'node:http';
import { fingerprint, proves, readKey, secret } from './identity.js';
import { Rate } from './limits.js';
import { joinPage } from './page.js';
import { Switchboard } from './switchboard.js';
import { upgrade } from './websocket.js';

const PROVE_MILLIS = 5_000;
const UNPROVEN = 200;
const UNPROVEN_PER_ADDRESS = 20;

const cleanName = (name, otherwise) => (typeof name === 'string' ? name.replace(/\p{C}/gu, '').trim().slice(0, 60) : '') || otherwise;

export function createRelay({ store, host, proxies = 0, ...limits }) {
  const board = new Switchboard(store, limits);
  const joins = new Rate(10, 60);
  const opens = new Rate(600, 60);
  const unproven = new Map();

  const addressOf = request => {
    const forwarded = request.headers['x-forwarded-for']?.split(',') ?? [];
    return (proxies && forwarded.at(-proxies)?.trim()) || request.socket.remoteAddress;
  };

  const linkFor = code => `https://${host}/join#${code}`;

  const summary = device => {
    const person = store.person(device.person);
    return { t: 'ready', device: device.id, name: person.name, owner: person.owner, used: board.used(person.id), limit: board.monthly, devices: store.devices(person.id).map(({ id, name }) => ({ id, name })) };
  };

  const forget = devices => devices.forEach(({ id }) => board.leave(id));

  const requests = {
    addDevice(device, message) {
      const key = readKey(message.key);
      if (!key) return { error: 'bad-key' };
      const error = store.addDevice(device.person, key, cleanName(message.name, 'Phone'));
      return error ? { error } : { device: key.id };
    },
    removeDevice(device, message) {
      if (!store.removeDevice(device.person, String(message.device))) return { error: 'unknown-device' };
      board.leave(message.device);
      return {};
    },
    leave(device) {
      const devices = store.devices(device.person);
      if (!store.removePerson(device.person)) devices.forEach(({ id }) => store.removeDevice(device.person, id));
      setImmediate(forget, devices);
      return {};
    },
  };

  const ownerRequests = {
    people: () => ({ people: store.people().map(person => ({ ...person, used: board.used(person.id), devices: person.devices.map(device => ({ ...device, online: board.listens(device.id) })) })), limit: board.monthly }),
    invite: (device, message) => ({ link: linkFor(store.invite({ name: cleanName(message.name, 'Guest') })) }),
    removePerson(device, message) {
      const devices = store.devices(String(message.person));
      if (!store.removePerson(String(message.person))) return { error: 'unknown-person' };
      forget(devices);
      return {};
    },
  };

  const serveRequests = (device, line) => {
    line.onText = message => {
      const handler = Object.hasOwn(requests, message.t) ? requests[message.t] : Object.hasOwn(ownerRequests, message.t) && store.person(device.person)?.owner ? ownerRequests[message.t] : null;
      line.tell({ t: 'reply', id: message.id, ...(handler ? handler(device, message) : { error: 'unknown-request' }) });
    };
  };

  const listen = (device, line) => {
    serveRequests(device, line);
    line.tell(summary(device));
    board.listen(device.id, line);
    return null;
  };

  const openings = {
    join(line, message, nonce, address) {
      if (!joins.allow(address)) return 'too-many-tries';
      const key = readKey(message.key);
      if (!key || typeof message.invite !== 'string' || !proves(key.der, message.proof, host, nonce, 'join', fingerprint(message.invite))) return 'bad-proof';
      return store.redeem(message.invite, key, cleanName(message.name, 'PC')) ?? listen(store.device(key.id), line);
    },
    listen(line, message, nonce) {
      const device = store.device(String(message.device));
      if (!device) return 'unknown-device';
      return proves(device.key, message.proof, host, nonce, 'listen', '') ? listen(device, line) : 'bad-proof';
    },
    call(line, message, nonce) {
      const device = store.device(String(message.device));
      const other = store.device(String(message.to));
      if (!device) return 'unknown-device';
      if (!proves(device.key, message.proof, host, nonce, 'call', String(message.to))) return 'bad-proof';
      if (other?.person !== device.person || other.id === device.id) return 'unknown-peer';
      store.seen(device.id);
      return board.call(device, other.id, line);
    },
    answer: (line, message) => board.answer(String(message.ticket), line),
  };

  const open = (line, address) => {
    const nonce = secret(32);
    unproven.set(address, (unproven.get(address) ?? 0) + 1);
    const proven = () => {
      clearTimeout(deadline);
      const left = unproven.get(address) - 1;
      if (left) unproven.set(address, left);
      else unproven.delete(address);
    };
    const deadline = setTimeout(() => line.close(4000), PROVE_MILLIS);
    line.onClose = proven;
    line.onText = message => {
      proven();
      line.onClose = () => {};
      line.onText = () => line.close(1003);
      const refused = Object.hasOwn(openings, message.t) ? openings[message.t](line, message, nonce, address) : 'unknown-request';
      if (!refused) return;
      line.tell({ t: 'refused', reason: refused });
      line.close(4003);
    };
    line.tell({ t: 'challenge', v: 1, nonce });
  };

  const server = createServer((request, response) => {
    const path = request.url.split('?')[0];
    if (request.method !== 'GET' || (path !== '/join' && path !== '/health')) return response.writeHead(404).end();
    if (path === '/health') return response.writeHead(200, { 'content-type': 'text/plain' }).end('ok');
    const nonce = secret(16);
    response.writeHead(200, {
      'content-type': 'text/html; charset=utf-8',
      'cache-control': 'no-store',
      'content-security-policy': `default-src 'none'; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'`,
      'referrer-policy': 'no-referrer',
      'x-content-type-options': 'nosniff',
    }).end(joinPage(host, nonce));
  });

  server.on('upgrade', (request, socket, head) => {
    socket.on('error', () => socket.destroy());
    const address = addressOf(request);
    const busy = !opens.allow(address) || (unproven.get(address) ?? 0) >= UNPROVEN_PER_ADDRESS || unproven.size >= UNPROVEN;
    const line = !busy && request.url === '/duet' ? upgrade(request, socket) : null;
    if (!line) return socket.end(`HTTP/1.1 ${busy ? '429 Too Many Requests' : '400 Bad Request'}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n`);
    open(line, address);
    if (head.length) line.receive(head);
  });

  return {
    server,
    ownerLink: () => linkFor(store.inviteOwner()),
    close() {
      board.close();
      server.close();
      server.closeAllConnections();
      store.close();
    },
  };
}
