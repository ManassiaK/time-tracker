# Time Tracker on your phone: the plan

The idea: check from the phone how much time went where on the PC. This folder is the plan for it, written to be
handed to Claude Code. **Nothing here is built yet**, and nothing in the app has changed.

| File | For |
|---|---|
| `README.md` | This page: what, why this way, what was checked, what is the user's to decide. |
| `PROTOCOL.md` | The contract between the PC and the phone: keys, the envelope, the feed, the relay. Both plans cite it. |
| `PLAN-COMPANION.md` | **Plan 1**: the phone's web app and the relay. |
| `PLAN-DESKTOP.md` | **Plan 2**: what Time Tracker itself has to learn. |
| `mockups/` | The phone's screens and the PC's page as pictures, and `prototype.html` to tap through. |
| `reference/` | The encryption on both sides, as it was run against each other, with shared test vectors. |

![The phone's screens](mockups/board-dark.png)

## How it works

![PC, relay, phone](mockups/how-it-works.png)

- A switch in Time Tracker, **off unless the user turns it on**. While on, the exe sends an encrypted copy of its
  totals every few minutes: today and the state in one small piece, each past month as its own piece, sent again only
  when it changed.
- The copy sits on a **relay**: a few dozen lines on Cloudflare's free plan that store what they cannot read.
- The phone opens a **web page** (added to the Home Screen it looks and starts like an app), fetches the copy and
  unlocks it there. It only reads. No account anywhere.
- The key is made on the PC and reaches the phone once, in a QR code scanned off the PC's screen.

![The PC's page](mockups/pc-phone-page-on.png)

## Why this way

The phone can't reach the PC directly in any way that works away from home, and the PC is often off when the phone
asks. So a copy has to live somewhere that is always on. Everything else follows from wanting that somewhere to know
nothing.

| Considered | Verdict |
|---|---|
| **The exe uploads an encrypted copy to a tiny relay; a web app reads it** | **Chosen.** Works anywhere, works while the PC is off, friends get it too, costs nothing, and the service holds only ciphertext. |
| A Claude artifact that reads `summary.tsv` through the Claude desktop app (as Side Quests does) | The quick alternative: no relay, and the exe stays offline. But it updates only while the Claude app runs on the PC, the file is written three times a day, friends can't use it, and it lives inside Claude's app. Worth it only as a stop-gap. |
| The PC as a small server on the home network | Works only at home and only while the PC is on; needs a firewall prompt and admin rights for the port; no HTTPS, so no installable app. |
| The user's own cloud drive (OneDrive, Google Drive) | A sign-in flow and an API key inside a public exe, per provider. Much more code than the relay, for the same result. |
| A private GitHub gist per user | Every friend would need a GitHub token; rate limits; plaintext unless encrypted anyway. |
| A daily digest by Discord, Telegram or mail | Not "check my data": no history, no drilling down, and a third party reads it. |
| Store apps for iOS and Android | A developer account (a yearly fee at Apple), two codebases, review. A web app does all of this. |
| An account and a real backend | Everything this app has avoided: sign-up, passwords, readable data on a server. |

Decided along the way:
- **One way.** The phone shows; it does not pause, edit or set limits. A phone that could write would need the PC to
  trust it, and the feed to merge.
- **Totals, not traces.** Time per app, website, category and hour, limits, level, streak, quests, newest badges.
  Never window titles, documents, file paths, key and mouse numbers or the minute-by-minute timeline.
- **The same numbers as the PC.** The phone ports the PC's own rules and is tested against the PC's own answers
  (`fixtures/expected.json`), so "6h 57m" is "6h 57m" on both.
- **The key is not in a backup.** It lives in a file the backups skip: restoring an old backup or moving to a new PC
  never switches uploading on, and never brings back a link that was revoked.

## What it changes about the app's promise

Today the app says "everything it records stays on this PC" and goes online for the update check alone.
`DEV-PLAN.md` lists cloud sync under "decided, don't propose again". This feature reverses that on purpose and
narrowly: **off by default, one way, encrypted so that only the phone can read it, switched off with one click that
also deletes the online copy.** Every sentence that says otherwise is listed in `PLAN-DESKTOP.md`, step 7, and changes
in the commit that ships the feature. For someone who never switches it on, nothing changes: no request, no file.

Said honestly, for the privacy text:
- The relay sees *that* a PC sends and when, and how big the pieces are. Never what is in them.
- Anyone who gets the pairing link can read the copy until "New link" is pressed on the PC. The code is shown only on
  request and hides itself.
- The page's code comes from GitHub Pages. Whoever can publish there could publish a page that leaks keys. That is
  true of every web app that decrypts in the browser; the source is public, and the installed app keeps the version it
  has until it is updated.
- Whoever runs the relay for friends holds their encrypted copies and sees their upload times.

## What was checked, and what wasn't

Checked, in this repository's own terms:
- **The encryption works across the two worlds.** The envelope in `reference/` was run both ways: C# 5 with only the
  assemblies the app already uses (on Mono) against WebCrypto in Node 22. Same derived keys, same bytes, gzip from
  each side opened by the other, tampering and a wrong name refused. `node reference/envelope.mjs` repeats it.
- **The size is no problem.** Measured with the stress test's "heavy use" generator: a month of hours and websites is
  about 14 KB sealed, a year about 170 KB, a routine update one piece of 1-2 KB.
- **The pairing link fits a small QR code**: 91 characters, version 6 at level M, 41 x 41 modules.
- **The core of the app builds and its tests run on Linux** (Mono: 2,532 pass, two Steam path tests fail there for
  reasons of their own). So the PC side's core work can be done in a cloud session; the window parts need the PC.
- The code facts the plans lean on were read in the source: how background chores run and stay offline on a data copy
  (`Program.Chores`, `_checkUpdates`), what backups copy (`UsageStore.IsDataFile`), how past-day changes can be
  noticed (`Epoch`, `EarliestChangeSince`), the comparison rule (`GetComparison`, `UpTo`), the page-file test
  (`TestDocs`).

Not checked, and marked so in the plans:
- **On an iPhone, a Home Screen app has its own storage** (documented), so pairing in Safari does not pair the
  installed app. The plan always builds a sure way (copy the link once, paste it in the installed app) and names two
  tricks to try on a real iPhone that might spare the paste. Nobody's documentation settles those.
- Cloudflare's free limits are from its documentation in December 2026 (Workers 100,000 requests a day; D1 5 million
  rows read and 100,000 written a day, 500 MB a database). Whether sign-up needs a card was not checked.
- No phone has scanned anything yet, and nothing has been deployed.
- Much of the research for this plan was cut short by a usage limit; the gaps were filled by hand and are the items
  above.

## Order of work

1. `PLAN-DESKTOP.md` steps 1-2 (crypto, the feed, and the tool that writes the shared fixtures). Cloud session.
2. `PLAN-COMPANION.md` steps 0-6 (relay, reader, screens, installable, end to end) and `PLAN-DESKTOP.md` steps 3 and 5
   (sync logic, QR encoder), in either order or side by side. Cloud session.
3. The user deploys the relay, once.
4. `PLAN-DESKTOP.md` steps 4, 6, 7, 8 on the PC (going online, the page, the texts, uninstall), then both halves
   against each other with real data.
5. The page goes on `gh-pages`, then the release with the feature, then the public wording. Each with the user's yes.

A session in the cloud pushes to its own branch; `main`, `gh-pages` and release tags stay the user's call.

## For the user to decide

1. **Is the reversal fine?** An opt-in upload, encrypted, off by default, in an app that so far never uploaded.
2. **A Cloudflare account** (free) to run the relay, about ten minutes once. Or the stop-gap in the table above, if
   the exe should stay offline for now.
3. **Friends too?** Recommended yes: it is the same exe, off by default, and the relay has caps.
4. **iPhone or Android?** Both are planned; the iPhone needs the extra pairing step.
5. **Where it lives on the PC**: Tools > Phone (recommended), or a button on Settings > Data.
6. **Website names are part of the copy**, exactly as the PC lists them. Fine, or leave websites out?

## Sources

- Cloudflare: developers.cloudflare.com/workers/platform/limits, /d1/platform/limits, /d1/platform/pricing, and the
  changelog entry of 2026-09-01 (D1 free limits enforced).
- iOS storage: bugs.webkit.org/show_bug.cgi?id=181849; WebKit's Safari 17.2 notes (cookies copied at install).
- `BarcodeDetector` is not in Safari: caniuse.com/mdn-api_barcodedetector.
- HKDF: RFC 5869. AES-GCM missing from .NET Framework: learn.microsoft.com/dotnet/api/system.security.cryptography.aesgcm.
- Prior art for "encrypted blob, key in the link's fragment, dumb storage": Excalidraw's shared rooms, Firefox Send
  (and why it closed: open anonymous storage gets abused, hence the caps), PrivateBin, Bitwarden Send.
