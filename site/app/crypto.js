// Keys and envelopes, as docs/phone/PROTOCOL.md has them (sections 1 and 2), with nothing but the browser's own WebCrypto
// and DecompressionStream. Started as docs/phone/reference/envelope.mjs; the tests hold it against the same vectors.
const subtle = globalThis.crypto.subtle, te = new TextEncoder();
const MAGIC = new Uint8Array([0x54, 0x54, 0x46, 1]), SALT = te.encode('TimeTracker phone feed v1');

/** Unpacking stops here: no blob of a feed comes near it. */
export const MAX_PLAIN = 4 * 1024 * 1024;

export const hex = b => [...new Uint8Array(b)].map(x => x.toString(16).padStart(2, '0')).join('');
export const unb64url = s => Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0));
export const b64url = b => btoa(String.fromCharCode(...b)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');

/** The two keys and the id under a root: the link key K of a feed, or a pairing code P. The keys can never be taken out of
 *  the browser again, and they only open: `canSeal` is for one root alone, a code the phone made itself. */
export async function derive(root, canSeal) {
  const ikm = await subtle.importKey('raw', root, 'HKDF', false, ['deriveBits']);
  const bits = (info, n) => subtle.deriveBits({ name: 'HKDF', hash: 'SHA-256', salt: SALT, info: te.encode(info) }, ikm, n * 8);
  const [enc, mac, id] = await Promise.all([bits('enc', 32), bits('mac', 32), bits('id', 16)]);
  return {
    id: hex(id),
    enc: await subtle.importKey('raw', enc, { name: 'AES-CBC' }, false, canSeal ? ['encrypt', 'decrypt'] : ['decrypt']),
    mac: await subtle.importKey('raw', mac, { name: 'HMAC', hash: 'SHA-256' }, false, canSeal ? ['sign', 'verify'] : ['verify']),
  };
}

function join(...parts) {
  const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
  let o = 0;
  for (const p of parts) { out.set(p, o); o += p.length; }
  return out;
}
const signed = (name, iv, ct) => { const n = te.encode(name); return join(MAGIC, new Uint8Array([n.length]), n, iv, ct); };

/** The body of an envelope, or null when it is not ours, not whole, or not the blob of that name. */
export async function open(k, name, env) {
  if (env.length < 68 || (env.length - 52) % 16 || MAGIC.some((b, i) => env[i] !== b)) return null;
  const iv = env.subarray(4, 20), ct = env.subarray(20, env.length - 32), tag = env.subarray(env.length - 32);
  if (!await subtle.verify('HMAC', k.mac, tag, signed(name, iv, ct))) return null;   // first, and in constant time
  return new Uint8Array(await subtle.decrypt({ name: 'AES-CBC', iv }, k.enc, ct));
}

/** Seals the one thing a phone ever seals: a code's blob, to hand its key to the Home Screen app. `iv`: 16 fresh bytes. */
export async function seal(k, name, body, iv) {
  const ct = new Uint8Array(await subtle.encrypt({ name: 'AES-CBC', iv }, k.enc, body));
  return join(MAGIC, iv, ct, new Uint8Array(await subtle.sign('HMAC', k.mac, signed(name, iv, ct))));
}

/** Unpacked, or null when it would be more than MAX_PLAIN: a blob never fills the memory. */
export async function gunzip(b) {
  const reader = new Blob([b]).stream().pipeThrough(new DecompressionStream('gzip')).getReader();
  const parts = [];
  let n = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) return join(...parts);
    n += value.length;
    if (n > MAX_PLAIN) { await reader.cancel(); return null; }
    parts.push(value);
  }
}
export const gzip = async b => new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new CompressionStream('gzip'))).arrayBuffer());

/** What `head` calls a blob by: the first 8 hex digits of SHA-256 over its JSON bytes. */
export const hashOf = async json => hex(await subtle.digest('SHA-256', json)).slice(0, 8);
