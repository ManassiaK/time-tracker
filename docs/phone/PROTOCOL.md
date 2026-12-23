# Phone view: the contract (v1)

What the PC writes, what the relay stores and what the phone reads. `PLAN-DESKTOP.md` builds the writer, `PLAN-COMPANION.md`
the relay and the reader. **Both sides are tested against this file and against `reference/vectors.json`.** Change this
file first, then the code; a change that an already published exe or page can't read needs a new version (see Versions).

Status: design. The envelope (section 2) was run and passes in both directions, C# 5 on Mono against WebCrypto in Node 22
(`reference/`). The feed (section 3) and the relay (section 4) are specified here and not built yet.

## 1. Words and keys

- **Feed**: the PC's copy of its totals, as a handful of encrypted blobs on the relay. One PC, one feed.
- **Relay**: a small web service that stores blobs it cannot read and hands them out.
- **K**, the link key: 32 random bytes, made on the PC when the user switches the feature on. Whoever has K can read the
  feed. It lives in three places only: the PC's `phone.key`, the pairing link, the phone's storage.
- **W**, the write token: 32 other random bytes, on the PC only. Whoever has W can replace or delete the feed. It is not
  in the pairing link, so a leaked link can read but not vandalise.
- Derived from K with HKDF-SHA256 (RFC 5869), salt = the ASCII bytes of `TimeTracker phone feed v1`:

  | info (ASCII) | length | use |
  |---|---|---|
  | `enc` | 32 bytes | AES-256 key |
  | `mac` | 32 bytes | HMAC-SHA256 key |
  | `id`  | 16 bytes | the feed's id on the relay, written as 32 lower-case hex digits |

- base64url everywhere means RFC 4648 section 5 **without padding**.
- **Pairing link**: `https://manassiak.github.io/time-tracker/app/#k=<K as base64url, 43 characters>`. 91 characters, which
  is a version 6 QR code at error correction M (41 x 41 modules). The key is in the fragment, which browsers do not send
  to any server. Reserved for later, ignored by v1: `&r=<relay origin>`.

## 2. The envelope

Every blob on the relay is one envelope:

```
magic "TTF" 0x01 (4 bytes) | IV (16 random bytes) | ciphertext | tag (32 bytes)

ciphertext = AES-256-CBC, PKCS#7 padding, key enc, over the body
tag        = HMAC-SHA256, key mac, over: magic | L | name | IV | ciphertext
             name = the blob's name as UTF-8 (section 4), L = its length as one byte
body       = gzip( the blob's JSON as UTF-8, no BOM )
```

- A fresh random IV for every upload.
- **The reader checks the tag first**, in constant time (`subtle.verify` in the browser), and refuses the blob before it
  decrypts anything. A wrong length (under 68 bytes, or ciphertext not a multiple of 16) or a wrong magic is refused too.
- The name is in the tag so that the relay cannot hand out one month as another.
- Why CBC with HMAC and not AES-GCM: .NET Framework 4.x has no managed AES-GCM, and the app allows no Win32 in core
  files. Encrypt-then-MAC with two derived keys is the standard construction that both sides have.
- A blob's **hash** (used in section 3) = the first 8 hex digits of SHA-256 over its JSON bytes, before gzip.

Test vector (`reference/vectors.json`; the body here is the bare JSON, not gzipped, so the bytes are the same everywhere):

```
K    = 000102…1f                 (base64url AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8)
enc  = cdcc99b2b01fcf9d127077d8ac0089c764d18b4f233b86375d68ba6e773cb4a5
mac  = 4dd94565673c688f4362d49c3a74bceb0b83758462fa221ee851c96797a06775
id   = c1502b736b38c16524cd84bb193a50e8
IV   = a0a1…af      name = head      body = {"v":1,"today":"2026-12-23","total":25020}
envelope = 54544601a0a1a2a3a4a5a6a7a8a9aaabacadaeafb482d1b2287722eab15617a85dd7287070fa991aad20e954a3eb
           8524f4188d2fb75976924777c892e0ea68405ee03042e514836ce7058d352b73965ff387eff2e0bd02223037
           af8855bcd8f369f8cbb9
```

Opening it under the name `m-2026-12` must fail; so must any flipped bit.

## 3. The feed

Three kinds of blob. All JSON is written by hand on the PC (no serializer there), so it is deliberately plain: objects,
arrays, strings, numbers, `true`, `false`, `null`.

**Rules for the writer**
- **The same data gives the same bytes**: fixed key order as listed below, tables in the order given, numbers through
  `Fmt.Inv`. Otherwise hashes change for nothing and everything is sent again.
- Seconds are numbers with at most one decimal (`"0.#"`), except a day's total `t`, which is `Math.Round` of the exact sum.
- Days are the PC's **logical days**, `yyyy-MM-dd` (the day starts at `dayStart`, 4 AM by default). Hours are **clock
  hours** 0-23 on the PC: hour 1 of day D is 1 AM on the calendar day after D. A day's hours are shown in the order
  `(hour - dayStart + 24) % 24`.
- **Never in any blob**: window titles, document or project names, file paths (`AppInfo.Path` holds the Windows user
  name), key, click or mouse numbers, the timeline's segments, rule texts, the PC's name, spicy marks or flags.
- A website whose stored name ends in `.pdf` is a file name (a PDF open in the browser, `Sites.NameOf`): left out.
- Apps that were recorded and later set to "not tracked" stay in, flagged, exactly as the PC's own window counts them.

**Rules for the reader**
- "Today" is `head.today`. The phone never works out the day, the hour or a time zone from its own clock.
- Unknown keys are ignored. A blob whose `v` is higher than the reader knows shows "Update this page" instead of numbers.

### `head`: today, the state and the index (sent every few minutes)

```json
{
  "v": 1,
  "app": "2026.12.23",
  "at": 1798038311,
  "off": 60,
  "dayStart": 4,
  "today": "2026-12-23",
  "first": "2025-01-05",
  "more": false,
  "state": "active",
  "now": 1,
  "until": 0,
  "apps": ["code.exe", "eldenring.exe", "chrome.exe"],
  "cats": ["Deep work"],
  "day": { "d": "2026-12-23", "t": 25020, "r": [[9, 0, -1, 2400], [14, 1, -1, 2880]], "s": [[2, "YouTube", 1260.5]], "on": 27060, "fl": [33000, 57900] },
  "limits": [{ "key": "cat:Games", "name": "Games (category)", "limit": 7200, "used": 6000, "over": false }],
  "game": { "…": "below" },
  "names": "9f2c11ab",
  "months": { "2026-12": "5d0e77a1", "2026-11": "0c93fe20" }
}
```

| Key | Meaning |
|---|---|
| `app` | The exe's version, for the phone's "update the PC app" hints. |
| `at`, `off` | When this was built: Unix seconds (UTC), and the PC's offset from UTC in minutes at that moment. The phone shows "as of 4:05 PM" from `at + off`, in the PC's time, not its own. |
| `first` | The first recorded day, or `null`. |
| `more` | `true` while older months are still being sent for the first time. |
| `state` | `active`, `idle`, `paused`, `ignored` or `none` (`Status.State`). |
| `now` | Index into `apps` of the app in front when `state` is `active`, else -1. Never its title. |
| `until` | Unix seconds at which a timed pause ends, 0 if none. |
| `apps`, `cats` | This blob's own tables: app keys, and the category names that title rules gave to rows. Order of first use. |
| `day` | Today, as a day object. |
| `limits` | Today's daily limits (`GetLimitStatuses`), only those that apply today. |
| `game` | Level, streak, quests, newest badges; `null` if it cannot be had. |
| `names` | The hash of the `names` blob. |
| `months` | The hash of every month blob that is **on the relay now**. A month that isn't listed has no data (or, while `more`, hasn't arrived). |

**Day object** (the same in `head` and in a month):

| Key | Meaning |
|---|---|
| `d` | The day. |
| `t` | Its total in whole seconds, as the PC rounds it. Show this; don't add up the rows for the headline number. |
| `r` | Rows `[hour, app, rule category, seconds]`: `app` indexes the blob's `apps`, `rule category` its `cats`, or -1 when the row takes its app's category. Sorted by hour, then app key, then category. |
| `s` | Websites `[app, name, seconds]`, the browser as an index into `apps`. Absent when there are none. Not part of any total. |
| `on` | Seconds the PC was on. Absent when 0. |
| `fl` | First and last tracked second, counted from the **calendar** midnight of `d` (so it can pass 86400). Absent without a timeline. |

**`game`**

```json
{ "level": 98, "xp": 12340, "levelStart": 12000, "nextLevel": 13000, "todayXp": 180,
  "streak": 57, "best": 80, "freezes": 2, "freezeMax": 3, "todayCounts": true, "title": "Legendary Night Owl",
  "closes": 1798081200,
  "quests": [{ "text": "Visit 5 different websites", "progress": "Done", "p": 5, "of": 5, "done": true, "missed": false, "bonus": false, "xp": 40 }],
  "earned": 214,
  "recent": [{ "name": "Night Owl", "text": "…", "tier": 3, "tierName": "Gold", "day": "2026-12-20", "art": "nightowl" }],
  "next": { "name": "…", "level": 100 },
  "seconds": 7311600, "top": "Code" }
```

- Texts (`text`, `progress`, `name`, `tierName`, `title`) are the PC's own sentences from core code, sent ready-made.
- `closes`: when today's quests close, Unix seconds; 0 when the quest clock isn't on today. The phone counts down from
  the relay's clock and never re-runs game rules.
- `recent`: the newest **earned** badges only, at most 8 (`Game.RecentBadges`). Nothing unearned is sent, so nothing
  secret needs masking. `art` is the picture's name, or `""` for a badge whose picture the public page doesn't carry.
- Everything comes from `Service.GetGame()` and nowhere else (not from the family tables, milestones or settings): what
  that call leaves out stays out.
- `seconds`, `top`: all-time tracked seconds and the most used app's name, from `GameState.AppTotals`.

### `names`: what the apps and categories are called (sent when it changes)

```json
{ "v": 1,
  "cats": ["Games", "Work", "Browsing", "Social", "Entertainment", "System", "Other", "Deep work"],
  "apps": { "code.exe": ["Code", "Work", 0], "steam.exe": ["Steam", "Games", 2], "oldgame.exe": ["Old Game", "Games", 1] } }
```

- `cats`: `Service.AllCategories()`: the seven built-in ones, then the user's own, sorted.
- `apps`: every app with recorded time: key -> `[display name, category, flags]`. Flags: 1 = not tracked now (ignored),
  2 = a launcher (`Service.Launchers`). Keys sorted ordinally.
- A row's category is its rule category if it has one, else its app's category from here: the phone adds up categories
  itself, so re-categorising an app re-sends only this blob.
- Colours are the phone's, by name: Work, Games, Browsing, Entertainment, Social, System, Other as in `site/style.css`
  and `Theme.cs`; the first custom name in `cats` cyan, the second purple, the rest the grey of Other.
- Tone (which way a change is "good"): Work +1, Social and Entertainment -1, the rest 0 (`Categories.Tone`).
- A game is an app whose category is `Games` and that is not a launcher.

### `m-YYYY-MM`: one calendar month of past days (sent when it changes)

```json
{ "v": 1, "month": "2026-11", "apps": ["code.exe", "chrome.exe"], "cats": [], "days": [ { "d": "2026-11-01", "t": 30610, "r": [], "on": 33000 } ] }
```

Every recorded day of that month **before today**, ascending. Today is only ever in `head`. Measured on the stress
test's "heavy use" month: about 14 KB sealed; a year about 170 KB; a routine update is one `head` of 1-2 KB.

## 4. The relay

Base address: one constant in the exe and one in the page (set when the relay is deployed; see `PLAN-COMPANION.md`).
Blob names match `^(head|names|m-\d{4}-\d{2})$`; ids are 32 lower-case hex digits; anything else is `400`.

| Request | Who | Answer |
|---|---|---|
| `PUT /v1/f/{id}/{name}` with `Authorization: Bearer <W as base64url>`, body = the envelope | PC | `200` and `{"every":300}`. The first PUT to an unknown id creates the feed and remembers SHA-256 of the token; later ones must match. |
| `DELETE /v1/f/{id}/{name}` and `DELETE /v1/f/{id}`, same header | PC | `204`, also when it was already gone. |
| `GET /v1/f/{id}/{name}` | phone | `200`, the envelope, with `X-Hash` (the first 16 hex digits of SHA-256 over the stored envelope: the relay's own, not the JSON hash of section 2), `X-Stored` (Unix seconds it arrived) and `X-Now` (the relay's clock, Unix seconds). |
| `GET /v1/f/{id}/{name}?if=<X-Hash>` | phone | `204` with `X-Stored` and `X-Now` when the stored blob still has that hash: nothing to download. |
| `GET /v1/` | anyone | `{"ok":true}`: is it there. |

- Errors: `400` bad id, name or body (a body must start with the magic), `401` wrong or missing token, `403` not taking
  new feeds, `404` no such feed or blob, `413` too big, `429` too many (with `Retry-After`), `503` switched off.
- Reading needs only the id: it is 128 unguessable bits that exist only where K is. Nothing can be listed.
- The phone's requests are plain GETs without custom headers (that is why the condition is `?if=` and not
  `If-None-Match`): no CORS preflight. Answers carry `Access-Control-Allow-Origin: https://manassiak.github.io`,
  `Access-Control-Expose-Headers: X-Hash, X-Stored, X-Now`, `Cache-Control: no-store`,
  `Content-Type: application/octet-stream` and `X-Content-Type-Options: nosniff`.
- `every` is the relay's brake: the PC waits at least that many seconds between uploads (never under its own 300).
- The phone's "updated 4 min ago" is `X-Now - X-Stored` of `head`: both are the relay's clock, so a wrong clock on the PC
  or the phone doesn't matter. Between fetches the phone adds its own elapsed time.

**Limits** (one block of constants in the relay; tune there)

| What | Limit |
|---|---|
| One blob | 256 KB |
| One feed | 200 blobs, 8 MB |
| Writes to one feed | 1,000 a day (normal use is under 200) |
| New feeds | 5 a day from one address, 200 a day in all, none once the relay holds 400 MB |
| A feed nobody wrote to | deleted after 90 days |

**What the relay can and cannot see.** It sees ids, blob names (so which months exist), sizes and arrival times (so
when a PC is in use). It keeps no accounts and no addresses; to count new feeds per address it keeps a salted hash for
the day and deletes it the next. It cannot read or forge a blob, cannot swap one for another, and cannot serve an old
month under a new `head` unnoticed (the hash index). It can withhold updates or replay an old `head`; the phone then
shows old numbers with their true age.

## 5. What the PC sends, and when

- Nothing unless the feature is on (a `phone.key` exists), and never from a run on a copy of the data (`--data`), a
  test or a dev tool.
- Every 5 minutes while something changed; when the state changes (not sooner than 60 s after the last upload); a
  heartbeat every 30 minutes when nothing changes; after a failure again in 2 minutes, then every 10.
- Order within one run: month blobs, `names`, then `head` last, so `head` never names a hash that isn't there yet.
- A month that has lost all its days is deleted on the relay and leaves `head.months`.
- Switching off, or making a new link, deletes the whole feed on the relay; if the PC is offline it keeps trying for a
  while, and the relay's 90 days are the backstop.

## 6. What the phone does

- Fetches `head` when it opens, comes back to the front, is pulled down, and every 60 s while visible, with `?if=`.
- Fetches `names` and the months a view needs when their hash in `head` differs from its cached copy; after opening a
  blob it checks the hash, and on a mismatch fetches `head` once more.
- Keeps the opened blobs and K in IndexedDB, so it shows the last numbers offline with their age.
- Stale: with `state` `active`, no new `head` for 15 minutes reads "No update since 2:05 PM"; in any other state, 45.

## Versions

- `v` is in every blob, and the envelope's fourth byte is its own version. Adding a key is not a new version: readers
  ignore what they don't know.
- The page must go on reading every `v` a published exe writes; the exe never writes a `v` the published page can't
  read. So the page is put online before the exe that needs it.
- The relay's path starts with `/v1/`; a different wire format gets `/v2/` beside it.
