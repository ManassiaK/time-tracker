# Going live: the PC's last step

Everything the PC needs is built and on `main`, and invisible: `PhoneLink.Relay` is empty, so Tools has no Phone and nothing
is sent. This page is what is left, in order. `PLAN-COMPANION.md`, step 7, has the phone's and the relay's side of it.
**Nothing here is a session's to start**: each part waits for the user's word.

| | What | Who |
|---|---|---|
| 1 | The relay goes online: `phone/relay/README.md`, about ten minutes, once. Its address is final. | the user |
| 2 | The relay is tried the way the exe asks (below) | a session |
| 3 | The phone's page goes online with that address, and is tried with made-up numbers (`PLAN-COMPANION.md`, step 7, items 1 to 4) | a session, on the user's yes; the user's phone |
| 4 | The address and the texts go into the exe, in one commit (below) | a session, once the user has read the privacy text |
| 5 | The user's own copy and phone (the list below) | the user |
| 6 | The release | a session, on the user's yes for that release |

## 2. Trying the relay

Before the address is in anything. In `source\`, `.\build.bat`, then from the top folder:

    .\docs\phone\try-relay.ps1 https://<the relay's address>

The exe's own code asks, under its own name, for a throw-away feed: makes it, reads it, deletes it. It ends with "This relay
takes the exe's requests." When it says that something in between turns the exe away, that is Cloudflare refusing the
`User-Agent`: solve it (another one on both sides, or a domain of its own for the relay) before any exe has the address.

## 4. The commit

`go-live.patch` has every text that changes with the address: `README.txt` twice, the welcome, the setup, `CLAUDE.md`,
`DEV-PLAN.md` and the docs. It was tried on 24 December 2026 with a made-up address: all tests passed, `tools.bat update`
too, and only the pictures of the welcome and the setup's first page changed.

1. The user has read the privacy text: "ON YOUR PHONE" and "WHAT IT RECORDS, AND YOUR PRIVACY" as the patch has them.
2. `git apply --3way docs/phone/go-live.patch`, then in `source\src\Phone.cs` the real address for `https://RELAY-ADDRESS`:
   `https://`, the host in small letters, no slash after it (a test checks that).
3. If the relay isn't on `workers.dev`: its host into the "still has a real name" check of `source\tools\update.cs`.
4. In the same commit: delete `go-live.patch` (from then on `TestDocs` holds `README.txt` itself to what the page says),
   and in `PROTOCOL.md` the last sentence of "Status" (no exe has an address yet).
5. `.\test.bat`, look at `dlg-welcome` and `setup-install`, `look accept dlg-welcome,setup-install`,
   `.\tools\tools.bat update` and `.\tools\tools.bat update <last tag>`. Commit, push, `.\build.bat`. **Publish nothing.**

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
