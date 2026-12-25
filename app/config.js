// Where the encrypted copies are. The policy in index.html names the same address (a test compares them). With an
// address that ends in `.invalid` the page has only its sample data to show.
export const RELAY = 'https://time-tracker-relay.quiet-harbor-relay.workers.dev';
export const HAS_RELAY = !RELAY.endsWith('.invalid');
