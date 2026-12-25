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
(PROTOCOL section 1) and stays there as keys that cannot be exported again and cannot seal; the phone never writes to
the feed (the one thing it ever stores on the relay is a pairing code of its own, on an iPhone: step 5); "today" is
whatever the PC says it is. Where this plan and PROTOCOL differ, PROTOCOL holds: change it first.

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
- The fixtures (`phone/fixtures/`) are written by the PC side's tool (PLAN-DESKTOP step 2, which the first cloud
  session does after its steps 0, 1 and 5). Until they are there, this half works on blobs written by hand (step 2).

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
    index.html  app.css  early.js  app.js  config.js  files.js  crypto.js  feed.js  model.js  views.js  screens.js  sw.js
    manifest.webmanifest  manifest-ios.webmanifest   (the second only while step 5's trick is tried or kept)
    fonts/                GoogleSansFlex-Regular.woff2, GoogleSansFlex-Medium.woff2, OFL.txt: copies of site/fonts/
    badges/               the badge pictures the page has: copies of site/img/badges/*.svg
    icons/                192, 512, maskable 512, apple-touch-icon
    demo/                 a sample feed as plain JSON
  relay/                  worker.js  schema.sql  wrangler.jsonc  README.md (how to deploy it)
  test/                   *.test.mjs for  node --test ;  e2e/*.test.mjs are the browser tests
  fixtures/               written by the PC side's tools\phone.cs (PLAN-DESKTOP step 2), as plain JSON: the shared truth
  tools/                  icons.html, icons.mjs, version.mjs, fakepc.mjs, shots.mjs, trial.mjs
```

- **The app folder is self-contained.** It has its own copies of the two fonts and of the badge pictures, so it loads
  nothing from outside itself, and the move in step 7 is one `git mv`.
- `phone/fixtures/` holds the plain JSON of every blob, `expected.json` (the PC's own answers for that data) and three
  QR fixtures. Their app ids are made with the token of `reference/vectors.json`, and the tests seal them under its
  key. **No sealed blob is committed**: gzip's bytes differ between Mono, .NET Framework and a browser.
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
CREATE TABLE IF NOT EXISTS codes (      -- pairing codes; a used one keeps its row, body emptied, until the cron
  id TEXT PRIMARY KEY, body BLOB NOT NULL, made INTEGER NOT NULL, used INTEGER NOT NULL DEFAULT 0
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
- **An `Origin` header other than `https://manassiak.github.io` is `403`**, first of all, before anything is read,
  counted or stored (the PC and the tools send none; a browser sends it with every request the page makes). It stops
  other websites from making their visitors' browsers store codes. A program can forge the header, so the limits stay.
- `OFF` set to `1`: `503` with `Retry-After: 3600`, for everything else, `GET /v1/` too.
- Every answer, errors included, carries PROTOCOL's headers: `Access-Control-Allow-Origin: https://manassiak.github.io`
  (fixed, never taken from the request), `Access-Control-Expose-Headers: X-Hash, X-Stored, X-Now, Retry-After`,
  `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, and `Content-Type: application/octet-stream`, except
  the two JSON bodies, `{"ok":true}` and `{"every":300}`, which are `application/json`. Never HTML.
  Errors have an empty body. `OPTIONS` is answered for completeness (`204`, `Access-Control-Allow-Methods: GET, POST`);
  the page never causes one.
- Only the paths of PROTOCOL's table exist. An id that is not 32 lower-case hex digits or a name that does not match
  `^(head|names|i-[0-9a-f]|m-\d{4}-\d{2})$` is `400`; any other path or method is `404`. No path lists anything.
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
   - a tombstone, and the same token: the feed comes back; the answer will be `201`. It is not counted as a new feed,
     and neither `OPEN`, the 500 places nor the day's new-feed counters stop it (it had its place); only past 400 MB
     held is it `403`;
   - none: a new feed. `OPEN` set to `0`, 500 live feeds, or 400 MB held: `403`. Five new feeds today from this
     address, or 200 today in all: `429`. Else it is created; the answer will be `201`.
4. Counted from here on, so only after the token matched: 400 writes today to this feed, or 30,000 today in all: `429`.
5. A new name when the feed has 200 blobs, or a body that takes the feed over 3 MB: `413`.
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
and never refused for a limit: switching off must work on a busy day. **A tombstone is never deleted**: while it
stands, nobody who still holds the old K can put a feed of their own under that id.

**`GET /v1/f/{id}/{name}`**: no such feed `404`; a tombstone `410`; no such blob `404`. With `?if=` equal to the
stored hash: `204` with `X-Stored` and `X-Now`, **without reading the body's column**. Else `200` with the envelope,
`X-Hash`, `X-Stored` and `X-Now`. D1 hands a BLOB back as a plain Array of numbers (so it did in wrangler 4.177's
local D1): bind the body as a `Uint8Array`, and answer with `new Uint8Array(row.body)`, which is right for an Array
and for a buffer alike. That conversion is why a blob is at most 64 KB: the free plan gives a request 10 ms of CPU.

**`POST /v1/p/{id}`**: a body over 1 KB is `413`, one that is no envelope `400`; 30 codes today from this address or
3,000 today in all: `429`; a row with that id that was used, or has not run out: `409` (so a used code cannot be put
back); else stored: `201` (over an unused row that ran out: `INSERT … ON CONFLICT(id) DO UPDATE … WHERE used = 0 AND
made <= ?`, and `meta.changes` says whether it went in).
**`POST /v1/p/{id}/take`**, no token (the phone takes, and the PC takes its own code to withdraw it): a row marked
used is `410`; an unused one under 10 minutes old is handed out **once**: `200`; anything else (never there, run out,
cleaned up) is `404`. Handing out is one batch: read the body, then `UPDATE codes SET body = x'', used = 1 WHERE id =
? AND used = 0 AND made > ?`, and the body is sent only when that update changed one row, so two takes cannot both
get it (an `UPDATE … RETURNING` would return the emptied body). The row stays, body emptied, until the cron.

**`GET /v1/`**: `{"ok":true}` as `application/json`, without touching the database.

**An address** is `CF-Connecting-IP`: an IPv4 address whole, an IPv6 one cut to its first 64 bits, and one fixed
word when the header is missing, as in a local run (a pure function exported from `worker.js`, tested directly). It
is counted as the first 16 hex digits of `SHA-256(the day's salt + address)`; the salt is 16 random bytes in that
day's `salt` row (`INSERT OR IGNORE`, then read). **This is scrambling, not secrecy**: the salt lies beside it, so
whoever runs the relay could undo it for that day. Say so wherever the relay is described, as PROTOCOL does.

**The cron** (once a day; "now" is `controller.scheduledTime`): codes older than 10 minutes are deleted, used or not;
`counts` rows of earlier days are deleted, and with them the salt and the scrambled addresses; live feeds whose
`written` is older than 90 days lose their blobs and become tombstones. Tombstones stay for good. Cloudflare keeps
deleted rows restorable for some days (7 on the free plan when this was written) *(check on the day)*.

**Limits and switches.** All limits are one block of constants at the top with PROTOCOL's values (KB and MB are
1,024s), each overridable by a variable of the same name in `env`, so that the tests can lower them (a variable
arrives as text: turn it into a number):

```js
const LIMITS = { BLOB: 65536, FEED_BLOBS: 200, FEED_BYTES: 3145728, FEED_WRITES: 400, WRITES: 30000,
                 NEW_PER_ADDRESS: 20, NEW: 200, LIVE_FEEDS: 500, HELD_BYTES: 419430400,
                 CODES_PER_ADDRESS: 30, CODES: 3000, CODE_BYTES: 1024, CODE_SECONDS: 600,
                 FEED_DAYS: 90, EVERY: 300 };
```

`wrangler.jsonc` holds: `name` (chosen with the user, final: below), `main` `worker.js`, a `compatibility_date`, the
D1 binding `DB`, the cron (`"triggers": { "crons": ["17 3 * * *"] }`), `"observability": { "enabled": false }` and
`"keep_vars": true`. **It does not list `OPEN` or `OFF`.** The two switches for a bad day are variables set in the
dashboard: a missing `OPEN` means open, `0` closes it to new feeds; a missing `OFF` means on, `1` answers everything
with `503`. `keep_vars` is what stops the next deploy from wiping them. `NOW` is for tests and is never set on the live
relay; a limit is overridden there only by whoever runs it, on a bad day (the last bullet but one below).

**The free plan, truthfully.** As Cloudflare's documentation said in December 2026 (check again when deploying; links in
`README.md`): 100,000 Worker requests a day for the whole account, 10 ms of CPU a request; D1 5 million rows read and
100,000 rows written a day, 500 MB a database, and since September 2026 queries fail once a daily limit is hit.
- **Requests.** Every request counts, also a `404` and `GET /v1/`. Anyone can use up the day's 100,000, on purpose or
  by putting the address on a busy page. From then until midnight UTC Cloudflare answers by itself, every PC shows
  "problem" and every phone its last numbers. The Worker cannot defend its own quota: being called is what is counted.
  The cure is the operator's: a custom domain with a rate-limit rule in front of the Worker, or the paid plan.
- **Rows written.** One PUT writes three rows (the blob, the feed's row, the day's counter), so the 30,000 writes a day
  that the relay allows are 90,000 of the 100,000. In normal use a PC makes about 130 PUTs a day (the heartbeat rule
  of PROTOCOL section 5), so the free plan carries roughly 200 PCs. The last 10,000 rows are for pairing codes (five
  rows each: three to store, one to take, one when the cron deletes it), new feeds' counters, and deletions (every
  stored blob costs one more row when it goes). With every cap reached on one day the sum can pass 100,000; the
  database then refuses, and the relay answers `503` until midnight UTC.
- **The relay's own caps can be used up from one home internet line**, which has many addresses (an address here is
  an IPv6 /64, and a line usually has 256 of them): the day's 3,000 codes, the day's 200 new feeds, in a few days
  the 500 places, and with enough squatted feeds the day's 30,000 writes. Then nobody can pair, or no new PC can
  start, until the next UTC day or until whoever runs the relay acts: raise a number through a variable in the
  dashboard, set `OPEN` to `0` and delete the feeds made in the burst (by `made`), or put a rate-limit rule in front.
  Whoever runs it cannot tell such feeds from real ones except by when they were made and how little they hold. PCs
  that are already paired keep their numbers on the phone and catch up afterwards.
- **The caps bound storage and normal growth, not availability.** Don't write anywhere that they keep the relay safe.

**Tests** (`phone/test/relay.test.mjs`). The handlers are called in Node, each call with its own clock:
`worker.fetch(request, env)` and `worker.scheduled({ scheduledTime }, env)`, where `env` is the local `DB` from
wrangler's `getPlatformProxy({ configPath, persist })` (a real local D1, ready in half a second, no login, no
network) plus the test's own `NOW`, limits and switches, and the request carries its own `CF-Connecting-IP`. Set
`WRANGLER_SEND_METRICS=false`. They check:
- every row of PROTOCOL's request table and every row of its error table, with the headers on each kind of answer
  (`application/json` on the two JSON bodies, `application/octet-stream` on the rest);
- a request with another `Origin` (a website's, `null`) is `403` on every path and method and changes no row and no
  counter; the same request with the page's `Origin`, or with none, goes through;
- the same bytes come back; a blob of exactly the limit goes in and comes out the same, one byte more is `413`;
- `?if=`; a second token is `401` and is not counted; `201` then `200`; two first PUTs at once, one wins;
- delete the feed: GET is `410`, a PUT with another token `401`, a PUT with the same token `201` and the old blobs
  are gone; the same after 90 days; a tombstone is still there, and still `401` for another token, after ten years
  of crons; with 500 live feeds a new feed is `403` while a tombstone comes back, and past 400 MB neither does;
- codes: `201`, `409` for an id that is there; taken once (`200`), a second take `410`, and a POST of the same
  envelope to the taken id `409` (it cannot be put back); two takes at once, one gets it; a code never there `404`;
  run out after 10 minutes `404`, and its id can be stored again; the used row is gone after the cron and the take
  is then `404`; too big;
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
- What to do when the relay's own caps were used up (the last bullet but one of "The free plan, truthfully"), with
  the SQL for the dashboard's D1 console: the live feeds by `made`, newest first, with `written`, `blobs` and `bytes`
  (`SELECT id, made, written, blobs, bytes FROM feeds WHERE dead = 0 ORDER BY made DESC LIMIT 200`), and the two
  statements that delete the feeds made in a burst (their blobs, then their rows).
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
- `derive(root, canSeal)` imports the two keys as **non-extractable** `CryptoKey`s and returns them with the id.
  **K's keys can only open** (`['decrypt']`, `['verify']`): `canSeal` is true for one root only, a pairing code the
  phone made itself (step 5's P2), so no script on the host can make a valid blob of the feed with what the phone
  stores. Leave the `forCheck` parameter out of the served file: the tests prove the keys by what they open, seal
  and refuse to seal. The `app` key is not derived at all: it comes from the PC's write token, which no phone has.
- `open` checks the tag before anything is decrypted and refuses a wrong length or magic.
- `gunzip` is a reader loop that **stops at 4 MB** (`MAX_PLAIN`) and gives `null`. Never unpack with
  `new Response(…).arrayBuffer()`: that has no limit.
- `seal` and `gzip` are there for one thing: the pairing code an iPhone makes for its Home Screen app (step 5).
  `seal` is handed its IV: 16 fresh bytes from `crypto.getRandomValues`.

**`feed.js`** does what PROTOCOL section 6 says, and nothing else:
- **`pair(code)`**: 22 base64url characters or it is not a code. `derive(P)`, `POST /v1/p/{id}/take`, `open` with the
  name `pair`, `gunzip`, read `{"v":1,"k":…}`, `derive(K)` (keys that only open), store. A pairing replaces the keys,
  the copies and the highest `at` of an earlier one. The two refusals read as PROTOCOL section 6 has them, word for
  word. `404`: "This code has run out. On the PC, choose Show code for a new one." `410`: "This code was already
  used. If that wasn't a phone of yours, choose Disconnect phones… on the PC, then Show code." (A new code alone
  would hand the same key to both.) A blob that P does not open reads as the `404`.
- **Storage** (IndexedDB): the feed's id, the two keys as `CryptoKey` objects, the highest `at` seen, when it was
  paired; and every blob **as it came, still sealed**, with its `X-Hash`, `X-Stored`, `X-Now`, the phone's own time of
  the fetch and the hash of its JSON. A blob is opened into memory when a view needs it. **Raw K is not kept**: the
  one exception is a Safari tab on an iPhone or iPad, for the hand-over of step 5, and it ends by itself: the page
  deletes raw K ten minutes after the last "Copy code" and at the latest 24 hours after pairing, checked at every
  start and every refresh. A hand-over after that needs the PC's code again. Ask `navigator.storage.persist()` and
  never assume the answer.
- **Why sealed, non-extractable and unable to seal**: browser storage belongs to the host, not the folder. Every page
  published under `manassiak.github.io` shares this IndexedDB, and the app's policy does not apply to those pages. A
  script that gets in there can use the keys to read while it runs, but cannot carry them away or forge a blob (raw K
  in a Safari tab, while it lasts, is the one thing it could carry away). Today one other page is on that host: this
  repository's own `site/` (the landing page, with `page.js`), which is therefore part of what the phone trusts and
  gets a policy of its own at go-live (step 7). The rule that goes with it is the user's to accept (below, "Ask the
  user").
- **`refresh()`**: `GET …/head?if=<the X-Hash of its copy>`. `204`: only the age changes. `200`: open, check `v`,
  **refuse a `head` whose `at` is lower than the highest seen** (below), keep. Fetched when the page opens, comes
  back to the front, is pulled down or refreshed by its button, and every 60 s while visible.
- **Never backwards**, as PROTOCOL section 6 words it. A refused `head` is not kept: the numbers on screen stay, under
  "The PC's clock went back · as of <the newest seen>". The way out, for a PC whose clock really was ahead and was
  put right, needs no button: the phone remembers when the first refused `head` of a row came (its own clock) and the
  `X-Hash` of the last one; when a refused `head` arrives that differs from the last and the first is an hour old or
  more, it is accepted and its `at` becomes the highest. One old `head` handed out again and again never differs, so a
  replay opens nothing. An accepted `head` ends the row. There is no "Accept" button anywhere.
- **`names()`, `month("2026-11")`**: fetched when the hash in `head` differs from the copy's. After opening, the hash
  of the JSON must be the one in `head`. If not: fetch `head` once more; if it still does not match, the blob is
  **never shown and never kept**: the previous copy stays, with its age, or the view says "This month hasn't arrived
  yet" and tries again at the next `head`. A listed month that answers `404` is treated the same. A month that
  `head.months` does not list has no data.
- **Age**: `X-Now - X-Stored` of `head` plus the phone's own time since the fetch (never negative). A `head` cannot be
  passed off as newer than it is: when the phone's clock minus `head.at` is between 10 minutes and 36 hours and
  larger than that age, it is the age shown. When `head.at` is more than 36 hours behind the phone's own clock, the
  date is shown too, whatever the headers say.
- **Answers**: `404` on `head`: before any copy, waiting for the PC's first one; with a copy, the copy stays with its
  age. `410`: "This PC no longer shares with this phone." **It is not final**: the phone keeps its keys and its last
  numbers with their age under that sentence and offers "Paste a code". From then on it asks for `head` only when it
  is opened or refreshed, not every 60 s; a later `200` ends the state (a PC back from a long break brings its feed
  back by itself). A code taken in this state replaces the old keys and copies without asking. Only "Unpair this
  phone…" forgets. A fetch that is rejected reads "Offline" when `navigator.onLine` is false and "Can't reach the
  relay" when it is true (Cloudflare's own error pages carry no CORS headers, so they arrive as a rejected fetch).
  Every other status counts as "Can't reach the relay".
- **Requests** are plain `fetch(url)` and `fetch(url, { method: 'POST', body: bytes })`: no `headers`, the body a
  `Uint8Array` (a `Blob` with a type would add a content type), so the browser never sends a preflight. The page
  itself never adds a `User-Agent`; the browser's own is enough.
- K and codes never go into a log, an error text or an address (the one address a code is ever in is the `#p=` it
  arrives with).

**`model.js`**: pure functions from blobs to what the screens show. The rules are the PC's: port them, don't invent.
Every total over more than one row is the sum of the rows, rounded once at the end. The time is the PC's: "now" is
`head.at + head.off`, "today" is `head.today`; the phone's clock is used for the age of `head` (the two rules
above) and for nothing else. **Equal totals**: wherever a list is "biggest first", two equal entries go by name,
ordinal, and "the first of the biggest" hour or day is the earliest. That tie rule is the phone's own: the PC's order
is not defined there, and the made-up history of the fixtures has no equal totals.

| What | The PC's rule (file) |
|---|---|
| durations | `Fmt.Dur`, `Fmt.DurShort`, `Fmt.HourLabel` (`Model.cs`). Seconds rounded to whole, half away from zero; under 60 "45s"; then minutes cut, not rounded. `Dur`: "12m", "3h 05m", "2,031h 05m". `DurShort` drops zero minutes and does not pad: "20m", "1h", "1h 5m". `HourLabel`: "12 AM", "9 AM", "12 PM", "3 PM" |
| clock times and dates | **The phone's own fixed form**, because the feed carries no language (the PC writes `h:mm tt` and its dates in Windows' language: `Tracker.PausedText`, `Fmt.ShortDay`): `h:mm AM/PM`, the hour not padded, seconds cut; "20 Dec", "5 Jan 2025" in another year than today's, "Wednesday, 23 December" above a day. Always in the PC's time: `at + off`, `until + off`; `fl` counts from the calendar midnight of `d` and can pass 86400 |
| a row's category | its rule category, else its app's from `names` (`Service.RowCategory`, `Service.cs`). An app id that `names` does not have yet shows as "Unknown app" under Other |
| category colours | PROTOCOL, `names`. They go by the order of `names.cats`, which is the PC's own (`Service.AllCategories()`): never sort it. The two custom colours are cyan `#78d9ec` dark, `#12b5cb` light, and purple `#c58af9` dark, `#9334e6` light (`Theme.cs`) |
| hour order | from `dayStart`: `(hour - dayStart + 24) % 24` (`Service.GetSummary`) |
| a period | today, 7 days, 30 days, all time (`CorePeriod.cs`): n days end today and start n - 1 days before; all time starts at `first`. The days counted run from the later of the start and `first` to today, at least 1; the daily average is the total over those days (`Service.GetSummary`: `Days`, `DailyAvg`) |
| bars | `Summary.Kind` (`Service.GetSummary`, `Service.cs`): one day gives 24 hours in hour order; up to 92 days one bar a day, empty days too; longer, one bar a week from Monday (`MondayOf`), beginning with the week that holds the start. A bar's key in `expected.json` is `Bucket.Key`: the clock hour as text, the day, or the week's Monday |
| against before | `Service.GetComparison`, `UpTo`, `Recorded` (`Service.cs`): the same number of days just before. When the period ends today, the earlier period's last day is cut at the same time of day, and the hour the cut falls in counts in part. Nothing for all time, and nothing when recording began later than the earlier period's first day by more than a fifth of its days. The label: "vs yesterday at this time", "vs the day before" (a past day), "vs the 7 days before", "vs the 30 days before" |
| the chip's sentence and tone | `MainForm.ChipFor` (`MainFormRender.cs`; PLAN-DESKTOP step 2 moves it into a core file, unchanged). None when both sides are under 60 s. Under 60 s apart: "About the same as yesterday at this time". Else "▲ 1h 05m more than …" or "▼ 42m less than …", the label without its "vs ". Tone: the sum over categories of `Categories.Tone` (`Model.cs`: Work +1, Social and Entertainment -1, the rest 0) times (now minus before), categories that only the earlier period has included; neutral while that is under 5 minutes either way, else its sign |
| the split bar | `MainForm.RenderHero` (`MainFormRender.cs`): one part per category with 1 s or more, biggest first. Its legend is "Work 2h 21m" for every part in that order (`HeroPanel` in `Hero.cs` draws as many as fit on its one line; the phone wraps) |
| the tiles | `MainForm.RenderHero`. A day: "Busiest hour" as "2 PM · 48m" (the first of the biggest; none on an empty day); "Most used", the top app's name cut at 24 (`Fmt.Clip`), "—" without one; "First – last" only with `fl`; the fourth is "PC on" with `Fmt.Dur(on)` from 60 s, else "Apps" with the number of apps that day. A period: "Daily average", "Busiest day" or "Busiest week", "Most used", "Apps". PLAN-DESKTOP step 2 moves both into core (`DayTiles`, `PeriodTiles`), and `expected.json` has the tiles of every day and period it holds |
| top apps today | `GlanceForm.Fill` (`Glance.cs`; core after PLAN-DESKTOP step 2): the day's apps biggest first, without ignored apps and those under 30 s; the first five (`GlanceForm.TopApps`); then "+1 more app" or "+n more apps". A row's bar is its share of the day's total, in its app's category colour |
| the app list | `MainForm.RenderList` (`MainFormRender.cs`) and `AppList.Text0` to `Text3` (`AppList.cs`): the name, with "(not tracked)" for flag 1; `Fmt.Dur`; the share of the period's total as a whole per cent, **half to even** as C#'s `Math.Round` does it (12.5 is 12, where JavaScript's `Math.round` gives 13; core `ShareText` after PLAN-DESKTOP step 2, and the fixtures hold one app at exactly 12.5 %); the change: no column without a comparison (all time, or too little before), empty for a new app (under 1 s before and 60 s or more now), "–" under 60 s apart, else "▲ 40m" or "▼ 25m". Its colour is the sign of the change times the category's tone |
| websites | `Service.GetSites` (`Details`, `CoreFeatures.cs`): the `s` rows summed over browsers by name, case ignored, the first spelling kept, biggest first. Name and time only |
| games | `Service.GetGameTimes` (`CoreFeatures.cs`): every row whose category (its rule category, else its app's) is exactly `Games` and whose app is not a launcher (flag 2), added up per app, biggest first. Decided per row, not per app |
| the state line | `GlanceForm.Fill` (`Glance.cs`; core after PLAN-DESKTOP step 2) and `Tracker.PausedText` (`Tracker.cs`). `active`: "Tracking · " and the app's name through `Fmt.Clip(28)` (27 characters and "…"). `idle`: "Paused · you're away". `paused`: "Paused" when `until` is 0; "Paused until 3:40 PM" when it ends on the PC's calendar date of now; "Paused until tomorrow, 4:00 AM" on the next date; later "Paused until Thu 4:00 AM". `ignored`: "Not tracking · ignored app". `none`: "Waiting for a window". A focus session replaces this line on the PC and is not in the feed in v1 |
| a limit | `LimitsDialog.Reload` (`DialogsRecords.cs`; core `LimitText` after PLAN-DESKTOP step 2, and each limit's `text` in `expected.json`): "1h 40m of 2h 00m", and " · reached" when `over` |
| the streak line | `GlancePanel.PaintGame` (`Glance.cs`): "No streak yet" when `streak` is 0 and `todayCounts` is false, else "57-day streak" |
| level and XP | The bar and the ring are `GameState.LevelFraction` (`CoreGame.cs`): `(xp - levelStart) / (nextLevel - levelStart)`, kept between 0 and 1, and 0 when `nextLevel` is not above `levelStart`. The line is the mock-up's, "12,340 of 13,000 XP · 660 to go" (`xp`, `nextLevel`, and `nextLevel - xp`, never under 0: `GameState.XpToNext`), with "+180 XP today" under it; whole numbers with a comma between thousands, as `Game.Num` writes them. "57 days", "1 day" (`GamePaint.Days`, `GameUi.cs`) |
| the quests' countdown | `GamePaint.QuestsLeft` (`GameUi.cs`): nothing when `left` is under 0; else "New quests in " and `Fmt.DurShort` of the seconds left rounded up to the whole minute, at least one minute. The seconds left are `game.left` minus the time since: the relay's `X-Now - X-Stored` plus the phone's own time since the fetch, not the larger age of step 2's second rule |
| hours tracked | `Game.Span` (`CoreGame.cs`): from 10 hours on, whole hours cut, "2,031h"; under that, "4h" when less than a minute lies over the whole hour; else `Fmt.Dur` |

**Tests** (`node --test`):
- the vectors, against `phone/app/crypto.js`: everything `node reference/envelope.mjs` checks, the pairing code and the
  4 MB limit included, and that K's keys open but refuse to seal (`derive(K)` then `seal` rejects) while a made
  code's keys do both. The app ids of the vectors are the PC's affair (they need W): the phone has no code for them;
- every fixture sealed by `fakepc.mjs` opens and equals its plain JSON, and its hash is the one `head` names;
- **every number and string in `fixtures/expected.json` (the PC's own answers) comes out of `model.js` the same.** A
  row of the table that `expected.json` does not cover gets a test from the cases written in the row, and a line in
  the session's report, so that the PC side can add it;
- a `v` from the future, a wrong tag, a listed month that is missing and a hash mismatch that stays each do what
  PROTOCOL section 6 says, against a fake `fetch` and a clock the test sets;
- never backwards: a `head` older than one seen is refused and the line reads "The PC's clock went back · as of …";
  the PC's clock set back for good: differing refused `head`s for 59 minutes stay refused, the next one after the
  hour is accepted and later ones are fresh; one old `head` replayed for a day (the same bytes, a fresh `X-Stored`)
  is never accepted; pairing again resets the mark;
- the age: a `head` whose `at` is three hours behind the phone's clock, served with `X-Stored` two minutes behind
  `X-Now`, reads three hours old, not two minutes; five minutes behind, or two days, the first rule does not apply;
- `410`: the keys and the copies stay, nothing is fetched on the 60 s timer, an open or a refresh asks once, and a
  `410` followed by a `200` ends the state; a code taken in that state replaces keys, copies and the highest `at`;
- pairing: a take answered `404` and one answered `410` give PROTOCOL's two sentences;
- the three QR fixtures decode with an independent decoder from `devDependencies` (`jsqr`, for example): `qr-link.txt`
  (37 lines of `#` and `.`) to `pair.link` of `reference/vectors.json`, `qr-v1.txt` and `qr-v10.txt` to the two
  strings PLAN-DESKTOP step 5 names. The decoder wants pixels: draw each module a few pixels wide with four modules
  of white around.

Tests that need a fixture file skip while it is absent and say so; step 6 is not done while one skips. Until the PC
side's tool exists, write a `head`, a `names` and a month by hand from PROTOCOL's examples into `phone/test/hand/`
(make `names` cover every app id the other two use) and delete them when the real fixtures arrive. The examples
cannot be copied as they stand: put the `game` example in place of `head`'s stub; in `names` give `7350a6fb783e` the
category Games (the limit's `used` of 2880 is its row) and `2eb773aae7c9` Browsing; write an `m-2026-12` of your own;
and work out `head.names` and both month hashes with `hashOf` over the bytes you wrote. The hashes printed in
PROTOCOL's `head` are placeholders, except `d7096924`, which is the month example's as it stands in
`reference/vectors.json` (`open.json`).

## Step 3. The shell, pairing and Today

**`index.html`**: one page, `<script type="module">`, `referrer` `no-referrer`, `robots` `noindex`, and the policy in a
`<meta http-equiv="Content-Security-Policy">`:

```
default-src 'none'; script-src https://manassiak.github.io/time-tracker/app/; style-src 'self'; img-src 'self';
font-src 'self'; manifest-src 'self'; connect-src 'self' <the relay's origin>; base-uri 'none'; form-action 'none';
require-trusted-types-for 'script'; trusted-types worker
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
  `document.write`, `eval` and `new Function`. From step 7 on it reads `site/page.js` as well.

**Pairing.** At start, a fragment `#p=` with 22 base64url characters is a code; anything else is not. Take the code,
remove the fragment with `history.replaceState` (cosmetic: the browser's history keeps the address it opened, which is
why the code works only once), then `pair(code)` and fetch `head`. "Paste a code instead" does the same from a text
field that takes the link or the 22 characters. A code while already paired asks first and takes it only after a yes,
so a no leaves the code unused (the one exception is the `410` state below, where there is nothing left to lose).
The page remembers the id of the last code it met at a start, taken or refused, and of the last it made itself, and
ignores a later start with either. A start code that is refused is reported once.

**First start** (no key): the pair screen of the mock-up. Its steps: "On your PC, open Time Tracker and choose
**Tools > Phone**." "Choose **Set up**, then **Show code**." "Point this phone's camera at the code and open the
link." Under them "Paste a code instead" and "Look around with sample data", which runs the same code on `demo/`'s
plain blobs under a "Sample data" banner. `demo/` is a copy of the plain fixtures once they exist (a test keeps the
two equal). **Sample data has no age**: the top line reads the state and "Sample data", and the stale, age and
36-hour rules are off.

**The top line is always there**: the state and the age, from PROTOCOL section 6. Numbers that are old stay on screen
with their age; never a blank page.

| When | It reads |
|---|---|
| a fresh `head` | "Tracking · Code · updated 2 min ago" ("updated just now" under a minute). The minutes are the age of step 2: the relay's, or the phone's clock minus `at` when that is larger and between 10 minutes and 36 hours |
| no new `head` for 15 minutes while `state` is `active`, 45 in any other state | "No update since 2:05 PM" |
| `at` more than 36 hours behind the phone's clock | the date as well: "as of 20 Dec, 4:05 PM", "No update since 20 Dec, 2:05 PM" |
| a fetch failed, the phone is offline | "Offline · as of 4:05 PM" |
| a fetch failed, the phone is online | "Can't reach the relay · as of 4:05 PM" |
| a `head` was refused for a lower `at` | "The PC's clock went back · as of 4:05 PM" (the newest seen; with the date after 36 hours) |
| `410` | "This PC no longer shares with this phone." and under it the last numbers' "as of 4:05 PM" |
| sample data | the state and "Sample data" |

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
- the code ran out (`404`), and the code was already used (`410`, with its "Disconnect phones…" sentence);
- waiting for the first copy (`404` on `head`);
- "This PC no longer shares with this phone." (`410` on `head`): the last numbers stay with their age, and under the
  sentence the page says that the PC has to show a new code and offers "Paste a code" (in an iPhone's Home Screen
  app "Paste", as in step 5: the camera opens a new code in Safari, never in the installed app). A code taken there
  replaces the old keys and cache without asking;
- "The PC's clock went back · as of …" (a refused `head`): the numbers stay, and there is nothing to tap;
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
  "Turn off…" to stop sharing). In an iPhone's or iPad's Home Screen app it also says: "Safari may still hold this
  pairing. Open the page in Safari and choose Forget the key here." (the app cannot reach Safari's storage).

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
    step; `node tools/version.mjs` writes it). The worker checks it too before it keeps the files: some may still be
    the old ones on their way. The same test checks that every file of the folder except `sw.js` and `fonts/OFL.txt` is in the list
    and every name in the list exists, and that every `src=`, `href=` and `url(` in `index.html` and `app.css`
    exists.
- Android: the installed app shares its storage with the browser that installed it. Offer "Install" on
  `beforeinstallprompt`.
- Camera scanning inside the app is not in v1 (iOS has no `BarcodeDetector`; it would need a decoder library).

**iPhone and iPad.** What is sure:
- **A Home Screen app does not share storage with Safari** (WebKit bug 181849; cookies are copied at install on
  recent iOS, reported from iOS 17.2 and not found in Apple's own notes, and a key must never be in a cookie). So
  scanning the code pairs Safari, and the app added to the Home Screen starts unpaired.
- **In a Safari tab the pairing does not last**: WebKit deletes what a page's script stored after seven days of
  Safari use without a visit to it. Only the Home Screen app is exempt. So in Safari, adding to the Home Screen is the
  main action, and the page says that a pairing left in Safari can vanish after about a week and then needs the PC's
  code again.
- A Safari tab is where `navigator.standalone` exists and is `false`; the Home Screen app is where it is `true`.

**The sure way, always built.** Only a one-time code is ever on the clipboard or in an address, never K.
1. After pairing in a Safari tab the page keeps raw K (the one exception of step 2) and shows the hand-over: "Add to
   Home Screen" with its two steps (Share, then Add to Home Screen), a **"Copy code"** button, and the sentence that
   the code works once, for ten minutes. Raw K has its own end (step 2): ten minutes after the last "Copy code", at
   the latest 24 hours after pairing, whatever the user does or doesn't tap; the hand-over card then says that the
   PC has to show a new code.
2. "Copy code" makes a code of its own in the tap: a new P2 (16 bytes from `crypto.getRandomValues`), copied at once
   (`navigator.clipboard.writeText`, which needs the tap), then K sealed under `derive(P2, true)`, the only keys the
   page ever has that can seal, as PROTOCOL section 1
   says (`{"v":1,"k":…}`, gzip, the name `pair`) and `POST /v1/p/{id}`. If storing fails (a `409` too) the page says
   so: the copied code is then worth nothing, and the next tap makes a new one. So does a tap after ten minutes.
3. The Home Screen app, unpaired or in the `410` state of step 3, leads with **"Paste"**:
   `navigator.clipboard.readText()` on the tap, and a text field beside it for a paste by hand. Then `pair(code)` as
   everywhere. Pairing an iPhone again after "Disconnect phones…" goes the same way: scan in Safari, "Copy code",
   "Paste" in the installed app.
4. Back in Safari the page offers **"Forget the key here"** (the keys and the cache go: the Home Screen app is the one
   that lasts) and "Stay in Safari" (raw K goes, the pairing stays; a hand-over later needs the PC's code again).
   Either ends the exception at once; without a tap, the times of item 1 end it. After that no raw K is stored
   anywhere.

**The trick to try on a real iPhone**, which may spare the paste. In the same tap as "Copy code", put `#p=<P2>` back
into the address (`history.replaceState`), and give iOS a manifest without `start_url`: a second file,
`manifest-ios.webmanifest`, whose `href` the script swaps into the `<link rel="manifest">` on iOS (Android keeps the
full one: Chrome's install prompt needs `start_url`). The installed app may then start at the address with the code
and pair by itself. Keep it only if it works on a real iPhone; else delete the second manifest and the fragment
step. Both files are static, so `manifest-src 'self'` is enough. If it is kept, the icon's address holds a dead code
for good, which is harmless: the rule of step 3 (ignore the last code met at a start, taken or refused) keeps later
starts quiet also when the app never took that code itself, because the first start came after its ten minutes, the
POST had failed, or the user paired by "Paste".

**To be tried on a real iPhone, because no documentation settles it:** whether the Home Screen app starts with the
fragment; a first start after the code ran out (one refusal, then quiet); that the copy works in the tap and the
paste in the installed app; that the stored keys survive a restart of the phone in the Home Screen app; that it
starts offline; a Safari-tab pairing after eight days without a visit.

**None of this can be tried before step 7, item 3**: the page runs only at its real address (the policy's
`script-src` names that folder, the relay answers that origin alone, a service worker needs HTTPS), and nothing is
under `site/` before then. So build both ways and go live with the second manifest; the trial is step 7, item 4, and
the keep-or-delete decision falls there.

In Chromium the whole hand-over is tested with two browser contexts (separate storage) and `navigator.standalone`
set by an init script, the end of raw K included: with the page's clock moved (`page.clock`), raw K is gone eleven
minutes after "Copy code" and 24 hours after pairing while the pairing itself stays, and "Copy code" then asks for
the PC's code.

## Step 6. End to end, and pictures for the user

- **The page is served under its real origin.** The relay answers with `Access-Control-Allow-Origin` fixed to
  `https://manassiak.github.io`, so a page on localhost could read nothing, and the policy's `script-src` names the
  real folder. The tests fulfil `https://manassiak.github.io/time-tracker/app/…` from `phone/app/` with Playwright's
  `context.route` and route the relay's address to the local relay. There is no test switch in the served code.
  Until step 7 the route replaces `https://relay.invalid` by a stand-in (`https://relay.test`) in `config.js` and
  `index.html` as it serves them; from step 7 on it routes the real address and replaces nothing.
- **The browser's clock is the fixtures'.** The fixtures' `head.at` is fixed (23 December 2026, 16:05:11 on the PC),
  and the page compares `at` with the phone's clock. The tests and `shots.mjs` set the clock (`page.clock.install`)
  to the fixture's `at` plus two minutes before the page loads, so every run and every picture reads the same on any
  day; the stale, age and 36-hour states are made by moving that clock, and the refused `head` by a second `head`
  with a lower `at`.
- Under the page's policy Playwright's string forms that are evaluated inside the page (`waitForFunction('…')`)
  throw an EvalError: pass functions, or use locators, `page.evaluate` and `addInitScript`.
- `phone/tools/fakepc.mjs` plays the PC: it gzips and seals the plain fixtures under a key (the vectors' in the
  tests; its own `derive`, which may seal), byte for byte as they are (the hashes in `head` are over those bytes),
  PUTs them to the local relay with a `User-Agent`, and stores a pairing code for that key. The test opens the page
  with the code's link and checks the numbers on Today, History and Apps against `expected.json`.
- **A hostile feed.** `fakepc.mjs` can also send the same feed with `<img src=x onerror=…>`, `<meta
  http-equiv="refresh" …>` and `<form action=…>` as app, site, category, quest, badge and limit names (hashes worked
  out again). The names must show as text; the test fails if the page leaves its address, or if the document holds a
  form, a second `<meta http-equiv>` or an element with an `on…` attribute.
- The same run fails on any request that goes neither to the app's folder nor to the relay (the service worker's
  requests included), on any `OPTIONS` request, on any console error, and if the address still holds a fragment after
  pairing (the hand-over's own code in the pretended Safari tab excepted). One kind of console error is let through:
  Chromium's own "Failed to load resource" line for a relay answer the test asked for (`404`, `410`, `429`, `503`).
  The test names the status it expects and fails on any other.
- Each pairing answer: a code used twice (the second phone reads the `410` sentence), a code never there (`404`), a
  second code while paired and the answer no, a start with a code met before (nothing happens).
- `410` on `head` (the feed deleted with its token): the sentence, the last numbers, no request on the timer, and
  "Paste a code" with a new feed's code replaces everything; the same feed PUT again with its token brings the
  numbers back at the next refresh.
- Offline: after one visit the app starts and shows its last numbers under "Offline". `context.setOffline(true)`
  alone does not stop a route that fulfils (tried in Playwright 1.63.0: a POST to the routed relay still got its
  `201`). So for "Offline" the test sets the context offline (`navigator.onLine` is then false) **and** its relay
  route aborts every request (`route.abort('internetdisconnected')`); for "Can't reach the relay" the route aborts
  while the context stays online.
- The service worker's update: the files served with `Cache-Control: max-age=600`, then changed together with the
  version; the new cache holds the new bytes.
- Screenshots of every screen and every state of step 3, 390 x 844 and 360 x 740, light and dark
  (`phone/tools/shots.mjs`, into `phone/test/out/`): show them to the user before calling a screen done (`CLAUDE.md`:
  mock-ups or real screenshots, not descriptions).

## Step 7. Going live

**Prepared**: `GO-LIVE.md` has it as a list with the commands, item 2 is done (25 December 2026), `try-relay.ps1` the trial of
item 1 and `phone/tools/trial.mjs` that of item 4.

The order is fixed by PROTOCOL's Versions: **the relay, then the page, then the exe.** Each needs the user's yes.

1. **The relay.** The user chooses its name (final) and deploys it (step 1's README) and says its address.
   - **First the exe's own `User-Agent` is tried against it**, before the address goes into `config.js` or anywhere
     else: from a machine that is not a browser, `GET /v1/`, then a PUT, a GET and a DELETE of a throw-away feed, each
     with exactly `User-Agent: TimeTracker/<version>` (the string PLAN-DESKTOP step 4 sends). Every answer must carry
     the relay's `Access-Control-Allow-Origin`. An HTML `403` (Cloudflare's error 1010) means the agent is turned
     away: change the string on both sides, or put the relay on a custom domain, **before any exe carries the
     address**. A cloud session needs the relay's host allowed in its network settings for this.
   - Then it goes into `config.js` and into the policy in `index.html`, and the end-to-end test drops its stand-in.
   - **The exe gets it later**: as `PhoneLink.Relay` in PLAN-DESKTOP step 9, item 1, in one commit with that plan's
     step 7 texts and the update tool's host (the field itself is made in its step 4 and stays empty until then).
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
     user accepted: besides this repository's `site\`, nothing that runs script is published under
     `manassiak.github.io`, and `site\index.html` with `page.js` is part of what the phone trusts.
   - **The landing page gets a policy of its own**, because it shares the app's storage. Its inline script moves
     into `site/page.js` unchanged, and `site/index.html` gets `<meta http-equiv="Content-Security-Policy">` with
     `default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; media-src 'self'; font-src 'self';
     connect-src https://api.github.com; base-uri 'none'; form-action 'none'`. Check it against what the page really
     loads (an inline `style=`, a `data:` picture, the video) and fix the page, not the policy. The Node test that
     forbids `innerHTML` and its like reads `site/page.js` too. On the PC this changes the site's pictures: the
     session there looks at them as `CLAUDE.md` says.
   - The `release` skill, step 8: a note at its `git subtree push` that the same push publishes `site\app\`, and that
     its "the page … describe the published one" has that one exception.
3. **The page goes public**: commit, push `main`, then `git subtree push --prefix site origin gh-pages`. This is a PC
   session's or the user's step, never a cloud session's, and it is public the moment it lands. Open
   `https://manassiak.github.io/time-tracker/app/` on a phone: sample data works, it installs, it works offline. The
   page is not linked from anywhere yet and asks search engines to stay away.
4. **The phone's own trial, before any exe can upload.** A session runs `fakepc.mjs` against the live relay (with
   its `User-Agent`; a cloud session needs the relay's host allowed): the fixtures as a made-up feed under a fresh
   key, and a pairing code whose link it gives the user. The user opens it on their phone within ten minutes and
   goes through step 5's list, on an iPhone the hand-over with the trick and with the paste. If the trick fails, a
   follow-up commit removes `manifest-ios.webmanifest` and the fragment step and bumps `sw.js`'s version. Afterwards
   the session deletes the made-up feed (`DELETE /v1/f/{id}`), and the user unpairs.
5. **The exe.** The PC side is built with its row hidden (PLAN-DESKTOP steps 4, 6 and 8): no exe can pair while
   `PhoneLink.Relay` is empty. Then, in this order and no other (PLAN-DESKTOP step 9): the relay's address, that
   plan's step 7 texts and the update tool's host go in as **one commit** (its item 1); `build.bat`, **nothing
   published**; the user copies that exe over their own, pairs, compares every number on Today with the PC's window
   and does both "By hand" lists; and only then the `release` skill. **Pairing the real data folder is the user's
   own action in their own copy, never a session's** (`CLAUDE.md`: never touch real data). Sessions test with
   `--data` copies, the fake relay and `fakepc.mjs`.
6. Only when the exe with the feature is published (PLAN-DESKTOP step 9): the link and the sentences on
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
- **Besides this repository's `site/`, nothing that runs script is published under `manassiak.github.io`**, now or
  later (**agreed**, 24 December 2026): every page there shares the app's storage. The landing page is on that host already, so it counts as part
  of the app and gets its own policy at go-live (step 7, item 2). If they would rather not promise that, the app
  needs a host of its own before step 7, and that is a change to PROTOCOL first (the link, the relay's allowed
  origin, the policy).
- Merging: the plan into `main`, `claude/**` in the workflow's triggers, each cloud branch.
- The move to `site/app/`, each push to `gh-pages`, and the moment the page is linked from the public site.

## By hand, on a real phone

Scanning the code from the PC's screen; scanning the same code a second time, or with a second phone (it says the
code was already used, and to choose "Disconnect phones…" if that wasn't a phone of the user's); a code left for
eleven minutes (it has run out); adding to the Home Screen and opening it from there (both systems); on an iPhone
the whole hand-over, with the trick and with the paste, and "Copy code" again a quarter of an hour later (it asks for
the PC's code); after "Disconnect phones…" on the PC, the phone's "no longer shares" screen with its last numbers,
then on an iPhone: scan in Safari, "Copy code", "Paste" in the Home Screen app; "Unpair this phone…" in the Home
Screen app and its sentence about Safari; the pair that survives a restart of the phone; a Safari-tab pairing after
eight days unused; airplane
mode; the relay switched off for a minute (`OFF`), which must read "Can't reach the relay"; the PC asleep overnight
and the stale line in the morning; dark and light following the system; the phone's largest text size.
