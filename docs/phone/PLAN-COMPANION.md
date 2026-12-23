# Plan 1: the phone view (a web app and its relay)

For a Claude Code session. Read `docs/phone/README.md` (why, and what was decided) and `docs/phone/PROTOCOL.md` (the
contract) first. The other half, the Windows app that writes the feed, is `PLAN-DESKTOP.md`.

**The job.** Two small things:
1. **The relay**: a Cloudflare Worker with a D1 database that stores encrypted blobs it cannot read (PROTOCOL section 4).
2. **The page**: an installable web app at `https://manassiak.github.io/time-tracker/app/` that pairs with a PC by a
   one-time code, fetches the blobs, opens them on the phone and shows today, the history, the apps and the progress,
   in the app's own look. It only reads.

**Already decided, don't reopen** (reasons in `README.md`): a web app, not a store app; plain HTML, CSS and JavaScript
modules, **no library and no build step in what is served**, nothing loaded from anywhere but its own folder and the
relay; no account; **the key is never in a link**: it reaches the phone through a pairing code that works once
(PROTOCOL section 1) and stays there as keys that cannot be exported again; the phone never writes to the feed (the
one thing it ever stores on the relay is a pairing code of its own, on an iPhone: step 5); "today" is whatever the PC
says it is. Where this plan and PROTOCOL differ, PROTOCOL holds: change it first.

**The look.** `docs/phone/mockups/board-dark.png` and `board-light.png` are the screens; `mockups/prototype.html` is the
same thing to tap through. **Its CSS is the starting point** (the tokens are `site/style.css`'s, the bottom bar is the
app's rail lying down). **Its script is not**: it builds rows with `innerHTML` and inline styles, which the page's
policy forbids (step 3). British spelling. Durations exactly as the PC writes them.

The pictures show the look, not the rules. Where they differ from this plan, the plan holds:
- Their numbers are illustrations, typed by hand (the busiest hour would read "10 AM · 1h 00m", as `Fmt.Dur` writes
  an hour). The screenshots of step 6, made from the fixtures, replace them.
- The split bar's legend names every part, not only those over 30 minutes.
- The quests' line is the PC's own "New quests in 7h 12m", not "closes in".
- A limit shows its name with its kind as a small label, and "1h 40m of 2h 00m" as the PC's Limits page writes it.
- The Sites and Games tabs, which no picture shows, have name and time only.

## Where it can be built

All of it in a cloud session, except what needs the user: a Cloudflare account, a real phone, every merge into `main`
and every push to `gh-pages`.

- In the cloud image: Node 22, and Playwright 1.63.0 with its Chromium (`PLAYWRIGHT_BROWSERS_PATH` points at it, so
  nothing is downloaded). Not in it: `wrangler` (it comes with `npm ci` in `phone/`) and Mono.
- Mono is needed here for one thing only, the `TestDocs` change of step 7. `source/build.sh` does not run in the cloud
  image (it wants `/usr/lib/mono/4.8-api`; Mono 6.8 there has `/usr/lib/mono/4.5`). What works:

  ```sh
  apt-get update && apt-get install -y --no-install-recommends mono-mcs
  cd source && R=/usr/lib/mono/4.5 && mkdir -p build
  mcs -nologo -langversion:5 -target:library -out:build/core.dll -nostdlib -r:$R/mscorlib.dll -r:$R/System.dll \
      -r:$R/System.Core.dll src/Model.cs src/Store*.cs src/Tracker.cs src/Service.cs src/Extract.cs src/Core*.cs
  mcs -nologo -langversion:5 -out:build/tests.exe -r:build/core.dll tests/Tests*.cs
  (cd build && mono tests.exe); rm -rf build
  ```

  Today that ends with `2 FAILED, 2532 passed`. The two failures are "steam: the manifest's name for the install
  folder" and "steam: deeper inside, any case" (Linux paths, not yours). The output must be in `source/build`: the
  tests look two folders up for the docs and the page.
- The fixtures (`phone/fixtures/`) are written by the PC side's tool (PLAN-DESKTOP step 2). Until they are there, this
  half works on blobs written by hand (step 2).

**How the work moves between sessions.**
- Sessions start from `main`, so this folder has to be there first. It was written on the branch
  `claude/stoic-carson-le2cd3`; the user merges it, or asks a session to open a pull request.
- A cloud session works on the branch its session gives it and pushes there. With `claude/**` in the workflow's
  triggers (step 0) every push gets the Windows run and the Node job. It says in its commits that `test.bat` did not
  run. **It never pushes `main`, `gh-pages` or a tag.**
- Merging a cloud branch into `main` is the user's call: a pull request they ask for, or a PC session that pulls the
  branch, runs `.\test.bat` and pushes `main` as `CLAUDE.md` says.
- `main` stays releasable throughout. Until step 7 this half adds only `phone/` (never served, never compiled into the
  exe), three lines in `.gitignore` and the workflow's change of step 0, and **nothing appears under `site/`**:
  everything in `site/` goes public with every routine `git subtree push`.

## Layout

```
phone/                    all of this half
  package.json            dev dependencies only: wrangler, playwright (1.63.0, the cloud image's), a QR decoder
  package-lock.json       committed: `npm ci` needs it
  app/                    what will be served, and nothing else. Moves to site/app/ at go-live (step 7)
    index.html  app.css  app.js  config.js  files.js  crypto.js  feed.js  model.js  views.js  sw.js
    manifest.webmanifest  manifest-ios.webmanifest   (the second only while step 5's trick is tried or kept)
    fonts/                GoogleSansFlex-Regular.woff2, GoogleSansFlex-Medium.woff2, OFL.txt: copies of site/fonts/
    badges/               the badge pictures the page has: copies of site/img/badges/*.svg
    icons/                192, 512, maskable 512, apple-touch-icon
    demo/                 a sample feed as plain JSON
  relay/                  worker.js  schema.sql  wrangler.jsonc  README.md (how to deploy it)
  test/                   *.test.mjs for  node --test ;  e2e/*.test.mjs are the browser tests
  fixtures/               written by the PC side's tools\phone.cs (PLAN-DESKTOP step 2), as plain JSON: the shared truth
  tools/                  icons.html, fakepc.mjs, shots.mjs
```

- **The app folder is self-contained.** It has its own copies of the two fonts and of the badge pictures, so it loads
  nothing from outside itself, and the move in step 7 is one `git mv`.
- `phone/fixtures/` holds the plain JSON of every blob, `expected.json` (the PC's own answers for that data) and three
  QR fixtures. **No sealed blob is committed**: gzip's bytes differ between Mono, .NET Framework and a browser.
  `fakepc.mjs` seals the plain files for the tests.
- `files.js` holds the constant lists: the names of the badge pictures in `badges/`, used both to choose picture or
  letter and for the precache, and the app's other files; the precache is the two together. It sets them on `self`,
  so `index.html` (a plain script tag) and `sw.js` (`importScripts`) read the same lists.
- Split `views.js` when it grows; keep `model.js` free of the DOM so Node can test it.

## Step 0. Room for it in the repo

- `phone/package.json` (`"private": true`, `"type": "module"`) with exact versions and its `package-lock.json`.
  Scripts: `test:unit` (`node --test "test/*.test.mjs"`: the reader, the model and the relay), `test:e2e`
  (`node --test "test/e2e/*.test.mjs"`: the browser tests of steps 5 and 6, which drive the `playwright` library from
  `node:test`), `test` (both). Node 22 wants the pattern: `node --test test/` fails there. `playwright` is pinned to
  1.63.0 so that it finds the browser the cloud image has. For `wrangler` take the newest 4.x on the day, exact
  (4.177.0 ran everything step 1 needs in the cloud image, without a Cloudflare login).
- `.gitignore`: `phone/node_modules/`, `phone/.wrangler/` (wrangler's local database) and `phone/test/out/`.
- `.github/workflows/tests.yml`: `claude/**` beside `main` under `on.push.branches`, and a second job on
  `ubuntu-latest` with Node 22: `cd phone && npm ci && npm run test:unit`. **The browser tests are not in CI**: they
  run in the cloud session, which has the browser, before every push that touches `phone/app/` or `phone/relay/`. Say
  so in the commit. (To put them in CI later, the job needs `npx playwright install --with-deps chromium` first.) If
  the push is refused because it changes a workflow file, leave that file out and ask the user to make the change.
- `.gitattributes` is `* -text`: new files are LF, no BOM.
- **Nothing goes under `site/`** and `TestDocs` is not touched until step 7.

## Step 1. The relay (`phone/relay/`)

One Worker in plain JavaScript (`export default { fetch, scheduled }`, Web APIs only, so Node can import it in a
test), one D1 database, a daily cron. The whole behaviour is PROTOCOL section 4; this is how. *(check on the day)*
marks what could not be tried without an account and has to be checked against Cloudflare's dashboard and
documentation as they are then.

```sql
CREATE TABLE IF NOT EXISTS feeds (
  id      TEXT PRIMARY KEY,             -- 32 hex digits
  token   TEXT NOT NULL,                -- hex SHA-256 of the bearer token as sent
  made    INTEGER NOT NULL,             -- Unix seconds
  written INTEGER NOT NULL,             -- the last accepted write: the 90 days count from here
  dead    INTEGER NOT NULL DEFAULT 0,   -- 0 = live; else the Unix seconds since which it is a tombstone
  blobs   INTEGER NOT NULL DEFAULT 0,
  bytes   INTEGER NOT NULL DEFAULT 0,   -- of its blobs' bodies
  day     TEXT NOT NULL DEFAULT '',     -- the UTC day that `writes` counts
  writes  INTEGER NOT NULL DEFAULT 0
) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS blobs (
  feed TEXT NOT NULL, name TEXT NOT NULL, body BLOB NOT NULL, size INTEGER NOT NULL,
  hash TEXT NOT NULL,                   -- X-Hash: the first 16 hex digits of SHA-256 over body
  stored INTEGER NOT NULL,              -- X-Stored
  PRIMARY KEY (feed, name)
) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS codes (      -- pairing codes
  id TEXT PRIMARY KEY, body BLOB NOT NULL, made INTEGER NOT NULL
) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS counts (     -- the day's counters, and the day's salt
  day TEXT NOT NULL, what TEXT NOT NULL, n INTEGER NOT NULL DEFAULT 0, salt TEXT,
  PRIMARY KEY (day, what)
) WITHOUT ROWID;
```

`counts.what` is `writes` (all feeds together), `feeds` and `codes` (new ones in all), `feeds:<address>` and
`codes:<address>` (new ones from one address, scrambled), and `salt`. The tables are `WITHOUT ROWID` so that a row is
one written row in D1's count, which is what the free plan measures (tried in wrangler's local D1: a routine PUT
written as below reports three).

**Every request**
- `OFF` set to `1`: `503` with `Retry-After: 3600`, for everything, `GET /v1/` too.
- Every answer, errors included, carries PROTOCOL's headers: `Access-Control-Allow-Origin: https://manassiak.github.io`
  (fixed, never taken from the request), `Access-Control-Expose-Headers: X-Hash, X-Stored, X-Now, Retry-After`,
  `Cache-Control: no-store`, `Content-Type: application/octet-stream`, `X-Content-Type-Options: nosniff`. Never HTML.
  Errors have an empty body. `OPTIONS` is answered for completeness (`204`, `Access-Control-Allow-Methods: GET, POST`);
  the page never causes one.
- Only the paths of PROTOCOL's table exist. An id that is not 32 lower-case hex digits or a name that does not match
  `^(head|names|m-\d{4}-\d{2})$` is `400`; any other path or method is `404`. No path lists anything.
- "Now" is `env.NOW` when set (tests only), else the clock, in Unix seconds. A day is a UTC day. `Retry-After` on a
  `429` is the seconds to the next UTC day.
- **Every database error is caught** and answered with `503`, `Retry-After: 600` and the usual headers: an uncaught one
  would be Cloudflare's own error page, without the headers. When the error says a table is missing, the Worker runs
  the four statements above and does the request's work once more: **nobody runs `schema.sql` by hand**. `schema.sql`
  is the same text for reading; a test keeps the two equal.
- Every change to the database is one `db.batch(...)`, which D1 runs as one transaction.
- No `console` call anywhere in `worker.js` (a test looks): no id, token or address is ever logged.

**`PUT /v1/f/{id}/{name}`**, in this order:
1. The body: over 64 KB is `413` (by `Content-Length` before reading, and by what was read); under 68 bytes, a
   ciphertext that is not a multiple of 16, or not starting with the magic `54 54 46 01` is `400`.
2. The token: `Authorization: Bearer` and 43 base64url characters, else `401`.
3. The feed's row:
   - live, and the token's hash matches: go on; the answer will be `200`;
   - live or a tombstone, and another token: `401`. Nothing is counted and nothing is written;
   - a tombstone, and the same token: the feed comes back; the answer will be `201`. It is not counted as a new feed
     and `OPEN` does not stop it, but past 500 live feeds or 400 MB held it is `403`;
   - none: a new feed. `OPEN` set to `0`, 500 live feeds, or 400 MB held: `403`. Five new feeds today from this
     address, or 200 today in all: `429`. Else it is created; the answer will be `201`.
4. Counted from here on, so only after the token matched: 400 writes today to this feed, or 30,000 today in all: `429`.
5. A new name when the feed has 200 blobs, or a body that takes the feed over 2 MB: `413`.
6. One batch: the blob (body, size, hash, `stored` = now), the feed's row (`blobs`, `bytes`, `written`, `day`,
   `writes`, and for a feed that is created or comes back also `dead` = 0), and the day's `writes` counter. A new
   feed adds its two counters.
7. `201` or `200` with `{"every":300}`.

A routine PUT reads the feed's row and the old blob's `size`, nothing more: `blobs` and `bytes` are kept by adding and
subtracting, never by counting the feed's blobs again (D1 counts rows read as well).

Two rules for the creating PUT. Two first PUTs must not both win: insert with `INSERT OR IGNORE`, let every other
statement of the batch act only `WHERE` the feed's row holds this token, and read `meta.changes` to see who won; the
loser is `401`. And the feed is created, or brought back, **in the same batch as its first blob**, so that a failure
in between cannot swallow the `201` the PC relies on.

**`DELETE /v1/f/{id}/{name}`**: the token as above (`401`); no such feed is `404`; a tombstone is `204` and stays
one. Else it is a write like a PUT (rule 4, then one batch) and answers `204`, also when the blob was already gone.

**`DELETE /v1/f/{id}`**: the token as above; no such feed is `404`. Else the blobs go and the row becomes a tombstone
(`dead` = now, `blobs` and `bytes` 0, the token's hash kept): `204`, also when it already was one. It is not counted
and never refused for a limit: switching off must work on a busy day.

**`GET /v1/f/{id}/{name}`**: no such feed `404`; a tombstone `410`; no such blob `404`. With `?if=` equal to the
stored hash: `204` with `X-Stored` and `X-Now`, **without reading the body's column**. Else `200` with the envelope,
`X-Hash`, `X-Stored` and `X-Now`. D1 hands a BLOB back as a plain Array of numbers (so it did in wrangler 4.177's
local D1): bind the body as a `Uint8Array`, and answer with `new Uint8Array(row.body)`, which is right for an Array
and for a buffer alike. That conversion is why a blob is at most 64 KB: the free plan gives a request 10 ms of CPU.

**`POST /v1/p/{id}`**: a body over 1 KB is `413`, one that is no envelope `400`; 30 codes today from this address or
3,000 today in all: `429`; a code with that id that has not run out: `409`; else stored: `201`.
**`POST /v1/p/{id}/take`**: the code, if it is there and under 10 minutes old, is deleted and handed out in one
statement (`DELETE … WHERE id = ? AND made > ? RETURNING body`), so two takes cannot both get it: `200`. Else `404`.

**`GET /v1/`**: `{"ok":true}`, without touching the database.

**An address** is `CF-Connecting-IP`: an IPv4 address whole, an IPv6 one cut to its first 64 bits, and one fixed
word when the header is missing, as in a local run (a pure function exported from `worker.js`, tested directly). It
is counted as the first 16 hex digits of `SHA-256(the day's salt + address)`; the salt is 16 random bytes in that
day's `salt` row (`INSERT OR IGNORE`, then read). **This is scrambling, not secrecy**: the salt lies beside it, so
whoever runs the relay could undo it for that day. Say so wherever the relay is described, as PROTOCOL does.

**The cron** (once a day; "now" is `controller.scheduledTime`): codes older than 10 minutes are deleted; `counts` rows
of earlier days are deleted, and with them the salt and the scrambled addresses; live feeds whose `written` is older
than 90 days lose their blobs and become tombstones; tombstones older than 400 days are deleted. Cloudflare keeps
deleted rows restorable for some days (7 on the free plan when this was written) *(check on the day)*.

**Limits and switches.** All limits are one block of constants at the top with PROTOCOL's values (KB and MB are
1,024s), each overridable by a variable of the same name in `env`, so that the tests can lower them (a variable
arrives as text: turn it into a number):

```js
const LIMITS = { BLOB: 65536, FEED_BLOBS: 200, FEED_BYTES: 2097152, FEED_WRITES: 400, WRITES: 30000,
                 NEW_PER_ADDRESS: 5, NEW: 200, LIVE_FEEDS: 500, HELD_BYTES: 419430400,
                 CODES_PER_ADDRESS: 30, CODES: 3000, CODE_BYTES: 1024, CODE_SECONDS: 600,
                 FEED_DAYS: 90, TOMBSTONE_DAYS: 400, EVERY: 300 };
```

`wrangler.jsonc` holds: `name` (chosen with the user, final: below), `main` `worker.js`, a `compatibility_date`, the
D1 binding `DB`, the cron (`"triggers": { "crons": ["17 3 * * *"] }`), `"observability": { "enabled": false }` and
`"keep_vars": true`. **It does not list `OPEN` or `OFF`.** The two switches for a bad day are variables set in the
dashboard: a missing `OPEN` means open, `0` closes it to new feeds; a missing `OFF` means on, `1` answers everything
with `503`. `keep_vars` is what stops the next deploy from wiping them. `NOW` and the limit overrides are for tests and
are never set on the live relay.

**The free plan, truthfully.** As Cloudflare's documentation said in December 2026 (check again when deploying; links in
`README.md`): 100,000 Worker requests a day for the whole account, 10 ms of CPU a request; D1 5 million rows read and
100,000 rows written a day, 500 MB a database, and since September 2026 queries fail once a daily limit is hit.
- **Requests.** Every request counts, also a `404` and `GET /v1/`. Anyone can use up the day's 100,000, on purpose or
  by putting the address on a busy page. From then until midnight UTC Cloudflare answers by itself, every PC shows
  "problem" and every phone its last numbers. The Worker cannot defend its own quota: being called is what is counted.
  The cure is the operator's: a custom domain with a rate-limit rule in front of the Worker, or the paid plan.
- **Rows written.** One PUT writes three rows (the blob, the feed's row, the day's counter), so the 30,000 writes a day
  that the relay allows are 90,000 of the 100,000. In normal use a PC makes about 130 PUTs a day (the heartbeat rule
  of PROTOCOL section 5), so the free plan carries roughly 200 PCs. The last 10,000 rows are for pairing codes (four
  rows each: three to store, one to take), new feeds' counters, and deletions (every stored blob costs one more row
  when it goes). With every cap reached on one day the sum can pass 100,000; the database then refuses, and the relay
  answers `503` until midnight UTC.
- **The caps bound storage and normal growth, not availability.** Don't write anywhere that they keep the relay safe.

**Tests** (`phone/test/relay.test.mjs`). The handlers are called in Node, each call with its own clock:
`worker.fetch(request, env)` and `worker.scheduled({ scheduledTime }, env)`, where `env` is the local `DB` from
wrangler's `getPlatformProxy({ configPath, persist })` (a real local D1, ready in half a second, no login, no
network) plus the test's own `NOW`, limits and switches, and the request carries its own `CF-Connecting-IP`. Set
`WRANGLER_SEND_METRICS=false`. They check:
- every row of PROTOCOL's request table and every row of its error table, with the headers on each kind of answer;
- the same bytes come back; a blob of exactly the limit goes in and comes out the same, one byte more is `413`;
- `?if=`; a second token is `401` and is not counted; `201` then `200`; two first PUTs at once, one wins;
- delete the feed: GET is `410`, a PUT with another token `401`, a PUT with the same token `201` and the old blobs
  are gone; the same after 90 days; a tombstone is gone after 400 days;
- codes: `201`, `409`, taken once and then `404`, two takes at once, run out after 10 minutes, too big;
- each limit trips, and the per-feed, per-address and per-day counts start again the next day;
- `OPEN=0` refuses new feeds while old ones go on and a tombstone comes back; `OFF=1`;
- an empty database: the first request makes the tables (a missing table shows as an error whose message holds
  `no such table`); a database that throws (a fake `DB`): `503` with the headers;
- a routine PUT's batch reports `meta.rows_written` 3 in all and reads a handful of rows, not the feed's blobs;
- no path lists anything; `worker.js` has no `console` call; `schema.sql` equals the Worker's statements.

One more test starts the real thing, `wrangler dev --local --persist-to <a temporary folder> --var NAME:value`, and
looks at it from outside: an answer's headers on the wire, and the cron through `GET
/cdn-cgi/handler/scheduled?cron=17+3+*+*+*&time=<ms>`. With wrangler 4.177 that hands the handler the time as its
`scheduledTime` (`/__scheduled` ignored the time); check with the pinned version. That runtime has no clock to fake:
what depends on age there is done with `NOW`, or by ageing rows with SQL (`wrangler d1 execute <database name>
--local --persist-to <the same folder> --command "UPDATE …"`). Step 6 starts its relay the same way.

**`phone/relay/README.md`**: deploying, written for the user, who does it once, without Node on their PC. One path,
spelled out; every menu name in it is *(check on the day)*, because the dashboard moves:
1. **The name comes first, and it is final.** The relay's address is `https://<worker name>.<account
   subdomain>.workers.dev`. It is public, and it is inside every published exe, so neither part can change later
   without cutting installed copies off until they update. Choose the account's subdomain (Workers & Pages, the
   account's subdomain, Change) and the Worker's name before the address goes anywhere.
2. Create the D1 database in the dashboard, named like the Worker, and tell Claude its id; a session commits it into
   `wrangler.jsonc` (it is an identifier, not a secret), and it has to be on `main` before the next step: the build
   reads the file from there. *(check on the day: a newer wrangler may create the database at the first deploy when
   the binding has no id; then this step falls away.)*
3. Connect the repository: Workers & Pages, import a repository, root directory `phone/relay`, production branch
   `main`, builds for other branches off, build watch path `phone/relay/*` (so that only a change to the relay
   deploys it). The Worker's name in the dashboard must be the `name` in `wrangler.jsonc`, or the build fails.
4. Open `https://…/v1/` and see `{"ok":true}`. The tables make themselves at the first real request.
5. Check that the Worker's logs are off (its settings, Observability). **Never run `wrangler tail` on the live relay
   and never open its live logs**: they would show feed ids.
6. Tell Claude the address.
- Where the two switches are (the Worker's settings, Variables: add `OFF` = `1`, or `OPEN` = `0`; remove to undo) and
  that a variable changed there takes effect at once *(check on the day)*.
- Which numbers to watch (the Worker's requests a day against 100,000; the database's rows written against 100,000 and
  its size against 500 MB), and what to do when the requests run out (the two cures above).
- What whoever runs the relay sees and what not: PROTOCOL's "What the relay can and cannot see", in full.
- Whether signing up needs a payment card was not checked.

Instead of the dashboard, a cloud session can deploy (`npx wrangler d1 create`, `npx wrangler deploy`) if the user
gives it a Cloudflare API token through the session's credential form (never pasted into the chat, never committed)
and allows `api.cloudflare.com` in the session's network settings. Any script run against the live relay sends a
`User-Agent` that names it: Cloudflare turns requests without one away before the Worker sees them.

## Step 2. Reading the feed (`crypto.js`, `feed.js`, `model.js`)

**`crypto.js`** is `docs/phone/reference/envelope.mjs` without its self-check and its Node import: `derive`, `open`,
`seal`, `gunzip`, `gzip`, `hashOf` and the hex and base64url helpers. It already passes `reference/vectors.json`
against the C# side. What must survive the copy:
- `derive` imports the two keys as **non-extractable** `CryptoKey`s and returns them with the id. Leave its
  `forCheck` parameter out of the served file: the tests prove the keys by what they seal and open.
- `open` checks the tag before anything is decrypted and refuses a wrong length or magic.
- `gunzip` is a reader loop that **stops at 4 MB** (`MAX_PLAIN`) and gives `null`. Never unpack with
  `new Response(…).arrayBuffer()`: that has no limit.
- `seal` and `gzip` are there for one thing: the pairing code an iPhone makes for its Home Screen app (step 5).
  `seal` is handed its IV: 16 fresh bytes from `crypto.getRandomValues`.

**`feed.js`** does what PROTOCOL section 6 says, and nothing else:
- **`pair(code)`**: 22 base64url characters or it is not a code. `derive(P)`, `POST /v1/p/{id}/take`, `open` with the
  name `pair`, `gunzip`, read `{"v":1,"k":…}`, `derive(K)`, store. A `404` reads "This code was used already or has
  run out. On the PC, choose Show code for a new one." A blob that P does not open reads the same.
- **Storage** (IndexedDB): the feed's id, the two keys as `CryptoKey` objects, the highest `at` seen, when it was
  paired; and every blob **as it came, still sealed**, with its `X-Hash`, `X-Stored`, `X-Now`, the phone's own time of
  the fetch and the hash of its JSON. A blob is opened into memory when a view needs it. **Raw K is not kept**: the
  one exception is a Safari tab on an iPhone or iPad, until the hand-over of step 5 is done or dismissed. Ask
  `navigator.storage.persist()` and never assume the answer.
- **Why sealed and non-extractable**: browser storage belongs to the host, not the folder. Every page published under
  `manassiak.github.io` shares this IndexedDB, and the app's policy does not apply to those pages. A script that gets
  in there can use the keys while it runs but cannot carry them away. The rule that goes with it is the user's to
  accept (below, "Ask the user").
- **`refresh()`**: `GET …/head?if=<the X-Hash of its copy>`. `204`: only the age changes. `200`: open, check `v`,
  **refuse a `head` whose `at` is lower than the highest seen**, keep. Fetched when the page opens, comes back to
  the front, is pulled down or refreshed by its button, and every 60 s while visible.
- **`names()`, `month("2026-11")`**: fetched when the hash in `head` differs from the copy's. After opening, the hash
  of the JSON must be the one in `head`. If not: fetch `head` once more; if it still does not match, the blob is
  **never shown and never kept**: the previous copy stays, with its age, or the view says "This month hasn't arrived
  yet" and tries again at the next `head`. A listed month that answers `404` is treated the same. A month that
  `head.months` does not list has no data.
- **Age**: `X-Now - X-Stored` of `head` plus the phone's own time since the fetch (never negative). When `head.at` is
  more than 36 hours behind the phone's own clock, the date is shown too, whatever the headers say.
- **Answers**: `404` on `head`: before any copy, waiting for the PC's first one; with a copy, the copy stays with its
  age. `410`: "This PC no longer shares with this phone." A fetch that is rejected reads "Offline" when
  `navigator.onLine` is false and "Can't reach the relay" when it is true (Cloudflare's own error pages carry no CORS
  headers, so they arrive as a rejected fetch). Every other status counts as "Can't reach the relay".
- **Requests** are plain `fetch(url)` and `fetch(url, { method: 'POST', body: bytes })`: no `headers`, the body a
  `Uint8Array` (a `Blob` with a type would add a content type), so the browser never sends a preflight. The page
  itself never adds a `User-Agent`; the browser's own is enough.
- K and codes never go into a log, an error text or an address (the one address a code is ever in is the `#p=` it
  arrives with).

**`model.js`**: pure functions from blobs to what the screens show. The rules are the PC's: port them, don't invent.
Every total over more than one row is the sum of the rows, rounded once at the end. The time is the PC's: "now" is
`head.at + head.off`, "today" is `head.today`; the phone's clock is used for the 36 hours and for nothing else.

| What | The PC's rule (file) |
|---|---|
| durations | `Fmt.Dur`, `Fmt.DurShort`, `Fmt.HourLabel` (`Model.cs`). Seconds rounded to whole, half away from zero; under 60 "45s"; then minutes cut, not rounded. `Dur`: "12m", "3h 05m", "2,031h 05m". `DurShort` drops zero minutes and does not pad: "20m", "1h", "1h 5m". `HourLabel`: "12 AM", "9 AM", "12 PM", "3 PM" |
| clock times and dates | **The phone's own fixed form**, because the feed carries no language (the PC writes `h:mm tt` and its dates in Windows' language: `Tracker.PausedText`, `Fmt.ShortDay`): `h:mm AM/PM`, the hour not padded, seconds cut; "20 Dec", "5 Jan 2025" in another year than today's, "Wednesday, 23 December" above a day. Always in the PC's time: `at + off`, `until + off`; `fl` counts from the calendar midnight of `d` and can pass 86400 |
| a row's category | its rule category, else its app's from `names` (`Service.RowCategory`, `Service.cs`). An app id that `names` does not have yet shows as "Unknown app" under Other |
| category colours | PROTOCOL, `names`. The two custom colours are cyan `#78d9ec` dark, `#12b5cb` light, and purple `#c58af9` dark, `#9334e6` light (`Theme.cs`) |
| hour order | from `dayStart`: `(hour - dayStart + 24) % 24` (`Service.GetSummary`) |
| a period | today, 7 days, 30 days, all time (`CorePeriod.cs`): n days end today and start n - 1 days before; all time starts at `first`. The days counted run from the later of the start and `first` to today, at least 1; the daily average is the total over those days (`Service.GetSummary`: `Days`, `DailyAvg`) |
| bars | `Summary.Kind` (`Service.GetSummary`, `Service.cs`): one day gives 24 hours in hour order; up to 92 days one bar a day, empty days too; longer, one bar a week from Monday (`MondayOf`), beginning with the week that holds the start |
| against before | `Service.GetComparison`, `UpTo`, `Recorded` (`Service.cs`): the same number of days just before. When the period ends today, the earlier period's last day is cut at the same time of day, and the hour the cut falls in counts in part. Nothing for all time, and nothing when recording began later than the earlier period's first day by more than a fifth of its days. The label: "vs yesterday at this time", "vs the day before" (a past day), "vs the 7 days before", "vs the 30 days before" |
| the chip's sentence and tone | `MainForm.ChipFor` (`MainFormRender.cs`; PLAN-DESKTOP step 2 moves it into a core file, unchanged). None when both sides are under 60 s. Under 60 s apart: "About the same as yesterday at this time". Else "▲ 1h 05m more than …" or "▼ 42m less than …", the label without its "vs ". Tone: the sum over categories of `Categories.Tone` (`Model.cs`: Work +1, Social and Entertainment -1, the rest 0) times (now minus before), categories that only the earlier period has included; neutral while that is under 5 minutes either way, else its sign |
| the split bar | `MainForm.RenderHero` (`MainFormRender.cs`): one part per category with 1 s or more, biggest first. Its legend is "Work 2h 21m" for every part in that order (`HeroPanel` in `Hero.cs` draws as many as fit on its one line; the phone wraps) |
| the tiles | `MainForm.RenderHero`. A day: "Busiest hour" as "2 PM · 48m" (the first of the biggest; none on an empty day); "Most used", the top app's name cut at 24 (`Fmt.Clip`), "—" without one; "First – last" only with `fl`; the fourth is "PC on" with `Fmt.Dur(on)` from 60 s, else "Apps" with the number of apps that day. A period: "Daily average", "Busiest day" or "Busiest week", "Most used", "Apps" |
| top apps today | `GlanceForm.Fill` (`Glance.cs`; core after PLAN-DESKTOP step 2): the day's apps biggest first, without ignored apps and those under 30 s; the first five (`GlanceForm.TopApps`); then "+1 more app" or "+n more apps". A row's bar is its share of the day's total, in its app's category colour |
| the app list | `MainForm.RenderList` (`MainFormRender.cs`) and `AppList.Text0` to `Text3` (`AppList.cs`): the name, with "(not tracked)" for flag 1; `Fmt.Dur`; the share of the period's total as a whole per cent, **half to even** as C#'s `Math.Round` does it (12.5 is 12, where JavaScript's `Math.round` gives 13); the change: no column without a comparison (all time, or too little before), empty for a new app (under 1 s before and 60 s or more now), "–" under 60 s apart, else "▲ 40m" or "▼ 25m". Its colour is the sign of the change times the category's tone |
| websites | `Service.GetSites` (`Details`, `CoreFeatures.cs`): the `s` rows summed over browsers by name, case ignored, the first spelling kept, biggest first. Name and time only |
| games | `Service.GetGameTimes` (`CoreFeatures.cs`): every row whose category (its rule category, else its app's) is exactly `Games` and whose app is not a launcher (flag 2), added up per app, biggest first. Decided per row, not per app |
| the state line | `GlanceForm.Fill` (`Glance.cs`; core after PLAN-DESKTOP step 2) and `Tracker.PausedText` (`Tracker.cs`). `active`: "Tracking · " and the app's name through `Fmt.Clip(28)` (27 characters and "…"). `idle`: "Paused · you're away". `paused`: "Paused" when `until` is 0; "Paused until 3:40 PM" when it ends on the PC's calendar date of now; "Paused until tomorrow, 4:00 AM" on the next date; later "Paused until Thu 4:00 AM". `ignored`: "Not tracking · ignored app". `none`: "Waiting for a window". A focus session replaces this line on the PC and is not in the feed in v1 |
| a limit | `LimitsDialog.Reload` (`DialogsRecords.cs`): "1h 40m of 2h 00m", and " · reached" when `over` |
| the streak line | `GlancePanel.PaintGame` (`Glance.cs`): "No streak yet" when `streak` is 0 and `todayCounts` is false, else "57-day streak" |
| level and XP | The bar and the ring are `GameState.LevelFraction` (`CoreGame.cs`): `(xp - levelStart) / (nextLevel - levelStart)`, kept between 0 and 1, and 0 when `nextLevel` is not above `levelStart`. The line is the mock-up's, "12,340 of 13,000 XP · 660 to go" (`xp`, `nextLevel`, and `nextLevel - xp`, never under 0: `GameState.XpToNext`), with "+180 XP today" under it; whole numbers with a comma between thousands, as `Game.Num` writes them. "57 days", "1 day" (`GamePaint.Days`, `GameUi.cs`) |
| the quests' countdown | `GamePaint.QuestsLeft` (`GameUi.cs`): nothing when `left` is under 0; else "New quests in " and `Fmt.DurShort` of the seconds left rounded up to the whole minute, at least one minute. The seconds left are `game.left` minus the age (as above) |
| hours tracked | `Game.Span` (`CoreGame.cs`): from 10 hours on, whole hours cut, "2,031h"; under that, "4h" when less than a minute lies over the whole hour; else `Fmt.Dur` |

**Tests** (`node --test`):
- the vectors, against `phone/app/crypto.js`: everything `node reference/envelope.mjs` checks, the pairing code and the
  4 MB limit included;
- every fixture sealed by `fakepc.mjs` opens and equals its plain JSON, and its hash is the one `head` names;
- **every number and string in `fixtures/expected.json` (the PC's own answers) comes out of `model.js` the same.** A
  row of the table that `expected.json` does not cover gets a test from the cases written in the row, and a line in
  the session's report, so that the PC side can add it;
- a `v` from the future, a wrong tag, a `head` older than one seen, a listed month that is missing and a hash
  mismatch that stays each do what PROTOCOL section 6 says, against a fake `fetch`;
- the three QR fixtures decode with an independent decoder from `devDependencies` (`jsqr`, for example): `qr-link.txt`
  (37 lines of `#` and `.`) to `pair.link` of `reference/vectors.json`, `qr-v1.txt` and `qr-v10.txt` to the two
  strings PLAN-DESKTOP step 5 names. The decoder wants pixels: draw each module a few pixels wide with four modules
  of white around.

Tests that need a fixture file skip while it is absent and say so; step 6 is not done while one skips. Until the PC
side's tool exists, write a `head`, a `names` and a month by hand from PROTOCOL's examples into `phone/test/hand/`
(make `names` cover every app id the other two use) and delete them when the real fixtures arrive.

## Step 3. The shell, pairing and Today

**`index.html`**: one page, `<script type="module">`, `referrer` `no-referrer`, `robots` `noindex`, and the policy in a
`<meta http-equiv="Content-Security-Policy">`:

```
default-src 'none'; script-src https://manassiak.github.io/time-tracker/app/; style-src 'self'; img-src 'self';
font-src 'self'; manifest-src 'self'; connect-src 'self' <the relay's origin>; base-uri 'none'; form-action 'none';
require-trusted-types-for 'script'
```

- `connect-src` needs `'self'` beside the relay: without it the page cannot fetch its own `demo/`.
- `config.js` holds the relay's address; a test keeps it equal to the second source of `connect-src`. **Until the
  relay exists (step 7) both hold `https://relay.invalid`, and with that value the page offers sample data only.**
- **Feed strings reach the page only through `textContent` or `createTextNode`.** No `innerHTML`,
  `insertAdjacentHTML` or markup built from feed data, anywhere. App and site names are not the user's alone: an exe's
  version information or a web page's title can end up in one.
- Bar widths, colours and `--` variables are set from script on the element (`el.style.width`, `setProperty`), never
  as `style=` in markup, and no `<style>` is made by script: the policy drops both, and only the console says so.
- `require-trusted-types-for` also covers the service worker's address: in Chromium
  `navigator.serviceWorker.register('./sw.js')` throws under this policy. Where `window.trustedTypes` exists, make
  the address with one policy whose `createScriptURL` returns that one fixed string whatever it is given; elsewhere
  pass the plain string. It is the only policy the page makes.
- `frame-ancestors` cannot be set from a `<meta>`, and GitHub Pages sends no headers of ours. So the page checks
  `window.top === window.self` at start and shows nothing inside a frame.
- A Node test reads the served scripts and fails on `innerHTML`, `insertAdjacentHTML`, `outerHTML`,
  `document.write`, `eval` and `new Function`.

**Pairing.** At start, a fragment `#p=` with 22 base64url characters is a code; anything else is not. Take the code,
remove the fragment with `history.replaceState` (cosmetic: the browser's history keeps the address it opened, which is
why the code works only once), then `pair(code)` and fetch `head`. "Paste a code instead" does the same from a text
field that takes the link or the 22 characters. A code while already paired asks first and takes it only after a yes,
so a no leaves the code unused. The page remembers the id of the last code it took and of the last it made itself,
and ignores a start with either.

**First start** (no key): the pair screen of the mock-up. Its steps: "On your PC, open Time Tracker and choose
**Tools > Phone**." "Choose **Set up**, then **Show code**." "Point this phone's camera at the code and open the
link." Under them "Paste a code instead" and "Look around with sample data", which runs the same code on `demo/`'s
plain blobs under a "Sample data" banner. `demo/` is a copy of the plain fixtures once they exist (a test keeps the
two equal).

**The top line is always there**: the state and the age, from PROTOCOL section 6. Numbers that are old stay on screen
with their age; never a blank page.

| When | It reads |
|---|---|
| a fresh `head` | "Tracking · Code · updated 2 min ago" ("updated just now" under a minute) |
| no new `head` for 15 minutes while `state` is `active`, 45 in any other state | "No update since 2:05 PM" |
| `at` more than 36 hours behind the phone's clock | the date as well: "as of 20 Dec, 4:05 PM", "No update since 20 Dec, 2:05 PM" |
| a fetch failed, the phone is offline | "Offline · as of 4:05 PM" |
| a fetch failed, the phone is online | "Can't reach the relay · as of 4:05 PM" |

**The header** has the screen's title, a refresh button and the cog.

**Today**: the mock-up, top to bottom: day switcher, total, the chip, the split bar with its legend, by hour, four
tiles, the streak card (the streak line, the level pill, the XP bar, today's quests), top apps, limits. The day
switcher walks back through the months, not past `first` and not past today; a day without data says "Nothing
recorded on this day." (today: "Nothing recorded yet today.", as `MainForm.NothingText` has it). The streak card and
the limits belong to today and are left out on any other day. A limit shows `name`, its kind as a small label
("category", "app", "website") and the sentence of the table. With `game` `null` the streak card is left out.

**States to build, and to show in a picture each:**
- the browser is too old: without `DecompressionStream` or `crypto.subtle` (PROTOCOL section 6 names the versions)
  one screen says so, and nothing else runs. Never the "won't open" state for this;
- the code was used or ran out;
- waiting for the first copy (`404` on `head`);
- "This PC no longer shares with this phone." (`410`);
- "Can't reach the relay" against "Offline";
- a blob that won't open: the previous copy stays with its age, and a line says the newest copy could not be read;
- a `v` too new ("Update this page");
- `more` ("Older months are still arriving"); "This month hasn't arrived yet";
- paused, away, an empty day, no `game`;
- the relay is not set yet: sample data only.

Light and dark from the system, a switch in the sheet; `prefers-reduced-motion`; safe-area insets; text in `rem` so
the phone's text size works; targets 44 px; every chart has its numbers as text for a screen reader, and no
meaning rests on colour alone.

## Step 4. History, Apps, Progress, the sheet

- **History**: 7 days, 30 days, all time: the PC's periods. Total and daily average, the chip (none for all time),
  bars per day up to 92 days and per week from Monday beyond (`Summary.Kind`), the month as a calendar shaded by
  time, the days as a list, each with its total and its change against the day before, written as the table writes
  an app's change (none where the table has no comparison; today reads "so far"); a tap on a day opens it in Today.
  Fetch only the months a view needs, the months of the period before included, for the chip. While `more`, all time
  says that older months are still arriving.
- **Apps**: Apps, Categories, Sites, Games for a period (today, 7 days, 30 days, all time). Apps and Categories:
  name, time, share, change against before, by the table's rules. **Sites and Games: name and time only**: the PC has
  no share and no change for them, and a site's rows carry no hour to cut at. A tap on an app opens its own page:
  its bars for the period and its total. Ignored apps are marked "(not tracked)".
- **Progress**: level ring and `title`, the XP line, streak and best, today's quests with their countdown, the newest
  badges as medals, then four facts: hours tracked (`seconds`), most used (`top`), next reward (`next`, as "Lv 100";
  left out without one), tracking since (`first`). The page knows no quest and no badge by name: it draws what the
  feed says, the typing quest's ready-made "Typing goal" included.
  - A medal's colour is its `tier`: 1 to 6 and 8 are in `site/style.css` (`.bronze` to `.master`, `.special`); 7,
    Legend, is `#e02e48` with a gold ring (`GamePaint.TierColor`, `GameUi.cs`).
  - A medal shows `badges/<art>.svg` when `art` is in `files.js`'s list of pictures, else the badge's first letter.
    **The page never asks for a picture to find out**: a `404` is a console error. A Node test checks the list
    against the folder both ways.
  - The page has pictures for 18 families today (about 48 KB), so most real badges show the letter medal until more
    art is exported. That is expected; say so when showing the screen.
- **The sheet** (the cog): paired since, last update, the PC's day start, the PC app's version (`head.app`), light or
  dark, install hint, "Update" when a new version of the page waits, and "Unpair this phone…" (asks; deletes the keys
  and the cache on this phone only, and says that the PC's page has "Disconnect phones…" to cut every phone off and
  "Turn off…" to stop sharing).

## Step 5. Installable, offline, and the iPhone's separate storage

- `manifest.webmanifest` (`name` and `short_name` "Time Tracker", `start_url` and `scope` `./`, `display`
  `standalone`, colours of the dark theme), icons 192, 512, maskable 512 and an Apple touch icon, rendered with
  Playwright from `phone/tools/icons.html` (the clock on the app's blue tile).
- `sw.js`: a versioned precache of every file of the app (`files.js`'s list); cache first for those.
  - Every precache request is `new Request(url, { cache: 'reload' })`. A plain `cache.addAll` reads through the
    browser's HTTP cache, and GitHub Pages lets files be cached for ten minutes: a new version would be built from
    old files.
  - **It never calls `respondWith` for a request outside its own folder.** Requests to the relay are never touched
    and never cached by it (the app keeps what it opened).
  - A new version waits, and the app offers "Update". That is a courtesy for ordinary updates, **not a lock**: the
    browser fetches `sw.js` by itself, and a changed page reaches installed apps without a tap, usually within a day.
  - The version, a constant in `sw.js`, is the first 8 hex digits of SHA-256 over the precached files; a Node test
    fails when a file changed and the version did not, and prints the value to paste (so there is still no build
    step). The same test checks that every file of the folder except `sw.js` and `fonts/OFL.txt` is in the list
    and every name in the list exists, and that every `src=`, `href=` and `url(` in `index.html` and `app.css`
    exists.
- Android: the installed app shares its storage with the browser that installed it. Offer "Install" on
  `beforeinstallprompt`.
- Camera scanning inside the app is not in v1 (iOS has no `BarcodeDetector`; it would need a decoder library).

**iPhone and iPad.** What is sure:
- **A Home Screen app does not share storage with Safari** (WebKit bug 181849; only cookies are copied at install
  since iOS 17.2, and a key must never be in a cookie). So scanning the code pairs Safari, and the app added to the
  Home Screen starts unpaired.
- **In a Safari tab the pairing does not last**: WebKit deletes what a page's script stored after seven days of
  Safari use without a visit to it. Only the Home Screen app is exempt. So in Safari, adding to the Home Screen is the
  main action, and the page says that a pairing left in Safari can vanish after about a week and then needs the PC's
  code again.
- A Safari tab is where `navigator.standalone` exists and is `false`; the Home Screen app is where it is `true`.

**The sure way, always built.** Only a one-time code is ever on the clipboard or in an address, never K.
1. After pairing in a Safari tab the page keeps raw K (the one exception of step 2) and shows the hand-over: "Add to
   Home Screen" with its two steps (Share, then Add to Home Screen), a **"Copy code"** button, and the sentence that
   the code works once, for ten minutes.
2. "Copy code" makes a code of its own in the tap: a new P2 (16 bytes from `crypto.getRandomValues`), copied at once
   (`navigator.clipboard.writeText`, which needs the tap), then K sealed under `derive(P2)` as PROTOCOL section 1
   says (`{"v":1,"k":…}`, gzip, the name `pair`) and `POST /v1/p/{id}`. If storing fails (a `409` too) the page says
   so: the copied code is then worth nothing, and the next tap makes a new one. So does a tap after ten minutes.
3. The Home Screen app, unpaired, leads with **"Paste"**: `navigator.clipboard.readText()` on the tap, and a text
   field beside it for a paste by hand. Then `pair(code)` as everywhere.
4. Back in Safari the page offers **"Forget the key here"** (the keys and the cache go: the Home Screen app is the one
   that lasts) and "Stay in Safari" (raw K goes, the pairing stays; a hand-over later needs the PC's code again).
   Either ends the exception: from then on no raw K is stored anywhere.

**The trick to try on a real iPhone**, which may spare the paste. In the same tap as "Copy code", put `#p=<P2>` back
into the address (`history.replaceState`), and give iOS a manifest without `start_url`: a second file,
`manifest-ios.webmanifest`, whose `href` the script swaps into the `<link rel="manifest">` on iOS (Android keeps the
full one: Chrome's install prompt needs `start_url`). The installed app may then start at the address with the code
and pair by itself. Keep it only if it works on the user's iPhone; else delete the second manifest and the fragment
step. Both files are static, so `manifest-src 'self'` is enough. If it is kept, the icon's address holds a dead code
for good, which is harmless, and the rule of step 3 (ignore the last code taken) keeps later starts quiet.

**To be tried on a real iPhone, because no documentation settles it:** whether the Home Screen app starts with the
fragment; that the copy works in the tap and the paste in the installed app; that the stored keys survive a restart
of the phone in the Home Screen app; that it starts offline; a Safari-tab pairing after eight days without a visit.
In Chromium the whole hand-over is tested with two browser contexts (separate storage) and `navigator.standalone`
set by an init script.

## Step 6. End to end, and pictures for the user

- **The page is served under its real origin.** The relay answers with `Access-Control-Allow-Origin` fixed to
  `https://manassiak.github.io`, so a page on localhost could read nothing, and the policy's `script-src` names the
  real folder. The tests fulfil `https://manassiak.github.io/time-tracker/app/…` from `phone/app/` with Playwright's
  `context.route` and route the relay's address to the local relay. There is no test switch in the served code.
  Until step 7 the route replaces `https://relay.invalid` by a stand-in (`https://relay.test`) in `config.js` and
  `index.html` as it serves them; from step 7 on it routes the real address and replaces nothing.
- `phone/tools/fakepc.mjs` plays the PC: it gzips and seals the plain fixtures under a key, byte for byte as they are
  (the hashes in `head` are over those bytes), PUTs them to the local relay with a `User-Agent`, and stores a pairing
  code for that key. The test opens the page with the code's link and checks the numbers on Today, History and Apps
  against `expected.json`.
- **A hostile feed.** `fakepc.mjs` can also send the same feed with `<img src=x onerror=…>`, `<meta
  http-equiv="refresh" …>` and `<form action=…>` as app, site, category, quest, badge and limit names (hashes worked
  out again). The names must show as text; the test fails if the page leaves its address, or if the document holds a
  form, a second `<meta http-equiv>` or an element with an `on…` attribute.
- The same run fails on any request that goes neither to the app's folder nor to the relay (the service worker's
  requests included), on any `OPTIONS` request, on any console error, and if the address still holds a fragment after
  pairing (the hand-over's own code in the pretended Safari tab excepted).
- Each pairing answer: a code used twice, a code never there, a second code while paired and the answer no.
- Offline: after one visit, with the network off, the app starts and shows its last numbers under "Offline".
- The service worker's update: the files served with `Cache-Control: max-age=600`, then changed together with the
  version; the new cache holds the new bytes.
- Screenshots of every screen and every state of step 3, 390 x 844 and 360 x 740, light and dark
  (`phone/tools/shots.mjs`, into `phone/test/out/`): show them to the user before calling a screen done (`CLAUDE.md`:
  mock-ups or real screenshots, not descriptions).

## Step 7. Going live

The order is fixed by PROTOCOL's Versions: **the relay, then the page, then the exe.** Each needs the user's yes.

1. **The relay.** The user chooses its name (final) and deploys it (step 1's README) and says its address. It goes
   into `config.js` and into the policy in `index.html`, the end-to-end test drops its stand-in, and the PC side gets
   it as `PhoneLink.Relay` (PLAN-DESKTOP step 4).
2. **The app moves into the site**, in one commit:
   - `git mv phone/app site/app`, and the paths in `phone/test/`, `phone/tools/` and `package.json` follow. The
     relay, the tests, the fixtures and the tools stay in `phone/`.
   - `TestDocs` (`source/tests/TestsGame.cs`, the block under the comment "the web page: every file it names is
     there, …"). Its second loop walks every file under `site\`; each one that `site\index.html` and `site\style.css`
     do not name goes into `unused`, and the check "site: no file the page doesn't use" fails. Add
     `&& !name.StartsWith("app/", StringComparison.Ordinal)` to that loop's condition (`name` is written with forward
     slashes there); change nothing else. The Node tests check that folder instead (step 5). Then run the core tests:
     `.\test.bat` on the PC, or the Mono lines of "Where it can be built".
   - `CLAUDE.md`, the web-page bullet under "Git, GitHub, releases". Two of its sentences stop being true and get
     their exception: "nothing loaded from elsewhere but the version number (GitHub's API)" holds for the landing
     page, while `site\app\` is the phone view and also talks to the relay; "show the **published** release … Keep
     its claims true to that one" holds for the landing page, while `site\app\` goes online ahead of the exe that
     feeds it and must go on reading every `v` a published exe writes (PROTOCOL, Versions). Add the rule that the
     user accepted: nothing else that runs script is published under `manassiak.github.io`.
   - The `release` skill, step 8: a note at its `git subtree push` that the same push publishes `site\app\`, and that
     its "the page … describe the published one" has that one exception.
3. **The page goes public**: commit, push `main`, then `git subtree push --prefix site origin gh-pages`. This is a PC
   session's or the user's step, never a cloud session's, and it is public the moment it lands. Open
   `https://manassiak.github.io/time-tracker/app/` on a phone: sample data works, it installs, it works offline. The
   page is not linked from anywhere yet and asks search engines to stay away.
4. **The exe.** When the PC side is built (PLAN-DESKTOP steps 4 and 6), both halves meet on real data. **Pairing the
   real data folder is the user's own action in their own copy, never a session's** (`CLAUDE.md`: never touch real
   data): the user pairs, and compares every number on Today with the PC's window. Sessions test with `--data`
   copies, the fake relay and `fakepc.mjs`.
5. Only when the exe with the feature is published (PLAN-DESKTOP step 9): the link and the sentences on
   `site/index.html` and `README.md`.

## Not in v1 (the feed has room for each)

- **Pictures.** App icons (the PC's icon cache as one more blob), website icons, and art for the other badge families
  (static files in `badges/`, exported by a tool, without the families the public page doesn't carry). Until then:
  the letter in a circle, as the PC draws an app without an icon.
- "This year" as a period, and bars by month: the PC has neither rule.
- Focus sessions. The day's timeline, projects, documents. More than one PC on one phone. The relay's address in the
  link (`&r=`), for someone who runs their own.
- Notifications. A push needs a server that knows when something happened: the relay would have to learn more than
  it should. Decided against for now.

## Ask the user, don't guess

- iPhone or Android (or both)? It decides how much of step 5 matters first.
- The Cloudflare account, the relay's public name (final once an exe carries it) and the deploy: theirs to do, once.
- **Nothing else that runs script is published under `manassiak.github.io`**, now or later: every page there shares
  the app's storage. If they would rather not promise that, the app needs a host of its own before step 7, and that
  is a change to PROTOCOL first (the link, the relay's allowed origin, the policy).
- Merging: the plan into `main`, `claude/**` in the workflow's triggers, each cloud branch.
- The move to `site/app/`, each push to `gh-pages`, and the moment the page is linked from the public site.

## By hand, on a real phone

Scanning the code from the PC's screen; scanning the same code a second time (it says the code was used); adding to
the Home Screen and opening it from there (both systems); on an iPhone the whole hand-over, with the trick and with
the paste; the pair that survives a restart of the phone; a Safari-tab pairing after eight days unused; airplane
mode; the relay switched off for a minute (`OFF`), which must read "Can't reach the relay"; the PC asleep overnight
and the stale line in the morning; dark and light following the system; the phone's largest text size.
