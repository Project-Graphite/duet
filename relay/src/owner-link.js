import { readSettings } from './settings.js';
import { Store } from './store.js';

const { host, database } = readSettings();
const store = new Store(database);
console.log(`https://${host}/join#${store.inviteOwner()}`);
store.close();
