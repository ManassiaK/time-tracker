# Going live: the last step of both halves

Everything is built and on `main`, with the relay's address in the exe: Tools has Phone, off until it is set up. No published
version has it yet. **The relay is online** (`https://time-tracker-relay.quiet-harbor-relay.workers.dev`), **and so is the phone's page**
(`site/app/`, https://manassiak.github.io/time-tracker/app/), linked from nowhere. This page is what is left, in order.
**Nothing here is a session's to start**: each part waits for the user's word.

| | What | Who |
|---|---|---|
| 1 | **Done**, 25 December 2026. The relay goes online: `phone/relay/README.md`. Its address is final once an exe has it. | the user |
| 2 | **Done**, the same day: everything right. The relay is tried the way the exe asks (below) | a session |
| 3 | **Done**, 25 December 2026: online, on the user's yes, and tried on the user's phone with made-up numbers (below) | the user's phone |
| 4 | **Done**, the same day: the address and the texts are in the exe (below) | a session, once the user has read the privacy text |
| 5 | The user's own copy and phone (the list below) | the user |
| 6 | The release | a session, on the user's yes for that release |

## 2. Trying the relay

Done on 25 December 2026: the exe's requests, then a made-up feed with `trial.mjs`, its code taken once and refused the second
time, the feed read as the phone reads it and deleted. Again if the relay changes: in `source\`, `.\build.bat`, then from the
top folder:

    .\docs\phone\try-relay.ps1 https://<the relay's address>

The exe's own code asks, under its own name, for a throw-away feed: makes it, reads it, deletes it. Each run, and each
`trial.mjs start`, uses up one of the day's new feeds of this home address (20), deleted or not. It ends with "This relay
takes the exe's requests." When it says that something in between turns the exe away, that is Cloudflare refusing the
`User-Agent`: solve it (another one on both sides, or a domain of its own for the relay) before any exe has the address.

## 3. The page

It moved from `phone/app/` to `site/app/`, and the web page got a policy of its own (its inline script went into
`site/early.js`, its inline styles into `style.css`), because the two share their storage. Agreed on 24 December 2026: besides
this repository's `site/`, nothing that runs script will ever be published under `manassiak.github.io`.

1. After a change to the page: in `phone/` `node tools/version.mjs` and `npm test`; commit, push, and
   `git subtree push --prefix site origin gh-pages`.
2. The user opens https://manassiak.github.io/time-tracker/app/ on the phone: the sample data works, it can be put on the Home
   Screen, and it starts in airplane mode.
3. In `phone/`: `node tools/trial.mjs start https://<the relay>` sends a made-up feed and prints a link that works once, for ten
   minutes; `code` prints another, `news` sends again, `delete` ends it. The user goes through the list below with it.
4. **On an iPhone, which way did it go?** When the app on the Home Screen paired by itself at its first start, both ways stay.
   When it asked for the code, take out what was for that: `manifest-ios.webmanifest` (also in `files.js` and where `app.js` puts
   it in), the `replaceState` with `#p=` in `copyCode`, and their tests. Then `node tools/version.mjs`, and publish again.

The user's list, on the phone (what no test can do):
- Open the link: numbers, four screens, dark and light, the phone's largest text size. Open the same link again: nothing happens.
  With a second phone, or in a private tab: "already used". A code left for eleven minutes: "run out".
- Android: Install, open it from the Home Screen: paired already.
- iPhone: Copy code, Share, Add to Home Screen, open it there: paired by itself, or Paste. Then "Forget the key here" in Safari.
  Copy code a quarter of an hour later: it asks for the PC's code. Restart the phone: the app still shows its numbers.
- Airplane mode, then start it: the last numbers, "Offline". After `news`: Refresh says "Paused · you're away".
- After `delete`: "This PC no longer shares with this phone", with the last numbers. Then "Unpair this phone…".
- Switch `OFF` on in the relay for a minute (its README): "Can't reach the relay".

## 4. The commit

Done on 25 December 2026: the address in `source\src\Phone.cs`, and every text that changes with it: `README.txt` twice, the
welcome, the setup, `CLAUDE.md`, `DEV-PLAN.md` and the docs. `TestDocs` holds `README.txt` to what the page says.

From then on `main` has the phone view in it: the next release, whatever it is for, brings it to everybody.

## 5. By hand, on the user's own copy

No test can do these. Quit Time Tracker, copy the new exe over the old one, start it.

1. Tools > Phone > Set up. After a minute or so: "On", "Last sent …".
2. Show code, scan it, in light and in dark mode. The numbers on the phone's Today are the ones in the window.
3. Scan the same code again: "already used". Show a code and leave it for ten minutes: "run out". Photograph one, hide it on the
   PC, wait a minute, scan the photo: refused.
4. Copy link, opened in the phone's browser, pairs as well.
5. Scan a code with a second device first, then with the phone: the phone is told that the code was already used. After "Disconnect
   phones…" both say that this PC no longer shares; a new code brings back the one that scans it.
6. Pull the network cable for a while: the page says there is a problem, and recovers by itself afterwards.
7. Leave the phone's page open past 4 AM: the new day begins there, too.
8. Turn off: the phone says that this PC no longer shares, and keeps its last numbers. The same with the network cable out: the
   online copy is deleted once the PC is back online.
9. The mouse, the tray and the window stay smooth while it sends the first time (it sends the whole history then).
10. If there is a second PC or Windows account to try on: the data folder copied there has the phone view off; and removing
    the program there with "Also delete my tracked time" says that the online copy is deleted.

## 6. With the release

- `CoreWhatsNew.cs`: "See your time on your phone: Tools > Phone shows a code to scan. It is off until you set it up, and only
  your phone can read what is sent." `CHANGELOG.md` with the details.
- `site\index.html`, on publishing, because it describes the published version:
  - The description and the first paragraph: "… and everything it records stays on your PC" gets ", unless you set up the
    phone view".
  - "Stays on your PC": "Your time is saved as plain text files in your own user folder. There is no account, and nothing is
    uploaded unless you set up the phone view."
  - "Does it use the internet?": "Once a day it reads one small text file from this project's GitHub page to see whether a newer
    version exists. It sends nothing about you or your PC, and you can turn the check off in Settings. If you set up the phone
    view, it also sends an encrypted copy of your totals every few minutes, which only your phone can read. That is off until
    you switch it on, and switching it off deletes the copy."
  - A new "Can I see it on my phone?": "Yes, if you want to. Tools > Phone shows a code; scan it, and your phone's browser
    shows today, your history and your progress. Its page is <a href="app/">here</a>, with sample numbers until you pair it."
- Afterwards: this page and the two PLAN files can go. `PROTOCOL.md` and `reference/` stay.
