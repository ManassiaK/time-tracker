// The feed's envelope (docs/phone/PROTOCOL.md, section 2) with nothing but WebCrypto and DecompressionStream: the same
// calls a phone's browser has. A reference for PLAN-COMPANION.md, and a check:  node envelope.mjs  (Node 20 or newer)
import { readFileSync } from 'node:fs';
const subtle = globalThis.crypto.subtle, te = new TextEncoder(), td = new TextDecoder();
export const hex = b => [...new Uint8Array(b)].map(x => x.toString(16).padStart(2, '0')).join('');
export const unhex = s => Uint8Array.from(s.match(/../g) || [], x => parseInt(x, 16));
export const unb64url = s => Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0));
const MAGIC = new Uint8Array([0x54, 0x54, 0x46, 1]), SALT = te.encode('TimeTracker phone feed v1');

export async function derive(root) {
  const ikm = await subtle.importKey('raw', root, 'HKDF', false, ['deriveBits']);
  const bits = (info, n) => subtle.deriveBits({ name: 'HKDF', hash: 'SHA-256', salt: SALT, info: te.encode(info) }, ikm, n * 8);
  const [enc, mac, id] = await Promise.all([bits('enc', 32), bits('mac', 32), bits('id', 16)]);
  return {
    id: hex(id), encHex: hex(enc), macHex: hex(mac),   // the two hex strings are here for the check only: an app keeps just the keys
    enc: await subtle.importKey('raw', enc, { name: 'AES-CBC' }, false, ['encrypt', 'decrypt']),
    mac: await subtle.importKey('raw', mac, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign', 'verify']),
  };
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
/** Only tests seal on this side: the phone never writes. */
export async function seal(k, name, body, iv) {
  const ct = new Uint8Array(await subtle.encrypt({ name: 'AES-CBC', iv }, k.enc, body));
  return join(MAGIC, iv, ct, new Uint8Array(await subtle.sign('HMAC', k.mac, signed(name, iv, ct))));
}
export const gunzip = async b => new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer());
export const gzip = async b => new Uint8Array(await new Response(new Blob([b]).stream().pipeThrough(new CompressionStream('gzip'))).arrayBuffer());
export const hashOf = async json => hex(await subtle.digest('SHA-256', json)).slice(0, 8);

// ---- the check
if (process.argv[1] && import.meta.url.endsWith(process.argv[1].split('/').pop())) {
  const v = JSON.parse(readFileSync(new URL('./vectors.json', import.meta.url), 'utf8'));
  let bad = 0;
  const ok = (what, yes) => { console.log((yes ? 'ok    ' : 'FAIL  ') + what); if (!yes) bad++; };
  const k = await derive(unb64url(v.key));
  ok('the keys and the id come out of the link key', k.encHex === v.enc && k.macHex === v.mac && k.id === v.id);
  ok('sealing gives the same bytes as C#', hex(await seal(k, v.seal.name, te.encode(v.seal.body), unhex(v.seal.iv))) === v.seal.envelope);
  const body = await open(k, v.open.name, unhex(v.open.envelope)), json = body && await gunzip(body);
  ok('a blob gzipped and sealed by C# opens', !!json && td.decode(json) === v.open.json);
  ok('and has the hash the index would name', !!json && await hashOf(json) === v.open.hash);
  for (const [what, r] of Object.entries(v.refuse)) if (what !== 'about') ok('refused: ' + what, await open(k, r.name, unhex(r.envelope)) === null);
  if (process.argv[2] === 'seal') console.log(hex(await seal(k, 'names', await gzip(te.encode('{"v":1,"cats":["Spiele","Arbeit"],"apps":{"café.exe":["Café","Work",0]}}')), unhex('c0c1c2c3c4c5c6c7c8c9cacbcccdcecf'))));
  process.exit(bad ? 1 : 0);
}
