export class Rate {
  #most;
  #millis;
  #seen = new Map();

  constructor(most, seconds) {
    this.#most = most;
    this.#millis = seconds * 1000;
  }

  allow(key, now = Date.now()) {
    if (this.#seen.size > 10_000) for (const [known, window] of this.#seen) if (now - window.start >= this.#millis) this.#seen.delete(known);
    const window = this.#seen.get(key);
    if (!window || now - window.start >= this.#millis) {
      this.#seen.set(key, { start: now, count: 1 });
      return true;
    }
    return ++window.count <= this.#most;
  }
}

export class Allowance {
  #perMilli;
  #burst;
  #left;
  #at;

  constructor(bytesPerSecond, now = Date.now()) {
    this.#perMilli = bytesPerSecond / 1000;
    this.#burst = bytesPerSecond;
    this.#left = bytesPerSecond;
    this.#at = now;
  }

  take(bytes, now = Date.now()) {
    this.#left = Math.min(this.#burst, this.#left + (now - this.#at) * this.#perMilli) - bytes;
    this.#at = now;
    return this.#left >= 0 ? 0 : Math.ceil(-this.#left / this.#perMilli);
  }
}
