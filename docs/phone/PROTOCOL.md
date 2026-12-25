# Phone view: the contract (v1)

What the PC writes, what the relay stores and what the phone reads. `PLAN-DESKTOP.md` builds the writer, `PLAN-COMPANION.md`
the relay and the reader. **Both sides are tested against this file and against `reference/vectors.json`.** Change this
file first, then the code; a change that an already published exe or page can't read needs a new version (see Versions).

Status: being built. Sections 1 and 2 (keys, pairing code, envelope) were run and pass in both directions, C# 5 on Mono
against WebCrypto in Node 22 (`reference/`; `node reference/envelope.mjs` repeats the browser side). The PC writes the
feed (section 3): `source/src/CorePhoneFeed.cs`, with a made-up one in `phone/fixtures/`. What it sends and when (section
5) is `source/src/CorePhone.cs`, the requests themselves `source/src/Phone.cs`.

## 1. Words and keys

- **Feed**: the PC's copy of its totals, as a handful of encrypted blobs on the relay. One PC, one feed.
- **Relay**: a small web service that stores blobs it cannot read and hands them out.
- **K**, the link key: 32 random bytes, made on the PC when the user sets the feature up. Whoever has K can read the
  feed. It lives on the PC (`phone.key`, protected for that Windows account) and in each paired phone's browser storage.
  **K is never in a link, a QR code or an address.**
- **W**, the write token: 32 other random bytes, on the PC only. Whoever has W can replace or delete the feed.
- **P**, a pairing code: 16 random bytes, made fresh every time a code is shown. It works **once**, for 10 minutes,
  and is what the QR code carries.
- Derived with HKDF-SHA256 (RFC 5869), salt = the ASCII bytes of `TimeTracker phone feed v1`:

  | From | info (ASCII) | length | use |
  |---|---|---|---|
  | K or P | `enc` | 32 bytes | AES-256 key |
  | K or P | `mac` | 32 bytes | HMAC-SHA256 key |
  | K or P | `id`  | 16 bytes | where it is on the relay, written as 32 lower-case hex digits: the feed's id (from K), the code's id (from P) |
  | W | `app` | 32 bytes | names apps in the feed (below) |

- **An app's id** in the feed = the first 12 hex digits of HMAC-SHA256, key `app`, over the app's stored key as UTF-8.
  The stored key (an exe's file name with its ending, for some with a folder in front) never leaves the PC. The `app`
  key comes from W, which no phone ever gets: somebody who can read the feed cannot test a guess ("is `x.exe` in
  it?"). A new K always comes with a new W, so the ids change with the link. Should two keys ever give one id, their
  time is added up under the first one's name.
- base64url everywhere means RFC 4648 section 5 **without padding**.

**Pairing.** The PC makes P, seals `{"v":1,"k":"<K as base64url>"}` as an envelope (section 2) under the keys derived
from P, with the name `pair`, and stores it on the relay under P's id. It shows the **pairing link**

    https://manassiak.github.io/time-tracker/app/#p=<P as base64url, 22 characters>

as a QR code (70 characters: version 5 at error correction M, 37 x 37 modules). The phone takes the blob from the relay,
which hands it out once, opens it with P and so has K. The relay remembers a used code's id until its daily clean-up after the code's ten
minutes, so a used code cannot be put back: a second take says "already used" (`410`). Reserved for later, ignored by v1: `&r=<relay
origin>`.

Why the link doesn't carry K itself: a browser keeps every address it opened in its history, fragment included, and
may sync that history to an account and to other devices. Removing the fragment from the address bar does not remove
it from the history (tried in Chromium: the history file still held the secret). A code that is dead after one use and
after ten minutes is of no use in a history, a screenshot or a stream to anyone **but the relay**: whoever runs it, or
can restore its deleted rows, could have kept the sealed key and could open it with a code found later. So a picture
of the code is still not something to share. If someone else uses a code first, the real phone is told so (`410`) and
tells the user to choose "Disconnect phones…" on the PC, which makes a new K: a new code alone would hand the same K
to both. The PC withdraws a code it no longer shows (hidden, replaced, page closed) by taking it itself.

## 2. The envelope

Every blob on the relay is one envelope:

```
magic "TTF" 0x01 (4 bytes) | IV (16 random bytes) | ciphertext | tag (32 bytes)

ciphertext = AES-256-CBC, PKCS#7 padding, key enc, over the body
tag        = HMAC-SHA256, key mac, over: magic | L | name | IV | ciphertext
             name = the blob's name as UTF-8 (section 4; "pair" for a pairing code's blob), L = its length as one byte
body       = gzip( the blob's JSON as UTF-8, no BOM )
```

- A fresh random IV for every upload.
- **The reader checks the tag first**, in constant time (`subtle.verify` in the browser), and refuses the blob before it
  decrypts anything. A wrong length (under 68 bytes, or ciphertext not a multiple of 16) or a wrong magic is refused too.
- The name is in the tag so that the relay cannot hand out one month as another.
- **The reader stops unpacking at 4 MB** and refuses the blob: no blob of a feed comes near that.
- Why CBC with HMAC and not AES-GCM: .NET Framework 4.x has no managed AES-GCM, and the app allows no Win32 in core
  files. Encrypt-then-MAC with two derived keys is the standard construction that both sides have.
- A blob's **hash** (used in section 3) = the first 8 hex digits of SHA-256 over its JSON bytes, before gzip.
- gzip's bytes differ between implementations (Mono, .NET Framework, a browser). Only what they unpack to is compared,
  never the sealed bytes of a gzipped body.

Test vector (`reference/vectors.json`; the body here is bare bytes, not gzipped, so the envelope is the same everywhere):

```
K    = 000102…1f                 (base64url AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8)
W    = 202122…3f                 (base64url ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8)
enc  = cdcc99b2b01fcf9d127077d8ac0089c764d18b4f233b86375d68ba6e773cb4a5
mac  = 4dd94565673c688f4362d49c3a74bceb0b83758462fa221ee851c96797a06775
id   = c1502b736b38c16524cd84bb193a50e8
app id of "code.exe" = 278b6469215e   (key `app` from W)
P    = 404142…4f                 (base64url QEFCQ0RFRkdISUpLTE1OTw)       its id = 205de80da4ab6028d32323a13243334c
```

The file also holds: an envelope that must come out byte for byte (`seal`), a gzipped blob from each side that the
other must open (`open`, `openFromBrowser`), three envelopes that must be refused (`refuse`: another name, a flipped
bit, cut short), and a pairing code with its blob (`pair`), which the link key must not open.

## 3. The feed

Four kinds of blob: `head`, `names`, one `m-YYYY-MM` per month, and up to 16 with icons, `i-0` to `i-f`.

**Rules for the writer** (the PC writes its JSON by hand; there is no serializer in the app)
- **The same data gives the same bytes**, or hashes change for nothing and everything is sent again:
  - no whitespace outside strings; keys in the order listed below; a key that is "absent when…" is left out, not `null`;
  - numbers through `Fmt.Inv`; strings escape `"`, `\` and everything under U+0020 (as `\u00XX`), nothing else;
  - in `head` and in a month, the `apps` table is the ids that blob uses, sorted ordinally, and the `cats` table the
    rule category names it uses, sorted ordinally (`names` has its own `cats` and `apps`, described there); `months`
    keys ascending; `names.apps` keys sorted ordinally; `limits` sorted by `kind`, then `name`.
- **Seconds are written with `"0.###"`**: three decimals, what the usage files hold. Before adding rows up, each one is
  taken as the file would hold it (formatted with the store's own format and read back), so the same day gives the
  same bytes before and after a restart.
- Days are the PC's **logical days**, `yyyy-MM-dd` (the day starts at `dayStart`, 4 AM by default). Hours are **clock
  hours** 0-23 on the PC: hour 1 of day D is 1 AM on the calendar day after D. A day's hours are shown in the order
  `(hour - dayStart + 24) % 24`.
- **Apps go by id and display name** (`names`). The display name is what the PC's window shows (`AppInfo.DisplayName`),
  with one exception: when that name is a Windows user's (but for case, spaces, dots, dashes and underscores it is the
  folder directly under `\Users\` in the app's path, or `Environment.UserName`: a `game.exe` that lies loose in a user's
  folder goes by that folder), the exe's name without its ending is sent instead. An app's or a website's name longer
  than 64 characters is cut to 63 and `…`.
- **A website's name is sent only when it is a well-known site or looks exactly like a domain**: a name on the
  well-known list (below), or a name of two to four labels joined by dots, each label 1 to 63 of `a-z`, `0-9` and `-`
  (lower case only), whose last label is `com org net edu gov io dev app info me tv gg xyz ai co uk de fr nl eu` or any
  other two letters except `md py sh rs ps pl cs ts js go rb db cc hh`. Every other name was guessed from a tab's title,
  or is a file's name: its time is added to that browser's `Other sites` (`Extract.OtherSites`). A name is on the
  well-known list when `Sites.KnownName` gives that very name (`YouTube`, `Booking.com`), or gives another one and the
  name has no dot, slash, backslash or colon (`Soundcloud`) or is a domain by the rule above once it is in lower case
  (`Reddit.com`). `Sites.KnownName` alone is not enough: it also finds the brand in a file's name (`google.docx`) and in
  a page's address (`github.com/someone/something`), and neither may be sent. This is an allow-list on purpose; the PC
  does not record whether a name came from the address bar or from a title, so a tab title that is written exactly like
  a domain is still taken for one.
- **A day's `s` holds at most 200 rows**, the biggest by seconds (equal ones by app id, then name, ordinal; `Other
  sites` rows are always kept and count among the 200); a row under 1 s, and what is over 200, is added to its
  browser's `Other sites`.
- Apps that were recorded and later set to "not tracked" stay in, flagged, exactly as the PC's own window counts them.

**Never in any blob**: window titles, document and project names, file paths, an app's stored key (the exe's file name
with its ending, for some with a folder in front), the Windows user name, the PC's name, counts of keys, clicks or mouse travel, the timeline's segments, rule texts, and anything of the
spicy setting (no mark, no flag, no badge of such a family, whatever the setting says).

**In it, and worth saying in the privacy text**: the names and icons of apps as the PC shows them (for a program that nothing
names better, that is its exe's name without the ending, its folder's name, or the title its window had when it was
first seen); the websites the user spent time on, by name or by domain (`example.com`: every domain the PC read from
an address bar, well known or not), never the page or the rest of the address; which app is in front right now and whether the user is away or paused; when a timed pause ends;
the first and last tracked moment of each day; how long the PC was on.

**Rules for the reader**
- "Today" is `head.today`. The phone never works out the day, the hour or a time zone from its own clock.
- Every total over more than one row is **the sum of the rows, rounded once at the end**, as the PC does it
  (`Service.GetSummary` adds, `Fmt.Dur` rounds).
- Unknown keys are ignored. A blob whose `v` is higher than the reader knows shows "Update this page" instead of numbers.
- Every string of the feed is text: it reaches the page through `textContent`, never as markup.

### `head`: today, the state and the index (sent every few minutes)

Spaced out here to be read; on the wire it has no whitespace.

```json
{ "v": 1, "app": "2026.12.23", "at": 1798038311, "off": 60, "dayStart": 4,
  "today": "2026-12-23", "first": "2026-11-01", "more": false,
  "state": "active", "now": 0, "until": 0,
  "apps": ["278b6469215e", "2eb773aae7c9", "7350a6fb783e"],
  "cats": ["Deep work"],
  "day": { "d": "2026-12-23",
           "r": [[9, 0, 0, 2400], [10, 0, -1, 3012.5], [14, 2, -1, 2880], [15, 1, -1, 1260.5]],
           "s": [[1, "Other sites", 360.25], [1, "YouTube", 900.25]],
           "on": 27060, "fl": [33000, 57900] },
  "limits": [{ "kind": "cat", "name": "Games", "limit": 7200, "used": 2880, "over": false }],
  "game": { "…": "below" },
  "names": "9f2c11ab",
  "months": { "2026-11": "d7096924", "2026-12": "5d0e77a1" },
  "icons": { "2": "77aa01c3", "7": "0b1f9e52" } }
```

In this example only the ids of Code (`278b6469215e`) and the hash of `2026-11` are real (they are the vectors'); the
other ids and hashes are made up, and `game` is the object shown further down.

| Key | Meaning |
|---|---|
| `app` | The exe's version, for the phone's "update the PC app" hints. |
| `at`, `off` | When this was built: Unix seconds (UTC), and the PC's offset from UTC in minutes at that moment. The phone shows "as of 4:05 PM" from `at + off`, in the PC's time, not its own. |
| `first` | The first recorded day, or `null`. |
| `more` | `true` while older months are still being sent for the first time. |
| `state` | `active`, `idle`, `paused`, `ignored` or `none` (`Status.State`). |
| `now` | Index into `apps` of the app in front when `state` is `active`, else -1. Never its title. |
| `until` | Unix seconds at which a timed pause ends; 0 when not paused, or paused until resumed. |
| `apps`, `cats` | This blob's own tables (see the writer's rules): app ids, and the category names that title rules gave to rows. |
| `day` | Today, as a day object. |
| `limits` | Today's daily limits (`GetLimitStatuses`), only those that apply today; a `site` limit whose name the website rule would not send is left out. `kind` is `cat`, `app` or `site`; `name` the category, the app's display name or the site, without any "(category)" tail; `limit` and `used` in seconds. A limit's own key is not sent (for an app it holds the exe's name). |
| `game` | Level, streak, quests, newest badges; `null` if it cannot be had. |
| `names` | The hash of the `names` blob. |
| `months` | The hash of every month blob that is **on the relay now**. A month that isn't listed has no data (or, while `more`, hasn't arrived). |
| `icons` | The hash of every icon blob that is on the relay now, by the last digit of its name, ascending. Absent when there is none. |

**Day object** (the same in `head` and in a month):

| Key | Meaning |
|---|---|
| `d` | The day. |
| `r` | Rows `[hour, app, rule category, seconds]`: `app` indexes the blob's `apps`, `rule category` its `cats`, or -1 when the row takes its app's category. One row per hour, app and rule category, sorted by clock hour as a number (0 to 23), then app id, then rule category name (none first), ordinal. The day's total is the sum of its rows. |
| `s` | Websites `[app, name, seconds]`, the browser as an index into `apps`; one row per browser and name, sorted by app id, then name, ordinal. Absent when there are none. Not part of any total. |
| `on` | Seconds the PC was on. Absent when 0. |
| `fl` | First and last tracked second, counted from the **calendar** midnight of `d` (so it can pass 86400). Absent without a timeline. |

**`game`**

```json
{ "level": 98, "xp": 12340, "levelStart": 12000, "nextLevel": 13000, "todayXp": 180,
  "streak": 57, "best": 80, "freezes": 2, "freezeMax": 3, "todayCounts": true, "title": "Legendary Night Owl",
  "left": 42889,
  "quests": [{ "text": "Visit 5 different websites", "progress": "Done", "p": 5, "of": 5, "done": true, "missed": false, "bonus": false, "xp": 40 }],
  "earned": 214,
  "recent": [{ "name": "Night Owl", "text": "…", "tier": 3, "tierName": "Gold", "day": "2026-12-20", "art": "nightowl" }],
  "next": { "name": "…", "level": 100 },
  "seconds": 7311600, "top": "Code" }
```

- Texts (`text`, `progress`, `name`, `tierName`, `title`) are the PC's own sentences from core code, sent ready-made.
  The writer makes them under the invariant culture, so the same data gives the same text on every PC.
- Everything but `title` comes from `Service.GetGame()` and nowhere else (not from the family tables or milestones):
  what that call leaves out stays out. `title` is built as `GetPlayerCard` builds it, without calling it: the rank word
  of the level, then the chosen title word, else the habit title of the last 30 days (`PLAN-DESKTOP.md`, step 2).
- `left`: seconds until today's quests close, as of `at`; -1 when the quest clock isn't on today. The phone shows
  `left` minus the time since (the relay's `X-Now - X-Stored`, then its own elapsed time), as the PC writes it: rounded
  up to the minute, at least one minute. It never re-runs game rules.
- **The typing quest** (`Quest.Id` `keys`) goes without its numbers: `text` "Typing goal", `p` 1 when done else 0,
  `of` 1, `progress` "Done", "Missed" or "Not yet". Its real goal and count stay on the PC.
- `recent`: the newest **earned** badges, at most 8 (`Game.RecentBadges`), **without** badges that need key or mouse
  counting (`Badge.Input`) and without any of a spicy family. Nothing unearned is sent, so nothing secret needs
  masking. `art` is the family's id; the page shows a picture when it carries one of that name, else a letter.
- `earned`, `seconds`, `top`: the count of earned badges, all-time tracked seconds and the most used app's display
  name (`GameState.AppTotals`; `""` while nothing is recorded).
- `next`: what a coming level unlocks. Absent past the last reward.

### `names`: what the apps and categories are called (sent when it changes)

```json
{ "v": 1,
  "cats": ["Games", "Work", "Browsing", "Social", "Entertainment", "System", "Other", "Deep work"],
  "apps": { "278b6469215e": ["Code", "Work", 0], "f079f5cbb937": ["Steam", "Games", 2], "f9581841dcc5": ["Café", "Other", 0] } }
```

- `cats`: exactly what `Service.AllCategories()` gives, in its order (the seven built-in ones, then the user's own as
  it sorts them). Never sorted again: the colours below go by this order.
- `apps`: every app with recorded time: id -> `[display name, category, flags]`. Flags: 1 = not tracked now (ignored),
  2 = a launcher (`Service.Launchers`); both = 3.
- A row's category is its rule category if it has one, else its app's category from here: the phone adds up categories
  itself, so re-categorising an app re-sends only this blob.
- **Game time** is every row whose category (its rule category, else its app's) is exactly `Games` and whose app is
  not a launcher, added up per app (`Service.GetGameTimes`). It is decided per row, not per app.
- Colours are the phone's, by name. Five are in `site/style.css` (Work, Games, Browsing, Social, and Entertainment as
  `--fun`); System and Other are in `Theme.cs`: `#b3c3d1` and `#80868b` dark, `#4f6577` and `#9aa0a6` light. The first
  custom name in `cats` is cyan, the second purple, the rest the grey of Other.
- Tone (which way a change is "good"): Work +1, Social and Entertainment -1, the rest 0 (`Categories.Tone`).

### `m-YYYY-MM`: one calendar month of past days (sent when it changes)

```json
{ "v": 1, "month": "2026-11", "apps": ["278b6469215e", "f9581841dcc5"], "cats": [],
  "days": [ { "d": "2026-11-01", "r": [[9, 0, -1, 2400.5], [10, 0, -1, 2700], [10, 1, -1, 812.125]], "on": 7200, "fl": [32700, 39520] } ] }
```

(This is `open` in `reference/vectors.json`, sealed, with its hash `d7096924`.)

Every recorded day of that month (one with at least one row) **before today**, ascending. Today is only ever in `head`.
Measured with the writer on the stress test's "heavy use" history, seconds with three decimals and every website sent:
the biggest month 24 KB sealed, a year about 280 KB, `head` 2.5 KB, `names` 1.5 KB. The fixtures' months are under 5 KB.
At that size the relay's 3 MB a feed hold about seven years beside the icons.

### `i-0` to `i-f`: icons (sent when they change)

```json
{ "v": 1, "apps": { "278b6469215e": [0, "iVBORw0KGgo…"] }, "sites": { "GitHub": [1, "iVBORw0KGgo…"] } }
```

- `apps` by app id, `sites` by the name the site has in the feed, each sorted ordinally; both are always there. An app is in
  the blob of its id's first digit, a site in that of the first hex digit of SHA-256 over its name (UTF-8). That only spreads
  them: the reader takes every blob and looks an icon up by id or name (a site's in any case of letters).
- An icon is `[plate, PNG as base64url]`: at most 64 x 64 pixels and 14,000 bytes. `plate`: 0 shows on any ground, 1 is dark
  and needs a pale plate behind it in the dark look, 2 is pale and needs a dark one in the light look.
- **Which**: the 100 apps with the most recorded time, and of the well-known sites (`Sites.KnownName`) the 60 with the most.
  Only sites whose name may be sent anyway, and of those only icons that are built into the exe: the PC never fetches one.
  What has no icon is left out, and so are the least used of a blob that would pass 60,000 bytes.
- The PC looks once an hour, and when `names` was sent, whether that list is another one, and makes the icons again only then
  or when a new month begins. They wait until every month has been sent once.
- They are an extra: a reader shows the first letter for what has no icon, and never waits for one.

## 4. The relay

Base address: one value in the exe and one in the page (set when the relay is deployed; see `PLAN-COMPANION.md`).
Blob names match `^(head|names|i-[0-9a-f]|m-\d{4}-\d{2})$`; ids are 32 lower-case hex digits; anything else is `400`.

| Request | Who | Answer |
|---|---|---|
| `PUT /v1/f/{id}/{name}` with `Authorization: Bearer <W as base64url>`, body = the envelope | PC | `201` when this PUT created the feed (the first ever, or the first after the relay lost it), else `200`; both with `{"every":300}`. Creating remembers SHA-256 of the token; later PUTs must match it. |
| `DELETE /v1/f/{id}/{name}`, same header | PC | `204`, also when it was already gone. |
| `DELETE /v1/f/{id}`, same header | PC | `204`. The blobs are gone; the id and the token's hash stay for good as a **tombstone** (a few dozen bytes). |
| `GET /v1/f/{id}/{name}` | phone | `200`, the envelope, with `X-Hash` (the first 16 hex digits of SHA-256 over the stored envelope: the relay's own, not the JSON hash of section 2), `X-Stored` (Unix seconds it arrived) and `X-Now` (the relay's clock, Unix seconds). |
| `GET /v1/f/{id}/{name}?if=<X-Hash>` | phone | `204` with `X-Stored` and `X-Now` when the stored blob still has that hash: nothing to download. |
| `POST /v1/p/{id}`, body = a pairing code's envelope, at most 1 KB | PC, or a phone handing over | `201`. Kept for 10 minutes. `409` when that id is there or was used. |
| `POST /v1/p/{id}/take`, no body | phone (the PC, to withdraw a code) | `200` and the envelope, **once**: the envelope is deleted with this answer and the id stays, marked used, until the daily clean-up after the code's time is over. A second take is `410`. |
| `GET /v1/` | anyone | `{"ok":true}` as `application/json`: is it there. |

- A tombstone keeps a dead feed's place: a PUT with the same token brings the feed back (`201`), any other PUT is `401`,
  a GET is `410`. So nobody who still holds an old K can put a feed of their own under it, ever. A feed coming back
  from its tombstone is not held up by the closed switch, the 500 places or the counts of new feeds, only by the 400 MB.
- A feed nobody wrote to for 90 days is deleted the same way, with a tombstone: when its PC comes back, its next PUT
  answers `201` and the PC sends everything again.
- Reading needs only the id: it is 128 unguessable bits that exist only where K is. Nothing can be listed.
- **A request with an `Origin` header other than `https://manassiak.github.io` is `403`** before anything is counted
  or stored (the PC sends none). It stops other websites from using their visitors' browsers to fill the relay; a
  program can forge the header, so the limits stay.
- The browser's requests are GETs without custom headers and POSTs without a content type (that is why the condition
  is `?if=` and not `If-None-Match`, and why a code is stored with POST): no CORS preflight. Answers carry
  `Access-Control-Allow-Origin: https://manassiak.github.io`, `Access-Control-Expose-Headers: X-Hash, X-Stored, X-Now,
  Retry-After`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff` and `Content-Type: application/octet-stream` (the two
  JSON bodies, `{"ok":true}` and `{"every":300}`, as `application/json`).
- Every client sends a `User-Agent` that names it (`TimeTracker/<version>`; a browser has its own): Cloudflare turns
  requests without one away before the relay sees them, and may turn an unusual one away: the exe's exact string is
  tried against the live relay before any exe carries the address (`PLAN-COMPANION.md`, step 7).
- `every` is the relay's brake. Over 300, each of the PC's waits (section 5) is multiplied by `every / 300`.

**Errors** have an empty body. "A day" is a UTC day; `Retry-After` is in seconds.

| Status | When | The PC then |
|---|---|---|
| `400` | bad id, name or body (a body must start with the magic) | logs it; a bug |
| `401` | wrong or missing token | stops uploading, state "problem": this link is no longer accepted |
| `403` | the relay takes no new feeds (switched to closed, 500 live feeds, or 400 MB held), or the request came from another website (`Origin`) | tries again in 6 hours; "the relay isn't taking new PCs right now" |
| `404` | no such feed, blob or code (a code: never there, or run out) | a DELETE counts as done |
| `409` | a code with that id is there or was used | makes a new code |
| `410` | GET on a feed that was deleted; a take of a code that was already taken | (phone: section 6) |
| `413` | a blob over 64 KB, the feed over 200 blobs or 3 MB, or a code over 1 KB | leaves that blob until it changes, goes on with the rest, state "problem"; a month's older copy is deleted and `head` stops naming it (a code: a bug, the code fails; icons: no "problem", the older ones stay) |
| `429` | too many: writes to this feed, writes in all, new feeds or codes from this address or in all. With `Retry-After` to the next UTC day | waits `Retry-After`, at least 10 minutes |
| `503` | switched off, or the database refused (its daily limit). With `Retry-After` | waits `Retry-After`, at least 10 minutes |

An answer without the relay's headers is not the relay's (Cloudflare's own error page, a proxy): a failure like no
connection.

**Limits** (defaults in one block in the relay; tune there)

| What | Limit |
|---|---|
| One blob | 64 KB |
| One feed | 200 blobs, 3 MB |
| Writes to one feed | 400 a day, counted after the token matched (normal use is under 150) |
| Writes in all | 30,000 a day |
| New feeds | 20 a day from one address (every "Set up" and "Disconnect phones" makes one), 200 a day in all; none past 500 live feeds or 400 MB |
| Pairing codes | 30 a day from one address, 3,000 a day in all; 1 KB; 10 minutes |
| A feed nobody wrote to | deleted after 90 days (tombstone) |
| A tombstone, a used code's id | for good; until the daily clean-up after its ten minutes |

An address is an IPv4 address or the first 64 bits of an IPv6 one.

These limits bound what the relay stores. They do not keep it available: one home internet line has many addresses,
and from it the day's codes, the day's new feeds, the 500 places or the day's writes can be used up, as can the free
plan's 100,000 requests a day. Then nobody can pair, or no new PC can start, until the next UTC day or until whoever
runs the relay acts (`PLAN-COMPANION.md`, step 1). PCs that are already paired keep their numbers on the phone and
catch up afterwards.

**What the relay can and cannot see.** It sees ids, blob names (so which months exist), sizes and arrival times (so
when a PC is in use, and when its state changed), and the network addresses of the PC at every upload and of the phone
at every read (so roughly where each is, and when the phone's owner looks). It keeps no accounts. For ten minutes, and in Cloudflare's restore history for some days
more, it holds K sealed with a pairing code: it cannot open that without the code from the PC's screen. To count new feeds
and codes per address it keeps a scrambled form of the address for a day; whoever runs the relay could undo that.
Cloudflare keeps deleted rows restorable for some days (7 on the free plan when this was written). It cannot read or
forge a blob, cannot swap one for another, and cannot serve an old month under a new `head` unnoticed (the hash
index). It can withhold updates, or replay an old `head`: the phone cannot tell that from a PC that is switched off,
except that it never goes back behind a `head` it has seen (section 6).

## 5. What the PC sends, and when

- Nothing unless the feature is on (a `phone.key` that this Windows account can open), and never from a run on a copy
  of the data (`--data`), a test or a dev tool.
- **A run** is everything one sync sends: usually one PUT, sometimes a few.
- A routine run every 5 minutes. It PUTs `head` when it differs from the last one sent in more than `at`, `day.on` and
  `game.left`, or when the last `head` is 30 minutes old (the heartbeat: "this PC is on, nothing happened").
- Sooner when `state` changes (not `now`: another app in front waits for the routine run), but not within 60 s of the
  last run and **at most 6 such runs in any hour**; after that a change waits for the routine run. (A day of constant
  flipping then stays under the relay's 400 writes.) While months wait to go up (the first time, or after a change far back): a run every 30 s, 12 months a run, newest
  first.
- After a failure: again in 2 minutes, then every 10; the table in section 4 says what each answer means.
- Order within a run: withdrawals of codes no longer shown (`POST …/take`, the answer thrown away); a waiting pairing
  code; then deletes of feeds that were switched off; then month blobs,
  `names`, the icons, and `head` last, so `head` never names a hash that isn't there yet.
- What the relay answers to a withdrawal, a code or a delete of an old feed never stops the uploads of the live one.
- A `201` for a feed the PC thought was there means the relay lost it: forget what was sent and send everything again.
- A month that has lost all its days is deleted on the relay and leaves `head.months`.
- Switching off, or disconnecting all phones (a new K and W), deletes the feed on the relay; if the PC is offline it
  keeps trying for 30 days, and the relay's 90 days are the backstop.

## 6. What the phone does

- **Pairing**: opened with `#p=`, it takes the code's blob (`POST …/take`), opens it with P and stores what it needs
  of K. A `404` reads "This code has run out. On the PC, choose Show code for a new one." A `410` reads "This code was
  already used. If that wasn't a phone of yours, choose Disconnect phones… on the PC, then Show code." The page
  remembers the id of the last code it met at a start and of the last it made itself, and ignores a later start with
  either.
- **Storage** (IndexedDB): the feed's id, the two keys as keys that cannot be exported again and can only open (decrypt, verify), never seal, and the blobs as they
  came, still sealed. K itself is kept only in a Safari tab on an iPhone or iPad, to hand it to the
  Home Screen app, which has a storage of its own: for that the tab makes a pairing code of its own (`POST /v1/p/{id}`)
  and the Home Screen app takes it. The tab deletes K by itself ten minutes after the last "Copy code" and at the
  latest 24 hours after pairing (checked at every start and refresh); a hand-over after that needs the PC's code again.
- Fetches `head` when it opens, comes back to the front, is pulled down, and every 60 s while visible, with `?if=`.
- Fetches `names`, the icons and the months a view needs when their hash in `head` differs from its copy (the icons once the
  numbers are on show). **A blob whose hash is
  not the one in the newest `head` is never shown and never kept**: the phone fetches `head` once more, and if it still
  doesn't match keeps its previous copy of that blob with its age, or shows "This month hasn't arrived yet" and tries
  again at the next `head`. A listed month that answers `404` is treated the same.
- **Never backwards**: the phone remembers the highest `at` it has opened for this feed and refuses a `head` with a
  lower one: the numbers on screen stay, under "The PC's clock went back · as of <the newest seen>". The way out for
  a PC whose clock really was ahead and was put right: when refused `head`s that differ from each other have kept
  coming for an hour, the phone accepts the newest and takes its `at` as the highest. Pairing again does the same.
- **Age**: "updated 4 min ago" is `X-Now - X-Stored` of `head`, both the relay's clock, plus the phone's own elapsed
  time since, so a clock that is a little wrong on the PC or the phone doesn't matter. A `head` cannot be passed off
  as newer than it is: when the phone's clock minus `at` is between 10 minutes and 36 hours and larger than that age,
  it is the age shown. When `at` is more than 36 hours behind the phone's
  own clock, the line shows the date as well ("as of 20 Dec, 4:05 PM"), whatever the relay's headers say.
- Stale: with `state` `active`, no new `head` for 15 minutes reads "No update since 2:05 PM"; in any other state, 45.
- A fetch that fails while the phone is online reads "Can't reach the relay", not "Offline". A `410` reads "This PC no
  longer shares with this phone." The phone keeps its keys and its last numbers with their age under that sentence,
  offers "Paste a code", and asks for `head` again only when it is opened or refreshed, not every 60 s: a PC back
  from a long break brings its feed back by itself, and a new code replaces the old keys and copies without asking.
  Only "Unpair this phone…" forgets.
- It needs `DecompressionStream` and WebCrypto: iOS and iPadOS 16.4, Chrome 80, Firefox 113 or newer. Without them it
  shows one screen that says so.

## Versions

- `v` is in every blob, and the envelope's fourth byte is its own version. Adding a key is not a new version: readers
  ignore what they don't know.
- The page must go on reading every `v` a published exe writes; the exe never writes a `v` the published page can't
  read. So the page is put online before the exe that needs it.
- The relay's path starts with `/v1/`; a different wire format gets `/v2/` beside it.
- The page's address is in every code the exe shows. If the page ever moves, the old address must go on forwarding
  (with the fragment) until every installed exe has updated.
