import { DatabaseSync } from 'node:sqlite';
import { fingerprint, secret } from './identity.js';

const INVITE_MILLIS = 24 * 60 * 60 * 1000;
const DEVICES_PER_PERSON = 10;

const month = now => new Date(now).toISOString().slice(0, 7);

export class Store {
  #db;
  #now;

  constructor(path, now = Date.now) {
    this.#db = new DatabaseSync(path);
    this.#now = now;
    this.#db.exec(`
      PRAGMA journal_mode = WAL;
      PRAGMA synchronous = NORMAL;
      PRAGMA foreign_keys = ON;
      CREATE TABLE IF NOT EXISTS people (id TEXT PRIMARY KEY, name TEXT NOT NULL, owner INTEGER NOT NULL, joined INTEGER NOT NULL) STRICT;
      CREATE TABLE IF NOT EXISTS devices (id TEXT PRIMARY KEY, person TEXT NOT NULL REFERENCES people ON DELETE CASCADE, key BLOB NOT NULL, name TEXT NOT NULL, seen INTEGER NOT NULL) STRICT;
      CREATE TABLE IF NOT EXISTS invites (hash TEXT PRIMARY KEY, name TEXT NOT NULL, person TEXT REFERENCES people ON DELETE CASCADE, owner INTEGER NOT NULL, expires INTEGER NOT NULL) STRICT;
      CREATE TABLE IF NOT EXISTS traffic (person TEXT NOT NULL REFERENCES people ON DELETE CASCADE, month TEXT NOT NULL, bytes INTEGER NOT NULL, PRIMARY KEY (person, month)) STRICT;
    `);
  }

  close() {
    this.#db.close();
  }

  owner() {
    return this.#db.prepare('SELECT id, name FROM people WHERE owner = 1').get();
  }

  person(id) {
    const person = this.#db.prepare('SELECT id, name, owner FROM people WHERE id = ?').get(id);
    return person && { ...person, owner: person.owner === 1 };
  }

  people() {
    return this.#db.prepare('SELECT id FROM people ORDER BY owner DESC, joined').all().map(({ id }) => ({ ...this.person(id), used: this.used(id), devices: this.devices(id) }));
  }

  device(id) {
    return this.#db.prepare('SELECT id, person, key, name FROM devices WHERE id = ?').get(id);
  }

  devices(person) {
    return this.#db.prepare('SELECT id, name, seen FROM devices WHERE person = ? ORDER BY rowid').all(person);
  }

  invite({ name, person = null, owner = false }) {
    const code = secret(16);
    this.#db.prepare('DELETE FROM invites WHERE expires < ?').run(this.#now());
    this.#db.prepare('INSERT INTO invites VALUES (?, ?, ?, ?, ?)').run(fingerprint(code), name, person, owner ? 1 : 0, this.#now() + INVITE_MILLIS);
    return code;
  }

  inviteOwner() {
    const owner = this.owner();
    this.#db.prepare('DELETE FROM invites WHERE owner = 1').run();
    return this.invite({ name: owner?.name ?? 'Owner', person: owner?.id, owner: true });
  }

  redeem(code, key, name) {
    const invite = this.#db.prepare('SELECT * FROM invites WHERE hash = ? AND expires >= ?').get(fingerprint(code), this.#now());
    if (!invite) return 'invalid-invite';
    if (this.device(key.id)) return 'already-joined';
    if (invite.person && this.devices(invite.person).length >= DEVICES_PER_PERSON) return 'too-many-devices';
    const person = invite.person ?? secret(12);
    this.#together(() => {
      if (!invite.person) this.#db.prepare('INSERT INTO people VALUES (?, ?, ?, ?)').run(person, invite.name, invite.owner, this.#now());
      this.#db.prepare('INSERT INTO devices VALUES (?, ?, ?, ?, ?)').run(key.id, person, key.der, name, this.#now());
      this.#db.prepare('DELETE FROM invites WHERE hash = ?').run(invite.hash);
    });
    return null;
  }

  addDevice(person, key, name) {
    const known = this.device(key.id);
    if (known) return known.person === person ? null : 'already-joined';
    if (this.devices(person).length >= DEVICES_PER_PERSON) return 'too-many-devices';
    this.#db.prepare('INSERT INTO devices VALUES (?, ?, ?, ?, ?)').run(key.id, person, key.der, name, this.#now());
    return null;
  }

  seen(device) {
    this.#db.prepare('UPDATE devices SET seen = ? WHERE id = ?').run(this.#now(), device);
  }

  removeDevice(person, device) {
    return this.#db.prepare('DELETE FROM devices WHERE id = ? AND person = ?').run(device, person).changes === 1;
  }

  removePerson(person) {
    return this.#db.prepare('DELETE FROM people WHERE id = ? AND owner = 0').run(person).changes === 1;
  }

  used(person) {
    return this.#db.prepare('SELECT bytes FROM traffic WHERE person = ? AND month = ?').get(person, month(this.#now()))?.bytes ?? 0;
  }

  spend(person, bytes) {
    if (this.person(person)) this.#db.prepare('INSERT INTO traffic VALUES (?, ?, ?) ON CONFLICT DO UPDATE SET bytes = bytes + excluded.bytes').run(person, month(this.#now()), bytes);
  }

  #together(change) {
    this.#db.exec('BEGIN IMMEDIATE');
    try {
      change();
      this.#db.exec('COMMIT');
    } catch (failed) {
      this.#db.exec('ROLLBACK');
      throw failed;
    }
  }
}
