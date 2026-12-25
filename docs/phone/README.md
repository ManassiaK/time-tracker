# Time Tracker on your phone: the plan

The idea: check from the phone how much time went where on the PC. This folder is the plan for it, written to be
handed to Claude Code. **Being built**: both halves are done and invisible (no exe has the relay's address yet, and the phone's page is in `phone/`
and not online; the relay is). How it fits together: `docs/PHONE.md`. What is left: `GO-LIVE.md`.

| File | For |
|---|---|
| `README.md` | This page: what, why this way, what was checked, how the work moves, what is the user's to decide. |
| `PROTOCOL.md` | The contract between the PC and the phone: keys, the pairing code, the envelope, the feed, the relay. Both plans cite it, and it wins where anything else differs. |
| `PLAN-COMPANION.md` | **Plan 1**: the phone's web app and the relay. |
| `PLAN-DESKTOP.md` | **Plan 2**: what Time Tracker itself has to learn. |
| `GO-LIVE.md`, `go-live-page.patch`, `go-live.patch`, `try-relay.ps1` | The last step: the relay online and tried, the page online and tried, the address and the texts into the exe, the user's own checks. |
| `mockups/` | The phone's screens and the PC's page as pictures, and `prototype.html` to tap through. Their numbers are illustrations until the fixtures exist. |
| `reference/` | The encryption on both sides, as it was run against each other, with shared test vectors. |

![The phone's screens](mockups/board-dark.png)

## How it works

![PC, relay, phone](mockups/how-it-works.png)

- A feature of Time Tracker, **off unless the user sets it up**. While on, the exe sends an encrypted copy of its
  totals every few minutes: today and the state in one small piece, each past month as its own piece, sent again only
  when it changed.
- The copy sits on a **relay**: a small service on Cloudflare's free plan that stores what it cannot read.
- The phone opens a **web page** (added to the Home Screen it looks and starts like an app), fetches the copy and
  unlocks it there. It only reads the copy and cannot change it. No account anywhere. It needs iOS or iPadOS 16.4,
  Chrome 80 or Firefox 113, or newer.
- The key is made on the PC and **never travels in a link or a QR code**. To pair a phone, the PC shows a **one-time
  code** as a QR code: it works once, for ten minutes. For that long the key waits on the relay, sealed with the
  code; the phone that scans the code fetches the sealed key and opens it. The relay hands it out once, and a used
  code cannot be put back. A code left in a screenshot or a browser's history is of no use to anyone but whoever
  runs the relay (below), so a picture of it is still not for sharing. If someone else uses a code first, the real
  phone says so and tells the user to choose "Disconnect phones…" on the PC, which makes a new key.

![The PC's page](mockups/pc-phone-page-on.png)

## Why this way

The phone can't reach the PC directly in any way that works away from home, and the PC is often off when the phone
asks. So a copy has to live somewhere that is always on. Everything else follows from wanting that somewhere to know
nothing.

| Considered | Verdict |
|---|---|
| **The exe uploads an encrypted copy to a tiny relay; a web app reads it** | **Chosen.** Works anywhere, works while the PC is off, friends get it too, costs nothing, and the service holds only ciphertext. |
| A Claude artifact that reads `summary.tsv` through the Claude desktop app | The quick alternative: no relay, and the exe stays offline. But it updates only while the Claude app runs on the PC, the file is written three times a day, friends can't use it, and it lives inside Claude's app. Worth it only as a stop-gap. |
| The PC as a small server on the home network | Works only at home and only while the PC is on; needs a firewall prompt and admin rights for the port; no HTTPS, so no installable app. |
| The user's own cloud drive (OneDrive, Google Drive) | A sign-in flow and an API key inside a public exe, per provider. Much more code than the relay, for the same result. |
| A private GitHub gist per user | Every friend would need a GitHub token; rate limits; plaintext unless encrypted anyway. |
| A daily digest by Discord, Telegram or mail | Not "check my data": no history, no drilling down, and a third party reads it. |
| Store apps for iOS and Android | A developer account (a yearly fee at Apple), two codebases, review. A web app does all of this. |
| An account and a real backend | Everything this app has avoided: sign-up, passwords, readable data on a server. |

Decided along the way:
- **One way.** The phone shows; it does not pause, edit or set limits. A phone that could write would need the PC to
  trust it, and the feed to merge.
- **Totals, not traces.** Time per app, website (by name or domain), category and hour; limits; level, streak,
  quests, newest badges. With them: what the PC is doing right now (the app in front, away or paused, when a timed
  pause ends), the first and last tracked moment of each day, and how long the PC was on. Never window titles,
  document and project names, file paths, an app's stored key (the exe's file name with its ending, for some with a
  folder in front), the Windows user name, the PC's name, counts of keys, clicks or mouse travel, the
  minute-by-minute timeline or rule texts. A website is named only when it is a well-known site or its name looks
  exactly like a domain (an allow-list of endings); every other name (one guessed from a tab's title, or a file's
  name) is counted under "Other sites". Both lists are in full in `PROTOCOL.md`, section 3.
- **The PC's rows, the PC's rules.** The copy carries the rows the usage files hold, at their precision (thousandths
  of a second). The phone adds them up and rounds once at the end, as the PC does. Its rules are the PC's own, ported
  and tested against the PC's own answers (`phone/fixtures/expected.json`).
- **The key is not in a backup.** It lives in a file the backups skip: restoring an old backup or moving to a new PC
  never switches uploading on, and never brings back a link that was revoked. The file is also tied to this PC and
  Windows account, so a copied data folder carries no working link.

## What it changes about the app's promise

Today the app says "everything it records stays on this PC" and goes online for the update check alone.
`DEV-PLAN.md` lists cloud sync under "decided, don't propose again". This feature reverses that on purpose and
narrowly: **off by default, one way, encrypted so that only the phone can read it, switched off with one click that
also deletes the online copy.** Every sentence that says otherwise is listed in `PLAN-DESKTOP.md`, step 7, and changes
in the commit that ships the feature. For someone who never switches it on, nothing changes: no request, no file.

Said honestly, for the privacy text:
- The relay sees *that* a PC sends and when (so when the PC is in use, and when its state changed), which months
  exist, how big the pieces are, and the network addresses of the PC at every upload and of the phone at every read
  (so roughly where each is, and when the phone's owner looks). Never what is in the pieces. It cannot change or forge
  one; it can hold updates back or hand out an old one again, which looks like a PC that is switched off.
- The relay keeps no accounts. To count new PCs and codes per address it keeps a scrambled form of the address for a
  day; whoever runs the relay could undo that. Cloudflare keeps deleted rows restorable for some days (7 on the free
  plan when this was written): a deleted online copy is gone for good only after those.
- For ten minutes, and in Cloudflare's restore history for some days more, the relay holds the key sealed with a
  pairing code. A code that leaks later (a history, a screenshot) is useless to everyone except whoever runs the
  relay, who could have kept the sealed key.
- An app goes by the name the PC shows. For a program that nothing names better, that is its exe's name without the
  ending, its folder's name, or the title its window had when it was first seen.
- Websites go by name or by domain: every domain the PC read from an address bar, well known or not, with its time,
  never the page. Where the PC cannot read the address, the name is guessed from the tab's title; a title written
  exactly like a domain is sent as one, and a page can choose its title.
- Whoever scans a code while it is good has a paired phone, and reads the copy until "Disconnect phones…" on the PC
  makes a new key; every phone then needs a new code. The code is shown only on request and hides itself after two
  minutes.
- The page's code comes from GitHub Pages. Whoever can publish there could publish a page that leaks keys. That is
  true of every web app that decrypts in the browser; the source is public. A changed page reaches installed apps by
  itself, usually within a day.
- Whoever runs the relay for friends holds their encrypted copies and sees their upload times and network addresses.
- The relay's limits bound what it stores, not whether it works: from one home internet line its daily allowances
  can be used up, and then nobody can pair, or no new PC can start, until the next day or until whoever runs it acts.

## What was checked, and what wasn't

Checked, in this repository's own terms:
- **The encryption works across the two worlds.** The envelope and the pairing code in `reference/` were run both
  ways: C# 5 with only the assemblies the app already uses (on Mono) against WebCrypto in Node 22. Same derived keys,
  same bytes, gzip from each side opened by the other, tampering and a wrong name refused, a pairing code that opens
  its own blob and nothing else. `node reference/envelope.mjs` repeats it.
- **The size is no problem at first.** Measured with the stress test's "heavy use" generator and the writer of step 2: the
  biggest month of hours and websites is 24 KB sealed, a year about 280 KB, a routine update one piece of 2.5 KB. The
  relay takes 64 KB a piece and 2 MB a PC: about seven years of such heavy use, more of an everyday one.
- **The pairing link fits a small QR code**: 70 characters, version 5 at level M, 37 x 37 modules.
- **A key in a link would outlive its use.** Tried in Chromium: a page that removed `#k=…` from its address with
  `history.replaceState` still left the whole link in the browser's History file. Hence the one-time code.
- **The core of the app builds and its tests run on Linux**, on Mono with `mcs` called directly: `2 FAILED, 2532
  passed`, the two being Steam path tests that fail there for reasons of their own. `source/build.sh` does not run in
  a cloud container, and a fresh one has no Mono (`apt-get update && apt-get install -y --no-install-recommends
  mono-mcs` first); the compile lines are in `PLAN-DESKTOP.md`. So the PC side's core work can be done in a cloud
  session; the window parts need the PC.
- The code facts the plans lean on were read in the source: how background chores run and stay offline on a data copy
  (`Program.Chores`, `_online`), what backups copy (`UsageStore.IsDataFile`), how past-day changes can be
  noticed (`Epoch`, `EarliestChangeSince`), the comparison rule (`GetComparison`, `UpTo`), the page-file test
  (`TestDocs`), where an app's and a website's name come from (`AppNames.KeyFor`, `Extract.SiteOf`,
  `Sites.KnownName`).

The plan was then read by six independent reviewers, each against the code and with experiments of their own. They
returned 87 findings; what follows from them is in these files. The ones that changed the design: a one-time pairing
code instead of the key in the link; apps under scrambled ids instead of their exe names; website names only where
the name is a well-known site or exactly a domain; the typing quest without its numbers; a tombstone on the relay
for a deleted feed, so that nobody else can take its place; the key file tied to the Windows account; the app's
folder outside `site/` until go-live. A second reading found 65 more. From those: app ids keyed from the PC's write
token, which no phone has; a used code that cannot be put back; a tombstone kept for good; phone keys that cannot
seal; an allow-list for website names.

Not checked, and marked so in the plans:
- **On an iPhone, a Home Screen app has its own storage** (documented), so pairing in Safari does not pair the
  installed app. The plan always builds the sure way (the Safari tab makes a one-time code of its own: "Copy code"
  there, "Paste" in the installed app) and names one trick to try on a real iPhone that might spare the paste.
  Nobody's documentation settles that one. A pairing left in a Safari tab can vanish after about a week without a
  visit (WebKit's rule for storage written by script); only the Home Screen app keeps it.
- Cloudflare's free limits are from its documentation in December 2026 (Workers 100,000 requests a day; D1 5 million
  rows read and 100,000 written a day, 500 MB a database). By them the relay carries roughly 200 PCs in normal use.
  Some of its pages, and WebKit's, were read only as search extracts, and what the plans say about its dashboard has
  to be checked against the dashboard on the day. Whether sign-up needs a card was not checked.
- The C# side of the encryption has run on Mono only. Windows' own .NET Framework runs it for the first time in CI.
- No phone has scanned anything yet, and nothing has been deployed.
- Much of the research for this plan was cut short by a usage limit; the gaps were filled by hand and are the items
  above.

## Order of work

First this folder goes to `main` (decision 8). Then:

1. `PLAN-DESKTOP.md` steps 0, 1, 5 and 2, in that order (room, crypto, the QR encoder, then the feed and the tool
   that writes the shared fixtures, QR fixtures among them). One cloud session.
2. `PLAN-COMPANION.md` steps 0-6 (relay, reader, screens, installable, end to end) and `PLAN-DESKTOP.md` step 3
   (sync logic), in either order or side by side. Cloud session.
3. The relay is deployed, once: by the user, or by a cloud session if the user gives it a Cloudflare API token
   through the credential form and allows `api.cloudflare.com`. Its public name is chosen before that (decision 2);
   its address then goes into the page. The exe gets it in item 5.
4. `PLAN-DESKTOP.md` steps 4, 6 and 8 on the PC (going online, the page, uninstall), and step 7's texts prepared.
   Sessions test on `--data` copies, with a fake relay and a local listener, never on the real data.
5. Go-live, each part with the user's yes: the phone's app moves to `site/app/` and goes on `gh-pages`, and the
   user tries it on their phone with a made-up feed (`PLAN-COMPANION.md`, step 7). Then `PLAN-DESKTOP.md`, step 9:
   its item 1 puts the relay's address into the exe, in one commit with step 7's texts and the update tool's host;
   `build.bat`, nothing published; the user copies that exe over their own, pairs their phone and does the "By
   hand" lists; only then the `release` skill, then the public wording.

## How the work moves

- Until it is merged, this folder is only on the branch `claude/stoic-carson-le2cd3`: the user merges it into `main`,
  or asks a session to open a pull request. Sessions start from `main`.
- A cloud session works on the branch its session gives it and pushes there. The first one adds `claude/**` beside
  `main` to the push triggers in `.github/workflows/tests.yml` (decision 8), so that every push gets CI. A cloud
  session says in its commits that `test.bat` did not run, and it never pushes `main`, `gh-pages` or a tag.
- Merging a cloud branch into `main` is the user's call: a pull request they ask for, or a PC session that pulls the
  branch, runs `.\test.bat` and pushes `main` as `CLAUDE.md` says. PC sessions work as `CLAUDE.md` says.
- `main` stays releasable throughout: while `PhoneLink.Relay` is empty the feature is invisible (its row is left out
  of the Tools menu), so an unrelated release can ship in between.
- Nothing appears under `site/` before go-live, because every routine `git subtree push` publishes all of it. Until
  then the phone's app lives in `phone/app/`.

## For the user to decide

1. **Is the reversal fine?** An opt-in upload, encrypted, off by default, in an app that so far never uploaded.
2. **A Cloudflare account** (free) to run the relay, about ten minutes once, and **the relay's public name**: the
   account's workers.dev subdomain and the Worker's name are in every published exe, so they are final. Or the
   stop-gap in the table above, if the exe should stay offline for now.
3. **Friends too?** Recommended yes: it is the same exe, off by default. The relay's caps bound what it stores, not
   whether it can be reached: anyone can use up the free plan's 100,000 requests a day from outside (every request
   counts, also a refused one), and then every PC shows "problem" and every phone its last numbers until midnight
   UTC. The relay's own caps are cheaper still to use up, from one home internet line: the day's codes (nobody can
   pair), the day's new PCs, the 500 places, the day's writes. The cure is the operator's: raise a number, close
   the relay to new PCs and delete a burst's feeds, a custom domain with a rate-limit rule in front, or the paid
   plan. And whoever runs it for friends holds, for the ten minutes of a pairing, their key sealed with the code
   on their screen: a friend's screenshot of a code should not reach the operator.
4. **iPhone or Android?** Both are planned. The iPhone needs one extra pairing step and keeps its pairing only as a
   Home Screen app.
5. **Where it lives on the PC**: Tools > Phone (recommended), or a button on Settings > Data.
6. **Website names**: known sites and domains only (planned), or no websites at all? "Known sites and domains"
   means every domain the PC read from an address bar, well known or not (a bank, a clinic), with its time per day.
7. **Besides this repository's `site/`, nothing that runs script is published under `manassiak.github.io`.** The
   phone keeps its keys in that host's browser storage, which every page published there shares. The landing page
   is there already, so at go-live `site/index.html` gets a policy of its own and its inline script moves to
   `page.js`. Accept that as a standing rule (it goes into `CLAUDE.md` at go-live), or give the app a host of its
   own (after the first release such a move needs the old address to forward: `PROTOCOL.md`, Versions).
8. **Merge this plan into `main`**, and let `claude/**` branches run CI, so cloud sessions can start from `main` and
   get the Windows run without a pull request.

## Sources

- Cloudflare: developers.cloudflare.com/workers/platform/limits, /d1/platform/limits, /d1/platform/pricing, and the
  changelog entry of 2026-09-01 (D1 free limits enforced); /workers/configuration/routing/workers-dev (the relay's
  public name); /d1/reference/time-travel (deleted rows stay restorable).
- iOS storage: bugs.webkit.org/show_bug.cgi?id=181849; webkit.org's WWDC23 post (cookies copied into a web app at
  install; on iOS reported from 17.2, not documented); webkit.org/blog/10218 and webkit.org/tracking-prevention
  (storage written by script goes after seven days unused, except in a Home Screen app).
- `BarcodeDetector` is not in Safari: caniuse.com/mdn-api_barcodedetector. The oldest browsers the page runs on:
  caniuse.com/mdn-api_decompressionstream.
- HKDF: RFC 5869. AES-GCM missing from .NET Framework: learn.microsoft.com/dotnet/api/system.security.cryptography.aesgcm.
- Prior art for "encrypted blob, key in the link's fragment, dumb storage": Excalidraw's shared rooms, Firefox Send
  (and why it closed: open anonymous storage gets abused, hence the caps), PrivateBin, Bitwarden Send. This plan
  differs in one point: its link carries a one-time code, not the key.
