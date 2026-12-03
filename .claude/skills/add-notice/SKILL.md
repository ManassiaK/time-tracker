---
name: add-notice
description: Add a tray notification to TimeTracker (a reminder, a weekly or daily message, an alert) - one rule in CoreNotices.cs, its "already shown" state, what a click opens, and tests with a fake clock. Use when a feature should tell the user something without the window open.
---

# Add a notification

Notifications are rules in `src\CoreNotices.cs`. Every 30 seconds `Program.Chores` calls `Service.NextNotice(now)` and
shows what comes back. That is at most one notification: the first rule in `NoticeRules()` that has something wins.
Keep it quiet: notifications are opt-in or rare, and the game never adds any beyond level-ups and badges (memory:
the game stays unobtrusive).

1. **When is it due?** Write it in core as a plain method that takes `now` (never `DateTime.Now`), next to its feature:
   for example `DueBreakReminder(DateTime now)`, returning the data or null. Use the logical day
   (`Tracker.LogicalDay(now, DayStartHour)`; `Today` in Service) so 1 AM still counts as the day before.
2. **Shown once.** Keep the "already shown" state with the rule's data:
   - once a day / week / year: a settings key (the `add-setting` skill), like `last_summary` or `recap_week`;
   - once ever, per thing: a milestone (`_store.AddMilestone("mykind|" + key)`, `HasMilestone`);
   - a cool-down that may reset on restart: a field in Service, like `_lastMilestoneCheck`.
   Mark it shown inside the rule, when it returns a notice.
3. **The rule** in `CoreNotices.cs`:
   ```csharp
   Notice BreakNotice(DateTime now)
   {
       BreakInfo b = DueBreakReminder(now);
       if (b == null) return null;
       MarkBreakReminded(now);
       return new Notice { Kind = "break", Title = "Time for a break", Text = "..." };
   }
   ```
   Add `Rule("break", BreakNotice)` to `NoticeRules()` at the right priority. Limits come first; something that's
   only nice to know goes last. `Warning = true` shows the warning icon. Keep `Text` under 250 characters (it gets cut).
4. **The click.** In `Program.cs`, `_tray.BalloonTipClicked` decides by `_balloonKind`; add your `Kind` there, usually
   `_form.Open("dialog-id")`. Anything the click needs goes on `Notice` (as `Recap` and `Year` do) and is saved in
   `Program.Show`. Something the window should do at once goes in `Show` too (`limit` refreshes it, `game` celebrates).
5. **Tests** in `tests\TestsFeatures.cs` with a fake clock, like `TestYearReviewTiming` and `TestNotices`:
   - not due just before its time, due at it, then not again;
   - its place in the order when other notices are due too (extend `TestNotices`);
   - off when its setting is off.
   Add `Run(TestX);` to `Main`.
6. README: say when it comes and how to turn it off. `.\test.bat`, then commit. The tray itself isn't tested: ask the
   user to check the balloon and its click by hand after the release.
