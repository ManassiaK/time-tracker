// The keys and the envelope of docs/phone/PROTOCOL.md (sections 1 and 2) with nothing but WebCrypto and
// DecompressionStream: the same calls a phone's browser has. A reference for PLAN-COMPANION.md, and a check:
//   node envelope.mjs          (Node 20 or newer)
import { readFileSync } from 'node:fs';
const subtle = globalThis.crypto.subtle, te = new TextEncoder(), td = new TextDecoder();
export const hex = b => [...new Uint8Array(b)].map(x => x.toString(16).padStart(2, '0')).join('');
export const unhex = s => Uint8Array.from(s.match(/../g) || [], x => parseInt(x, 16));
export const unb64url = s => Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0));
export const b64url = b => btoa(String.fromCharCode(...b)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
const MAGIC = new Uint8Array([0x54, 0x54, 0x46, 1]), SALT = te.encode('TimeTracker phone feed v1');
export const MAX_PLAIN = 4 * 1024 * 1024;   // no blob of the feed comes near it; more is not ours

/** The keys under a root: the link key K of a feed, or a pairing code P. They cannot be taken out of the browser again. */
export async function derive(root, canSeal, forCheck) {
  const ikm = await subtle.importKey('raw', root, 'HKDF', false, ['deriveBits']);
  const bits = (info, n) => subtle.deriveBits({ name: 'HKDF', hash: 'SHA-256', salt: SALT, info: te.encode(info) }, ikm, n * 8);
  const [enc, mac, id] = await Promise.all([bits('enc', 32), bits('mac', 32), bits('id', 16)]);
  const k = {
    id: hex(id),
    enc: await subtle.importKey('raw', enc, { name: 'AES-CBC' }, false, canSeal ? ['encrypt', 'decrypt'] : ['decrypt']),
    mac: await subtle.importKey('raw', mac, { name: 'HMAC', hash: 'SHA-256' }, false, canSeal ? ['sign', 'verify'] : ['verify']),
  };
  // for the check below only: an app keeps just the two keys and the id. "app" is taken from the PC's write token, which no phone has.
  if (forCheck) Object.assign(k, { encHex: hex(enc), macHex: hex(mac), appHex: hex(await bits('app', 32)) });
  return k;
}
const join = (...parts) => { const out = new Uint8Array(parts.reduce((n, p) => n + p.length, 0)); let o = 0; for (const p of parts) { out.set(p, o); o += p.length; } return out; };
const signed = (name, iv, ct) => { const nm = te.encode(name); return join(MAGIC, new Uint8Array([nm.length]), nm, iv, ct); };

/** The body of an envelope, or null when it is not ours, not whole, or not the blob of that name. */
export async function open(k, name, env) {
  if (env.length < 68 || (env.length - 52) % 16 || MAGIC.some((b, i) => env[i] !== b)) return null;
  const iv = env.subarray(4, 20), ct = env.subarray(20, env.length - 32), tag = env.subarray(env.length - 32);
  if (!await subtle.verify('HMAC', k.mac, tag, signed(name, iv, ct))) return null;   // first, and in constant time
  return new Uint8Array(await subtle.decrypt({ name: 'AES-CBC', iv }, k.enc, ct));
}
/** The phone seals one thing only: a pairing code's blob, to hand its key to the Home Screen app. Tests seal the rest. */
export async function seal(k, name, body, iv) {
  const ct = new Uint8Array(await subtle.encrypt({ name: 'AES-CBC', iv }, k.enc, body));
  return join(MAGIC, iv, ct, new Uint8Array(await subtle.sign('HMAC', k.mac, signed(name, iv, ct))));
}
/** Unpacked, or null when it would be more than MAX_PLAIN: a reader never lets a blob fill the memory. */
export async function gunzip(b) {
  const reader = new Blob([b]).stream().pipeThrough(new DecompressionStream('gzip')).getReader();
  const parts = []; let n = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.length;
    if (n > MAX_PLAIN) { await reader.cancel(); return null; }
    parts.push(value);
  }
  return join(...parts);
}
export const gzip = async b => new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new CompressionStream('gzip'))).arrayBuffer());
export const hashOf = async json => hex(await subtle.digest('SHA-256', json)).slice(0, 8);
const appId = async (appHex, key) => hex(await subtle.sign('HMAC', await subtle.importKey('raw', unhex(appHex), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']), te.encode(key))).slice(0, 12);

// ---- the check
if (process.argv[1] && import.meta.url.endsWith(process.argv[1].split(/[\\/]/).pop())) {
  const v = JSON.parse(readFileSync(new URL('./vectors.json', import.meta.url), 'utf8'));
  let bad = 0;
  const ok = (what, yes) => { console.log((yes ? 'ok    ' : 'FAIL  ') + what); if (!yes) bad++; };
  const k = await derive(unb64url(v.key), true, true);
  if (process.argv[2] === 'seal') {   // what the other side has to open: gzip from this side
    console.log(hex(await seal(k, v.openFromBrowser.name, await gzip(te.encode(v.openFromBrowser.json)), unhex('c0c1c2c3c4c5c6c7c8c9cacbcccdcecf'))));
    process.exit(0);
  }
  ok('the keys and the id come out of the link key', k.encHex === v.enc && k.macHex === v.mac && k.id === v.id);
  const reader = await derive(unb64url(v.key));
  ok('a reader\'s keys open but cannot seal', await open(reader, v.seal.name, unhex(v.seal.envelope)) !== null && await seal(reader, 'head', te.encode('x'), unhex(v.seal.iv)).then(() => false, () => true));
  const w = await derive(unb64url(v.token), false, true);
  ok('the app key comes out of the write token, not the link key', w.appHex === v.app && k.appHex !== v.app);
  for (const [key, id] of Object.entries(v.appIds)) if (key !== 'about') ok('the id of the app ' + key, await appId(w.appHex, key) === id);
  ok('sealing gives the same bytes as C#', hex(await seal(k, v.seal.name, te.encode(v.seal.body), unhex(v.seal.iv))) === v.seal.envelope);
  const body = await open(k, v.open.name, unhex(v.open.envelope)), json = body && await gunzip(body);
  ok('a blob gzipped and sealed by C# opens', !!json && td.decode(json) === v.open.json);
  ok('and has the hash the index would name', !!json && await hashOf(json) === v.open.hash);
  const back = await open(k, v.openFromBrowser.name, unhex(v.openFromBrowser.envelope)), backJson = back && await gunzip(back);
  ok('a blob gzipped and sealed here opens', !!backJson && td.decode(backJson) === v.openFromBrowser.json);
  for (const [what, r] of Object.entries(v.refuse)) if (what !== 'about') ok('refused: ' + what, await open(k, r.name, unhex(r.envelope)) === null);
  const p = await derive(unb64url(v.pair.code), true, true);
  ok('a pairing code gives its own keys and id', p.id === v.pair.id && p.encHex === v.pair.enc && p.macHex === v.pair.mac && v.pair.link.endsWith('#p=' + v.pair.code));
  const pb = await open(p, 'pair', unhex(v.pair.envelope)), pj = pb && await gunzip(pb);
  ok('the code opens its blob, and the blob holds the link key', !!pj && td.decode(pj) === v.pair.json && JSON.parse(td.decode(pj)).k === v.key);
  ok('the link key does not open a pairing blob', await open(k, 'pair', unhex(v.pair.envelope)) === null);
  ok('a blob that unpacks past the limit is refused', await gunzip(await gzip(new Uint8Array(MAX_PLAIN + 1))) === null && (await gunzip(await gzip(new Uint8Array(MAX_PLAIN)))).length === MAX_PLAIN);
  process.exit(bad ? 1 : 0);
}
