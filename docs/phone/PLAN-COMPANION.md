# Plan 1: the phone view (a web app and its relay)

For a Claude Code session. Read `docs/phone/README.md` (why, and what was decided) and `docs/phone/PROTOCOL.md` (the
contract) first. The other half, the Windows app that writes the feed, is `PLAN-DESKTOP.md`.

**The job.** Two small things:
1. **The relay**: a Cloudflare Worker with a D1 database that stores encrypted blobs it cannot read (PROTOCOL section 4).
2. **The page**: an installable web app at `https://manassiak.github.io/time-tracker/app/` that pairs with a PC by a
   link, fetches the blobs, opens them on the phone and shows today, the history, the apps and the progress, in the
   app's own look. It only reads.

**Already decided, don't reopen** (reasons in `README.md`): a web app, not a store app; plain HTML, CSS and JavaScript
modules, **no library and no build step in what is served**, nothing loaded from anywhere but its own folder and the
relay; no account; the key arrives in the link's fragment and stays on the phone; the phone never writes to the feed;
"today" is whatever the PC says it is.

**The look.** `docs/phone/mockups/board-dark.png` and `board-light.png` are the screens; `mockups/prototype.html` is the
same thing to tap through, and its CSS is the starting point (the tokens are `site/style.css`'s, the bottom bar is the
app's rail lying down). British spelling. Durations exactly as the PC writes them.

## Where it can be built

All of it in a cloud session (Node 22 and Playwright with Chromium are there; Mono for the C# side's fixtures), except
what needs the user: a Cloudflare account, a real phone, and the push to `gh-pages`.

## Layout

```
site/app/                 what is served, and nothing else
  index.html  app.css  app.js  config.js  crypto.js  feed.js  model.js  views.js  sw.js
  manifest.webmanifest  icons/  demo/           (demo: a sample feed as plain JSON)
phone/                    never served: tooling, tests, the relay
  package.json            dev dependencies only (wrangler, a QR decoder for one test)
  relay/                  worker.js  schema.sql  wrangler.jsonc  README.md (how to deploy it)
  test/                   *.test.mjs, run by  node --test
  fixtures/               written by the PC side's tools\phone.cs (PLAN-DESKTOP step 2): the shared truth
  tools/                  icons.html, fakepc.mjs
```

Fonts are the page's own (`../fonts/GoogleSansFlex-*.woff2`). Split `views.js` when it grows; keep `model.js` free of
the DOM so Node can test it.

## Step 0. Room for it in the repo

- `TestDocs` (`source/tests/TestsGame.cs`, "site: no file the page doesn't use") fails for any file under `site\`
  that `index.html` or `style.css` doesn't name. Change it in the same commit that adds `site/app/`: files under `app/`
  are checked against `app/sw.js`'s precache list instead (every file there is in the list, every name in the list
  exists), and every `src=`, `href=` and `url(` in `app/index.html` and `app/app.css` exists. Run the core tests
  (`source/build.sh` on Linux; two Steam path tests fail there and are not yours).
- `.github/workflows/tests.yml`: a second job on `ubuntu-latest` with Node 22: `cd phone && npm ci && npm test`.
- `.gitattributes` is `* -text`: new files are LF, no BOM.
- Nothing under `site/` is linked from `site/index.html` yet: that page describes the published release.

## Step 1. The relay (`phone/relay/`)

One Worker in plain JavaScript, one D1 database, a daily cron. The whole behaviour is PROTOCOL section 4; this is how.

```sql
CREATE TABLE feeds (id TEXT PRIMARY KEY, token TEXT NOT NULL, made INTEGER NOT NULL, written INTEGER NOT NULL,
                    bytes INTEGER NOT NULL DEFAULT 0, day TEXT, writes INTEGER NOT NULL DEFAULT 0) WITHOUT ROWID;
CREATE TABLE blobs (feed TEXT NOT NULL, name TEXT NOT NULL, body BLOB NOT NULL, hash TEXT NOT NULL,
                    stored INTEGER NOT NULL, PRIMARY KEY (feed, name)) WITHOUT ROWID;
CREATE TABLE makers (day TEXT NOT NULL, who TEXT NOT NULL, n INTEGER NOT NULL, PRIMARY KEY (day, who)) WITHOUT ROWID;
```

- `token` is the hex SHA-256 of the bearer token as sent. A first PUT inserts the feed (`INSERT OR IGNORE`, then
  compare), so two first PUTs cannot both win.
- `makers` counts new feeds per day: one row `who = "all"`, and one per address as
  `SHA-256(day's random salt + CF-Connecting-IP)`; the salt is itself a row of that day. The cron deletes every row
  of earlier days, and with them any trace of an address.
- The cron also deletes feeds whose `written` is older than 90 days, with their blobs.
- All limits as one block of constants at the top; two variables in `wrangler.jsonc`: `OPEN` (take new feeds) and
  `OFF` (answer everything with 503): the two switches for a bad day.
- Every answer: the CORS and no-store headers of PROTOCOL; never HTML; `OPTIONS` answered for completeness.
- No logging of ids, tokens or addresses.
- Cloudflare's free plan, as its docs said in December 2026 (check again when deploying; links in `README.md`):
  100,000 Worker requests a day; D1 5 million rows read and 100,000 rows written a day, 500 MB a database, and since
  September 2026 queries fail once a daily limit is hit. One upload writes two rows, one read reads one, so the day's
  budget is roughly 300 PCs in constant use. The relay's own caps keep it far below that.

Tests (`phone/test/relay.test.mjs`, against the Worker running locally with wrangler's local D1; no network): every
row of PROTOCOL's request table and every error code; the same bytes come back; `?if=`; a second token is refused;
each limit trips; `OPEN=0` refuses new feeds while old ones go on; `OFF=1`; the cron's two deletions with a faked
clock; no path lists anything; headers on every kind of answer.

`phone/relay/README.md`: deploying, written for the user, who does it once. Two routes, both free and without Node on
their PC: connect the GitHub repository in Cloudflare's dashboard (Workers, import a repository, root directory
`phone/relay`) and create the D1 database there; or give a cloud session a Cloudflare API token as an environment
secret and let it run `npx wrangler deploy`. Then: run `schema.sql`, open `/v1/` and see `{"ok":true}`, and tell
Claude the address. Say which numbers to watch in the dashboard and where the two switches are.

## Step 2. Reading the feed (`crypto.js`, `feed.js`, `model.js`)

- `crypto.js`: `docs/phone/reference/envelope.mjs` without its self-check: `derive`, `open`, `gunzip`, `hashOf`. It
  already passes `reference/vectors.json` against the C# side. The tag is checked before anything is decrypted.
- `feed.js`: pair (K -> keys and id), `refresh()` (`head` with `?if=`), `names()`, `month("2026-11")` by the hashes in
  `head`; after opening a blob compare its hash with the index and fetch `head` once more on a mismatch. IndexedDB
  holds K and the opened blobs; ask `navigator.storage.persist()`. Age comes from the relay's `X-Now` and `X-Stored`.
- `model.js`: pure functions from blobs to what the screens show. The rules are the PC's; port them, don't invent:

  | What | The PC's rule (file) |
  |---|---|
  | durations | `Fmt.Dur`, `Fmt.DurShort`, `Fmt.HourLabel` (`Model.cs`): whole seconds, half away from zero; "45s", "12m", "3h 05m", "2,031h 05m"; minutes cut, not rounded |
  | a row's category | its rule category, else its app's (`Service.RowCategory`) |
  | hour order | from `dayStart`: `(hour - dayStart + 24) % 24` |
  | a period | today, 7, 30, all (`CorePeriod.cs`): 7 days includes today; the daily average divides by the days from the later of start and `first` to today |
  | against before | `Service.GetComparison`, `UpTo`, `Recorded` (`Service.cs`): the same length just before; when the period ends today the earlier one is cut at the same time of day and the hour the cut falls in counts in part; nothing when too little was recorded then. "Now" is `head.at + head.off`, never the phone's clock |
  | the chip's sentence and tone | `MainForm.ChipFor` (`MainFormRender.cs`): none when both sides are under 60 s; "About the same as …" under 60 s apart; tone from `Categories.Tone` |
  | top apps today | `GlanceForm.Fill` (`Glance.cs`): five, without ignored apps and those under 30 s, then "+n more apps" |
  | websites, games | summed across browsers by name (`GetSites`); a game is category Games and not a launcher (`names` flags) |
  | the state line | the glance's: "Tracking · name", "Paused · you're away", "Paused until 3:40 PM", "Not tracking · ignored app", "Waiting for a window" |

Tests (`node --test`): the vectors; every blob in `phone/fixtures/` opens and equals its plain JSON; **every number
and string in `fixtures/expected.json` (the PC's own answers) comes out of `model.js` the same**; a `v` from the
future, a wrong tag, a missing month and a hash mismatch each do what PROTOCOL says; the QR fixture
(`fixtures/qr-link.txt`) decodes, with an independent decoder from `devDependencies`, to the vector link. Until the PC
side's tool exists, write two or three blobs by hand from PROTOCOL's examples and swap them for the real fixtures later.

## Step 3. The shell, pairing and Today

- `index.html`: one page, `<script type="module">`, a strict policy in a `<meta http-equiv="Content-Security-Policy">`
  (`default-src 'self'; connect-src` the relay's origin; no inline script or style), `referrer` `no-referrer`,
  `robots` `noindex`. `config.js` holds the relay's address; a test keeps it equal to the policy's.
- **Pairing**: read `#k=` at start; 43 base64url characters or it is not a link. Take the key, **remove the fragment
  with `history.replaceState` before any request**, derive, store, fetch `head`. A second link while paired asks
  before replacing. "Paste the link" does the same from a text field. Never put K in a URL again, a log or an error.
- **First start** (no key): the pair screen of the mock-up, with "Look around with sample data", which runs the same
  code on `demo/`'s plain blobs under a "Sample data" banner.
- **The top line is always there**: state and age ("Tracking · Code · updated 2 min ago"), from PROTOCOL section 6:
  stale after 15 minutes when the PC was active, 45 otherwise ("No update since 2:05 PM"), "Offline · as of 4:05 PM"
  without a connection. Numbers that are old stay on screen with their age; never a blank page.
- **Today**: the mock-up, top to bottom: day switcher, total, the chip, the split bar with its legend, by hour, four
  tiles (busiest hour, most used, first - last, PC on), streak and quests, top apps, limits. The day switcher walks
  back through the months; a day without data says so.
- States to build and to show in a picture each: waiting for the first copy (`404` on `head`), the feed is gone after
  it was there ("Your PC stopped sharing"), a blob that won't open, a `v` too new ("Update this page"), `more`
  ("Older months are still arriving"), paused, empty day.
- Light and dark from the system, a switch in the sheet; `prefers-reduced-motion`; safe-area insets; text in `rem` so
  the phone's text size works; targets 44 px; every chart has its numbers as text for a screen reader, and no
  meaning rests on colour alone.

## Step 4. History, Apps, Progress, the sheet

- **History**: 7 days, 30 days, this year, all time: total and daily average, the chip, bars per day (per week or
  month for long ranges, as `Summary.Kind` does), the month as a calendar shaded by time, the days as a list; a tap on
  a day opens it in Today. Fetch only the months a view needs.
- **Apps**: Apps, Categories, Sites, Games for a period: name, time, share, change against before ("–" under 60 s).
  A tap opens the app's own page: its days as bars and its total. Ignored apps are marked "(not tracked)".
- **Progress**: level ring and title, XP, streak and best, today's quests with their countdown, the newest badges as
  medals in their tier colours (`site/style.css` has the colours) with the picture when `site/img/badges/` has one of
  that name, hours tracked, most used. The page knows no badge by name: it draws what the feed says.
- **The sheet** (the cog): paired since, last update, the PC's day start, light or dark, install hint, "Unpair this
  phone…" (asks; deletes K and the cache on this phone only, and says that the PC's page switches the copy off).

## Step 5. Installable, offline, and the iPhone's separate storage

- `manifest.webmanifest` (`name` and `short_name` "Time Tracker", `start_url` and `scope` `./`, `display`
  `standalone`, colours of the dark theme), icons 192, 512, maskable 512 and an Apple touch icon, rendered with
  Playwright from `phone/tools/icons.html` (the clock on the app's blue tile).
- `sw.js`: a versioned precache of every file of the app and the two fonts; cache first for those; **requests to the
  relay are never cached by it** (the app keeps what it opened). A new version waits and the app offers "Update".
- Android: the installed app shares its storage with the browser that installed it. Offer "Install" on
  `beforeinstallprompt`.
- **iPhone and iPad: a Home Screen app does not share storage with Safari** (WebKit bug 181849; only cookies are
  copied at install since iOS 17.2, and a key must never be in a cookie). So scanning the code pairs Safari, and the
  app added to the Home Screen starts unpaired. Always build the sure way: after pairing in a Safari tab show "Add to
  Home Screen" with a "Copy link" button and the sentence that the Home Screen app asks for it once; unpaired and
  standalone, the pair screen leads with "Paste the link". Then try, **on the user's iPhone**, whether one of these
  makes the paste unnecessary, and keep it only if it works there: leaving the fragment in place until the app is
  installed, with no `start_url` in the manifest; or a manifest made on the spot whose `start_url` carries the
  fragment. No source settles this; the device does.
- Camera scanning inside the app is not in v1 (iOS has no `BarcodeDetector`; it would need a decoder library).

## Step 6. End to end, and pictures for the user

- `phone/tools/fakepc.mjs` seals `fixtures/` with a key and PUTs them to the local relay. A Playwright test opens the
  page with that key, with requests to the real relay's address routed to the local one (`page.route`: no test switch
  in the served code), and checks the numbers on Today, History and Apps against `expected.json`.
- The same run fails on any request that goes neither to the page's own folder nor to the relay, on any console
  error, and if the address bar still holds a fragment after pairing.
- Screenshots of every screen and state, 390 x 844 and 360 x 740, light and dark: show them to the user before
  calling a screen done (`CLAUDE.md`: mock-ups or real screenshots, not descriptions).

## Step 7. Going live

1. The user deploys the relay (step 1's README) and says its address. Put it in `site/app/config.js`, the policy in
   `index.html`, and `PhoneLink.Relay` on the PC side.
2. Commit, push, then `git subtree push --prefix site origin gh-pages` from `main` (with the user's go-ahead: it is
   public the moment it lands). Open `https://manassiak.github.io/time-tracker/app/` on a phone: sample data works,
   it installs, it works offline.
3. When the PC side is built (PLAN-DESKTOP steps 4 and 6): pair the real PC on its own data, compare every number on
   Today with the PC's window.
4. Only when the exe with the feature is published: the link and the sentences on `site/index.html` and `README.md`.

## Not in v1 (the feed has room for each)

- **Pictures.** App icons (the PC's icon cache as one more blob), website icons and badge art (static files on the
  page, exported by a tool, without the families the public page doesn't carry). Until then: the letter in a circle,
  as the PC draws an app without an icon.
- The day's timeline, projects, documents. More than one PC on one phone. The relay's address in the link (`&r=`),
  for someone who runs their own.
- Notifications. A push needs a server that knows when something happened: the relay would have to learn more than
  it should. Decided against for now.

## Ask the user, don't guess

- iPhone or Android (or both)? It decides how much of step 5 matters first.
- The Cloudflare account and the deploy: theirs to do, once.
- Each push to `gh-pages`, and the moment the page is linked from the public site.

## By hand, on a real phone

Scanning the code from the PC's screen; adding to the Home Screen and opening it from there (both systems); the pair
that survives a restart of the phone; airplane mode; the PC asleep overnight and the stale line in the morning; dark
and light following the system; the phone's largest text size.
