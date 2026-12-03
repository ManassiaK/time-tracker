# Changelog

Versions are dates: year.month.day of the release (a second one that day gets .2). The version shows at the bottom
of Settings. Newest first.

## 2026.12.3.4

- Main window: in 7 days, 30 days and All time the layout no longer falls apart. The app list had shrunk to about
  two rows, the Apps/Categories switch was cut off, and the bottom buttons floated up into the middle of the window.
  This was in every earlier version; Today was never affected.

## 2026.12.3.3

- "All time" refreshes much faster as your history grows: past days are added up once and reused, and only today
  is counted on each refresh. With 10 years of data the window's refresh went from about 0.2 s to 0.04 s (Apps)
  and 0.002 s (Categories), so it stays smooth.

## 2026.12.3.2

Nothing new to look at: this one protects your data from mix-ups between versions.

- Settings this version doesn't know about (written by a newer one) are kept instead of being dropped when it saves.
- The data now carries a format number. If a future version ever changes a file format, an older exe started by
  mistake opens the data read-only: "Read-only" shows at the top of the window, a warning appears at start, and
  nothing is recorded, saved, backed up or restored, so your history can't be damaged.
- Under the hood: every data file format is pinned by a test so old files keep reading, there's a second way to
  build the exe if Windows' compiler ever goes away, and the code is split into smaller files for quicker changes.

## 2026.12.3

The first date-numbered version. Earlier builds were numbered informally (the README spoke of v1.3) and their
history wasn't kept.

- Badges: rounds 3 and 4 of new badges, now 822 badges in 269 families (42 secret). What was built, dropped or changed
  is in `docs/BADGE-IDEAS.md`.
- Badge tiers: every tiered badge got a new tier just below its old top and a new, harder top (about two years of regular
  use). The full table is in `docs/badge-tier-changes.md`.
- Badges about window titles (a 404 page, a new tab, a frozen window...) need "Track websites" on and count from this
  version on.
- Progress: the badge grid scrolls itself, so every section can be reached at large window sizes (at 200% the cards
  were taller than Windows allows a window to be, and the last sections were cut off).
- Progress remembers its size. Earned medals have a stronger glow.
- App list: all-time milestones (a ring and "42h / 50h") next to each app.
- Faster game updates: a new day or a change to a recent day no longer replays all your history (a new day went from
  about 190 ms to about 1 ms on 3 years of data).
- Tests: checks that need a bigger screen are skipped, not failed, so `test.bat` passes on any monitor.
