# The phone view

Tools > Phone shows a code; a phone that scans it can read this PC's totals in its browser. Off until the user sets it up,
one-way, encrypted: the relay in between stores what it can't read. **`docs/phone/PROTOCOL.md` is the contract** with the
phone's page and the relay (`phone/`): change it first, then both sides. Each file's line is in `docs/MAP.md` and `docs/UI.md`.

**The relay's address** is `PhoneLink.Relay` (`Phone.cs`), the same in every published exe. Where it is empty (tests, the
update tool) Tools has no Phone, `PhoneMaySend` is false and nothing is sent.

## How it goes
1. `Program.Chores` asks `Service.PhoneDue` every 30 seconds. It is cheap: no file, no history.
2. When something is due, `Program.PhoneRun` has `Service.PhoneSync` run on a worker, one at a time. In this order: codes
   to take back, a code that waits, old feeds to delete, the months that changed, `names`, the icons (`CorePhoneIcons.cs`;
   looked at once an hour), and `head` last (it names the others' hashes).
3. Each blob is built (`CorePhoneFeed.cs`), hashed, and sealed and sent only when the hash changed. What the relay confirmed is
   noted in `phone.state`.
4. The page (`DialogsPhone.cs`) sends nothing itself. It changes what `Service` wants (`PhonePair`, `PhoneNewCode`, …), calls
   `PhoneLink.Now` for a run at once, and shows `PhoneStatus` and `PhoneCodeNow` twice a second.
5. Removing the program together with the data asks the relay to delete the feed (`Installer.DeleteOnline`).

## Rules and traps
- **Never in the log, an exception's text or a test's output**: the key K, the token W, a code, an id, a link, a blob. A blob's
  name and an HTTP status are fine.
- **No test, tool or `--data` run goes online**, and no session pairs the user's own data. Tests put a fake behind
  `PhoneLink.Send`; only `TestPhoneHttp` uses the real `Http`, on 127.0.0.1. `uitests.exe` empties `PhoneLink.Relay` first thing.
- **The same data must give the same bytes**, on any PC and culture: otherwise everything is uploaded every five minutes.
- **What is sent and what never is** stands on the page (`Service.PhoneGets`, `PhoneKeeps`, `PhoneRelaySees`) and in
  `README.txt` word for word. Send something new only with PROTOCOL.md, section 3, and those texts changed first.
- The key can change while the relay is being asked (Disconnect, Turn off): what a run learns counts only while its key is
  still the one (`PhoneNote`). The lock is never held during a request.
- `phone.key` and `phone.state` are in no backup, copy or restore, on purpose (`docs/DATA.md`): a restore must not bring back
  a link that was cut, and two PCs must never write one feed.
- A code is taken back from the relay when it is hidden, replaced, or its page or window closes. A new kind of "gone" has to
  call `PhoneForgetCode` as well.
- An answer without the relay's own header (a hotel's login page, a proxy) is no answer (`PhoneReply.FromRelay`).
- A change to a game rule, a quest's or badge's text or `Fmt` changes the shared fixtures: `docs/TESTS.md`.
- A published exe can't be called back. The page must go on reading every version a published exe writes, and the relay's
  address in it is final.

## The phone's page (`site/app/`) and the relay (`phone/relay/`)
Plain HTML, CSS and JS modules, served as they lie in `site/app/`: no library, no build step. `app.js` (what is on show, pairing,
installing), `feed.js` (asking, checking, keeping), `crypto.js`, `model.js` (numbers and sentences, no DOM: held to the PC's own
answers in `fixtures/expected.json`), `screens.js` and `views.js` (what they look like), `early.js` (the look, before anything is
drawn), `sw.js` (keeps the page on the phone). The relay is `relay/worker.js`; how it is deployed: `relay/README.md`.

- **After any change in `site/app/`: `node tools/version.mjs`** (in `phone/`). It writes the files' version into `sw.js`; without
  it no phone would get the change, and a test says so. A new file goes into `files.js`.
- A new version waits until the user taps Update in the sheet, or until the page was closed. A phone that has the page open runs
  the old one: the relay's answers and the feed must stay readable for it. It goes online with every push of `site\` to `gh-pages`.
- Old phones: iOS 16.4, Chrome 80, Firefox 113. `page.test.mjs` fails on what they lack (`replaceAll`, `:has()`, `inset`, …).
- Names from the feed go onto the page as text only. The policy in `index.html` allows no other script, address or markup.
- Icons are drawn on a canvas (`pictures` in `app.js`): so they need no image address, which the policy would have to allow, and
  don't flicker when a screen is drawn again. What has none shows its first letter.
- The key is kept as a `CryptoKey` that can't be taken out. The one exception is a Safari tab on an iPhone, whose Home Screen app
  has a storage of its own: it keeps the key for ten minutes after "Copy code", a day at most (`hand` in `feed.js`).
- Tests and pictures: `docs/TESTS.md`.
