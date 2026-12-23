import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { once } from 'node:events';
import { connect } from 'node:net';
import { test } from 'node:test';
import { Device, start, Wire } from './client.js';

const setup = async (context, options) => {
  const relay = await start(options);
  context.after(() => relay.close());
  const pc = new Device('Desk');
  const phone = new Device('Pixel');
  const line = await pc.join(relay, relay.ownerLink());
  assert.equal((await line.request({ t: 'addDevice', key: phone.key, name: phone.name })).device, phone.id);
  return { relay, pc, phone, line };
};

const rawLine = (relay, options) => {
  const socket = connect({ port: relay.address.split(':')[1], host: '127.0.0.1', ...options }, () => socket.write('GET /duet HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n\r\n'));
  return socket;
};

const connected = async ({ relay, pc, phone, line }) => {
  const call = await phone.call(relay, pc);
  const { t, ticket, from } = await line.next();
  assert.deepEqual([t, from], ['call', phone.id]);
  const answer = await (await relay.open()).ask({ t: 'answer', ticket });
  assert.deepEqual([answer.first, await call.next()], [{ t: 'joined' }, { t: 'joined' }]);
  return { call, answer };
};

test('the owner joins with the first link and it works once', async context => {
  const relay = await start();
  context.after(() => relay.close());
  const link = relay.ownerLink();
  assert.match(link, /^https:\/\/duet\.test\/join#[\w-]{22}$/);
  const pc = new Device('Desk');
  const { first } = await pc.join(relay, link);
  assert.deepEqual(first, { t: 'ready', device: pc.id, name: 'Owner', owner: true, used: 0, limit: 1e9, devices: [{ id: pc.id, name: 'Desk' }] });
  const again = await new Device('Stranger').join(relay, link);
  assert.deepEqual([again.first, await again.closed], [{ t: 'refused', reason: 'invalid-invite' }, 4003]);
});

test('a new owner link adds a PC to the same owner', async context => {
  const { relay } = await setup(context);
  const { first } = await new Device('Laptop').join(relay, relay.ownerLink());
  assert.equal(first.owner, true);
  assert.deepEqual(first.devices.map(device => device.name), ['Desk', 'Pixel', 'Laptop']);
  assert.equal(relay.store.people().length, 1);
});

test('an invite expires after a day', async context => {
  let now = Date.now();
  const relay = await start({ now: () => now });
  context.after(() => relay.close());
  const link = relay.ownerLink();
  now += 24 * 60 * 60 * 1000 + 1;
  assert.equal((await new Device('Desk').join(relay, link)).first.reason, 'invalid-invite');
});

test('only the owner invites, sees and removes people', async context => {
  const { relay, line } = await setup(context);
  const guest = new Device('Guest PC');
  const { link } = await line.request({ t: 'invite', name: 'Sam' });
  const guestLine = await guest.join(relay, link);
  assert.deepEqual([guestLine.first.name, guestLine.first.owner], ['Sam', false]);
  for (const t of ['invite', 'people', 'removePerson', 'constructor']) assert.equal((await guestLine.request({ t })).error, 'unknown-request');
  const { people } = await line.request({ t: 'people' });
  assert.deepEqual(people.map(person => [person.name, person.devices.map(device => device.online)]), [['Owner', [true, false]], ['Sam', [true]]]);
  assert.equal((await line.request({ t: 'removePerson', person: people[0].id })).error, 'unknown-person');
  assert.deepEqual(await line.request({ t: 'removePerson', person: people[1].id }), { t: 'reply', id: 1 });
  assert.equal(await guestLine.closed, 4003);
  assert.equal((await guest.listen(relay)).first.reason, 'unknown-device');
});

test('a call reaches the PC and bytes pass both ways', async context => {
  const both = await setup(context);
  const { call, answer } = await connected(both);
  for (const size of [1, 125, 126, 65_535, 65_536, 3_000_000]) {
    const sent = randomBytes(size);
    call.send(sent);
    assert.ok((await answer.bytes(size)).equals(sent), `${size} bytes to the PC`);
    answer.send(sent);
    assert.ok((await call.bytes(size)).equals(sent), `${size} bytes to the phone`);
  }
  assert.equal(both.relay.store.used(both.relay.store.owner().id), 0);
  const { used } = (await both.pc.listen(both.relay)).first;
  assert.equal(used, 2 * (1 + 125 + 126 + 65_535 + 65_536 + 3_000_000));
});

test('either side closing ends the other', async context => {
  const both = await setup(context);
  const first = await connected(both);
  first.call.close();
  await first.answer.closed;
  const second = await connected(both);
  second.answer.close();
  await second.call.closed;
});

test('a call waits until the PC is there', async context => {
  const { relay, pc, phone, line } = await setup(context);
  line.close();
  await line.closed;
  const call = await phone.call(relay, pc);
  assert.deepEqual(await call.next(), { t: 'waiting' });
  const back = await pc.listen(relay);
  await (await relay.open()).ask({ t: 'answer', ticket: (await back.next()).ticket });
  assert.deepEqual(await call.next(), { t: 'joined' });
});

test('a PC that stops answering is asked again on its next connection', async context => {
  const { relay, pc, phone, line } = await setup(context, { answerMillis: 50 });
  const call = await phone.call(relay, pc);
  const { ticket } = await line.next();
  assert.deepEqual([await call.next(), await line.closed], [{ t: 'waiting' }, 4004]);
  assert.equal((await (await relay.open()).ask({ t: 'answer', ticket })).first.reason, 'no-call');
  const back = await pc.listen(relay);
  await (await relay.open()).ask({ t: 'answer', ticket: (await back.next()).ticket });
  assert.deepEqual(await call.next(), { t: 'joined' });
});

test('a newer line takes over from an older one', async context => {
  const { relay, pc, phone, line } = await setup(context);
  const newer = await pc.listen(relay);
  assert.equal(await line.closed, 4001);
  await phone.call(relay, pc);
  assert.equal((await newer.next()).t, 'call');
});

test('people cannot call each other', async context => {
  const { relay, pc, line } = await setup(context);
  const guest = new Device('Guest PC');
  await guest.join(relay, (await line.request({ t: 'invite', name: 'Sam' })).link);
  assert.deepEqual(await (await guest.call(relay, pc)).next(), { t: 'refused', reason: 'unknown-peer' });
  assert.deepEqual(await (await guest.call(relay, guest)).next(), { t: 'refused', reason: 'unknown-peer' });
});

test('proofs only work for the purpose, server and connection they were made for', async context => {
  const { relay, pc, phone } = await setup(context);
  const attempts = [
    wire => ({ t: 'listen', device: pc.id, proof: phone.prove(wire.nonce, 'listen', '') }),
    wire => ({ t: 'listen', device: pc.id, proof: pc.prove(wire.nonce, 'call', '') }),
    wire => ({ t: 'listen', device: pc.id, proof: pc.prove(wire.nonce, 'listen', '', 'der', 'other.test') }),
    () => ({ t: 'listen', device: pc.id, proof: pc.prove('older', 'listen', '') }),
    () => ({ t: 'listen', device: pc.id, proof: 'AAAA' }),
    () => ({ t: 'listen', device: pc.id }),
  ];
  for (const attempt of attempts) {
    const wire = await relay.open();
    assert.equal((await wire.ask(attempt(wire))).first.reason, 'bad-proof');
  }
  assert.equal((await (await relay.open()).ask({ t: 'toString' })).first.reason, 'unknown-request');
});

test('removing a phone ends its calls', async context => {
  const both = await setup(context);
  const { call } = await connected(both);
  assert.deepEqual(await both.line.request({ t: 'removeDevice', device: both.phone.id }), { t: 'reply', id: 1 });
  await call.closed;
  assert.equal((await (await both.phone.call(both.relay, both.pc)).next()).reason, 'unknown-device');
});

test('leaving forgets the person, and an owner can come back with a new link', async context => {
  const { relay, pc, line } = await setup(context);
  const guest = new Device('Guest PC');
  const guestLine = await guest.join(relay, (await line.request({ t: 'invite', name: 'Sam' })).link);
  assert.deepEqual(await guestLine.request({ t: 'leave' }), { t: 'reply', id: 1 });
  assert.equal(await guestLine.closed, 4003);
  assert.equal(relay.store.people().length, 1);
  await line.request({ t: 'leave' });
  assert.equal(await line.closed, 4003);
  assert.deepEqual(relay.store.people().map(person => [person.owner, person.devices]), [[true, []]]);
  assert.equal((await pc.join(relay, relay.ownerLink())).first.owner, true);
});

test('the monthly limit stops calls and is saved', async context => {
  const both = await setup(context, { monthlyBytes: 1000 });
  const { call, answer } = await connected(both);
  call.send(randomBytes(1000));
  await answer.closed;
  assert.equal((await (await both.phone.call(both.relay, both.pc)).next()).reason, 'limit');
});

test('the speed limit slows a person down', async context => {
  const both = await setup(context, { bytesPerSecond: 200_000 });
  const { call, answer } = await connected(both);
  const from = Date.now();
  call.send(randomBytes(400_000));
  await answer.bytes(400_000);
  assert.ok(Date.now() - from >= 700, `${Date.now() - from} ms`);
});

test('a line that says nothing is closed', { timeout: 8000 }, async context => {
  const relay = await start();
  context.after(() => relay.close());
  assert.equal(await (await relay.open()).closed, 4000);
});

test('a line dropped without a goodbye is gone at once', { timeout: 3000 }, async context => {
  const relay = await start();
  context.after(() => relay.close());
  const socket = rawLine(relay, { allowHalfOpen: true });
  await once(socket, 'data');
  socket.resume().end();
  await once(socket, 'end');
  socket.destroy();
});

test('one address cannot hold many unproven lines', async context => {
  const relay = await start();
  context.after(() => relay.close());
  await Promise.all(Array.from({ length: 20 }, () => relay.open()));
  const answer = await new Promise(done => {
    rawLine(relay).once('data', data => done(String(data)));
  });
  assert.match(answer, /^HTTP\/1\.1 429 /);
});

test('frames that break the rules end the line', async context => {
  const relay = await start();
  context.after(() => relay.close());
  const frames = {
    unmasked: [1002, 0x81, 0x04, 0x6e, 0x75, 0x6c, 0x6c],
    'reserved bits': [1002, 0xf1, 0x80, 0, 0, 0, 0],
    'unknown kind': [1002, 0x83, 0x80, 0, 0, 0, 0],
    'stray continuation': [1002, 0x80, 0x80, 0, 0, 0, 0],
    'long text': [1002, 0x81, 0xfe, 0xff, 0xff, 0, 0, 0, 0],
    'broken JSON': [1007, 0x81, 0x81, 0, 0, 0, 0, 0x7b],
    'null message': [1007, 0x81, 0x84, 0, 0, 0, 0, 0x6e, 0x75, 0x6c, 0x6c],
    'early bytes': [1003, 0x82, 0x81, 0, 0, 0, 0, 1],
  };
  for (const [name, [code, ...frame]] of Object.entries(frames)) {
    const last = await new Promise(done => {
      const received = [];
      const socket = rawLine(relay);
      socket.on('data', data => {
        received.push(data);
        if (received.length === 1) for (const byte of frame) socket.write(Buffer.from([byte]));
      });
      socket.on('close', () => done(Buffer.concat(received).subarray(-4)));
    });
    assert.deepEqual([last[0], last.readUInt16BE(2)], [0x88, code], name);
  }
});

test('odd values in a message are refused and never stop the relay', async context => {
  const { relay, pc, line } = await setup(context);
  const thrower = { toString: 1, valueOf: 1 };
  const signature = randomBytes(64).toString('base64');
  for (const field of ['t', 'device', 'to', 'ticket', 'key', 'invite', 'proof', 'name']) {
    for (const odd of [thrower, [thrower], null, 7, true, '', 'x', signature, `${signature}AA`]) {
      for (const t of ['join', 'listen', 'call', 'answer']) {
        const wire = await relay.open();
        wire.tell({ t, key: pc.key, device: pc.id, to: pc.id, ticket: 'x', invite: 'x', proof: signature, [field]: odd });
        assert.ok([1007, 4003].includes(await wire.closed));
      }
    }
  }
  for (const message of [{ t: 'removeDevice', device: thrower }, { t: 'removePerson', person: thrower }, { t: thrower }]) {
    const own = await pc.listen(relay);
    own.tell(message);
    assert.equal(await own.closed, 1007);
  }
  assert.equal(await line.closed, 4001);
  assert.equal((await pc.listen(relay)).first.t, 'ready');
});

test('the invite page and the health check answer, nothing else does', async context => {
  const relay = await start();
  context.after(() => relay.close());
  const page = await fetch(`http://${relay.address}/join`);
  assert.equal(page.status, 200);
  assert.match(page.headers.get('content-security-policy'), /default-src 'none'/);
  assert.match(await page.text(), /You're invited to use Duet anywhere/);
  assert.equal((await fetch(`http://${relay.address}/health`)).status, 200);
  assert.equal((await fetch(`http://${relay.address}/duet`)).status, 404);
});
