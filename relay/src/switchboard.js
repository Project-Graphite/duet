import { Allowance } from './limits.js';
import { secret } from './identity.js';

const ANSWER_MILLIS = 10_000;
const CALLS_PER_PERSON = 32;
const LISTENING_BEAT_SECONDS = 45;
const CALLING_BEAT_SECONDS = 90;
const JOINED_BEAT_SECONDS = 95;
const SAVE_MILLIS = 15_000;

export class Switchboard {
  #store;
  #monthly;
  #speed;
  #listening = new Map();
  #calls = new Map();
  #tickets = new Map();
  #spending = new Map();
  #allowances = new Map();
  #saving;
  #answerMillis;

  constructor(store, { monthlyBytes, bytesPerSecond, answerMillis = ANSWER_MILLIS }) {
    this.#store = store;
    this.#answerMillis = answerMillis;
    this.#monthly = monthlyBytes;
    this.#speed = bytesPerSecond;
    this.#saving = setInterval(() => this.save(), SAVE_MILLIS);
    this.#saving.unref();
  }

  get monthly() {
    return this.#monthly;
  }

  listens(device) {
    return this.#listening.has(device);
  }

  used(person) {
    return this.#store.used(person) + (this.#spending.get(person) ?? 0);
  }

  listen(device, line) {
    this.#listening.get(device)?.close(4001);
    this.#listening.set(device, line);
    line.beat(LISTENING_BEAT_SECONDS);
    line.onClose = () => {
      if (this.#listening.get(device) === line) this.#listening.delete(device);
      if (this.#store.device(device)) this.#store.seen(device);
    };
    for (const call of this.#calls.values()) if (call.to === device && !call.other) this.#ring(call);
  }

  call(from, to, line) {
    if (this.used(from.person) >= this.#monthly) return 'limit';
    if ([...this.#calls.values()].filter(call => call.person === from.person).length >= CALLS_PER_PERSON) return 'busy';
    const call = { from: from.id, to, person: from.person, line };
    this.#calls.set(line, call);
    line.beat(CALLING_BEAT_SECONDS);
    line.onClose = () => this.#drop(call);
    if (this.#listening.has(to)) this.#ring(call);
    else line.tell({ t: 'waiting' });
    return null;
  }

  answer(ticket, line) {
    const call = this.#tickets.get(ticket);
    if (!call) return 'no-call';
    this.#tickets.delete(ticket);
    clearTimeout(call.timer);
    call.other = line;
    for (const side of [call.line, line]) {
      side.beat(JOINED_BEAT_SECONDS);
      side.tell({ t: 'joined' });
    }
    line.onClose = () => call.line.close();
    this.#carry(call.line, line, call.person);
    this.#carry(line, call.line, call.person);
    return null;
  }

  leave(device) {
    this.#listening.get(device)?.close(4003);
    for (const call of this.#calls.values()) if (call.from === device || call.to === device) call.line.close(4003);
  }

  save() {
    for (const [person, bytes] of this.#spending) this.#store.spend(person, bytes);
    this.#spending.clear();
  }

  close() {
    clearInterval(this.#saving);
    for (const line of this.#listening.values()) line.close(1001);
    for (const call of this.#calls.values()) call.line.close(1001);
    this.save();
  }

  #ring(call) {
    this.#hush(call);
    call.ticket = secret(16);
    this.#tickets.set(call.ticket, call);
    this.#listening.get(call.to).tell({ t: 'call', ticket: call.ticket, from: call.from });
    call.timer = setTimeout(() => {
      this.#hush(call);
      call.line.tell({ t: 'waiting' });
      this.#listening.get(call.to)?.close(4004);
    }, this.#answerMillis);
  }

  #hush(call) {
    clearTimeout(call.timer);
    this.#tickets.delete(call.ticket);
  }

  #drop(call) {
    this.#hush(call);
    this.#calls.delete(call.line);
    call.other?.close();
  }

  #carry(from, to, person) {
    if (!this.#allowances.has(person)) this.#allowances.set(person, new Allowance(this.#speed));
    const allowance = this.#allowances.get(person);
    let holds = 0;
    const hold = until => {
      if (holds++ === 0) from.pause();
      until(() => {
        if (--holds === 0) from.resume();
      });
    };
    from.onBytes = bytes => {
      this.#spending.set(person, (this.#spending.get(person) ?? 0) + bytes.length);
      if (!to.send(bytes)) hold(done => to.drained(done));
      const wait = allowance.take(bytes.length);
      if (wait) hold(done => setTimeout(done, wait));
      if (this.used(person) >= this.#monthly) from.close(4008);
    };
  }
}
