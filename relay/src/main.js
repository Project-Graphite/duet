import { createRelay } from './relay.js';
import { readSettings } from './settings.js';
import { Store } from './store.js';

const { port, database, ...settings } = readSettings();
const store = new Store(database);
const relay = createRelay({ store, ...settings });

relay.server.listen(port, () => {
  console.log(`Duet relay for ${settings.host} on port ${port}`);
  if (!store.owner()) console.log(`Open this link on your PC to become the owner. It works once, for one day:\n${relay.ownerLink()}`);
});

for (const signal of ['SIGINT', 'SIGTERM']) process.once(signal, () => relay.close());
