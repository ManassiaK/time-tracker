// Where the encrypted copies are. The policy in index.html names the same address (a test compares them). Until there is a
// relay both say `.invalid`, and the page has only its sample data to show.
export const RELAY = 'https://relay.invalid';
export const HAS_RELAY = !RELAY.endsWith('.invalid');
