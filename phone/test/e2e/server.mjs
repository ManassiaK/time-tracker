// The page and the relay behind a real connection, for the service worker's tests: Playwright cannot answer the browser's own
// look for a newer sw.js, and turns the browser's cache off as soon as it answers anything. Only this PC can reach it.
import { generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { createServer } from 'node:https';

const der = (tag, ...parts) => { const body = Buffer.concat(parts), n = body.length; return Buffer.concat([Buffer.from(n < 128 ? [tag, n] : n < 256 ? [tag, 0x81, n] : [tag, 0x82, n >> 8, n & 255]), body]); };
/** A certificate signed by itself, made for this run. The browser is told not to mind (browser.mjs). */
function certificate() {
  const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' });
  const how = der(0x30, Buffer.from('06082a8648ce3d040302', 'hex')), who = der(0x30, der(0x31, der(0x30, Buffer.from('0603550403', 'hex'), der(0x0c, Buffer.from('tests')))));
  const from = der(0x30, der(0x17, Buffer.from('200101000000Z')), der(0x17, Buffer.from('491231235959Z'))), serial = Buffer.concat([Buffer.from([1]), randomBytes(8)]);
  const what = der(0x30, der(0xa0, der(2, Buffer.from([2]))), der(2, serial), how, who, from, who, publicKey.export({ type: 'spki', format: 'der' }));
  const all = der(0x30, what, how, der(3, Buffer.from([0]), sign('sha256', what, privateKey)));
  return { key: privateKey.export({ type: 'pkcs8', format: 'pem' }), cert: `-----BEGIN CERTIFICATE-----\n${all.toString('base64').replace(/.{64}/g, '$&\n')}\n-----END CERTIFICATE-----\n` };
}

/** { port, answer, close }: `answer` is set by the phone that is in use, see page-kit.mjs. */
export async function serve() {
  const s = { answer: null };
  const server = createServer(certificate(), async (request, response) => {
    const parts = []; for await (const part of request) parts.push(part);
    const { method, headers } = request, got = await s.answer({ method, url: new URL('https://' + headers.host + request.url), headers, body: parts.length ? Buffer.concat(parts) : undefined });
    if (got.abort) { request.destroy(); return; }
    response.writeHead(got.status, got.headers); response.end(got.body);
  });
  await new Promise(done => server.listen(0, '127.0.0.1', done));
  return Object.assign(s, { port: server.address().port, close: () => new Promise(done => { server.close(done); server.closeAllConnections(); }) });
}
