using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>A tray notification to show, and what clicking it opens.</summary>
    public sealed class Notice
    {
        public string Kind;              // limit | break | recap | summary | year | game | milestone | whatsnew | update: says what a click opens
        public string Title, Text;
        public const int MaxText = 250;  // Windows holds 255 characters
        public bool Warning;             // a warning icon instead of info
        public bool Silent;              // no balloon: only what follows it (game: the confetti)
        public Recap Recap;              // recap: the week a click opens
        public int Year;                 // year: the review a click opens
        public List<GameEvent> Events;   // game: the level-ups and badges (the window celebrates them)
    }

    /// <summary>
    /// Which notification is due, as rules: each looks at the data and the clock and returns a <see cref="Notice"/> (marking
    /// it shown) or null. <c>Program.Chores</c> asks every 30 seconds and shows what comes back: at most one at a time, the
    /// first rule in <see cref="NoticeRules"/> wins. A new notification is one rule here (the <c>add-notice</c> skill);
    /// the "already shown" state stays with each rule's data (settings.ini, milestones.tsv).
    /// </summary>
    public sealed partial class Service
    {
        public const double MilestoneEvery = 5 * 60;   // milestones are checked every 5 minutes, not every 30 seconds
        DateTime _lastMilestoneCheck = DateTime.MinValue;

        /// <summary>The rules in order of importance, with a name for the log.</summary>
        KeyValuePair<string, Func<DateTime, Notice>>[] NoticeRules()
        {
            return new[]
            {
                Rule("limit", LimitNotice),
                Rule("break", BreakNotice),
                Rule("recap", RecapNotice),
                Rule("summary", SummaryNotice),
                Rule("year", YearNotice),
                Rule("game", GameNotice),
                Rule("milestone", MilestoneNotice),
                Rule("whatsnew", WhatsNewNotice),
                Rule("update", UpdateNotice),
            };
        }

        static KeyValuePair<string, Func<DateTime, Notice>> Rule(string name, Func<DateTime, Notice> f)
        {
            return new KeyValuePair<string, Func<DateTime, Notice>>(name, f);
        }

        /// <summary>The notifications that can be switched off as a group: "recap" (the week and the year), "milestones" or "game".</summary>
        public void SetNotify(string group, bool on)
        {
            _store.EditSettings(s =>
            {
                switch (group)
                {
                    case "recap": s.NotifyRecap = on; break;
                    case "milestones": s.NotifyMilestones = on; break;
                    case "game": s.NotifyGame = on; break;
                    default: throw new ArgumentException("no notification group " + group);
                }
            });
            _store.Save();
        }

        /// <summary>The notification due now, or null. A rule that throws is logged and skipped.</summary>
        public Notice NextNotice(DateTime now)
        {
            foreach (var r in NoticeRules())
            {
                try
                {
                    Notice n = r.Value(now);
                    if (n != null) return n;
                }
                catch (Exception ex) { Log.Error(r.Key + " notice failed", ex); }
            }
            return null;
        }

        Notice LimitNotice(DateTime now)
        {
            List<LimitStatus> hit = NewlyReachedLimits(now);
            if (hit.Count == 0) return null;
            LimitStatus h = hit[0];
            string more = hit.Count > 1 ? " (+" + (hit.Count - 1) + " more)" : "";
            return new Notice
            {
                Kind = "limit", Title = "Daily limit reached", Warning = true,
                Text = h.Name + ": " + Fmt.Dur(h.UsedSeconds) + " today, limit " + Fmt.Dur(h.LimitSeconds) + more
            };
        }

        Notice BreakNotice(DateTime now)
        {
            double since = DueBreakReminder(now);
            if (since <= 0) return null;
            return new Notice
            {
                Kind = "break", Title = "Time for a break",
                Text = Fmt.Dur(since) + " without a break. A few minutes away from the screen does you good."
            };
        }

        Notice RecapNotice(DateTime now)
        {
            Recap r = DueRecap(now);
            if (r == null) return null;
            MarkRecapShown(now);
            if (!_store.GetSettings().NotifyRecap) return null;
            string top = r.TopApps.Count > 0 ? " Top app: " + r.TopApps[0].Name + "." : "";
            return new Notice
            {
                Kind = "recap", Title = "Your week in review", Recap = r,
                Text = Fmt.Dur(r.Total) + " last week." + (r.PrevLabel.Length > 0 ? " " + Fmt.Delta(r.Total, r.PrevTotal, r.PrevLabel) + "." : "") + top + " Click for details."
            };
        }

        Notice SummaryNotice(DateTime now)
        {
            string sum = DueDaySummary(now);
            if (sum == null) return null;
            MarkDaySummaryShown(now);
            return new Notice { Kind = "summary", Title = "Your day", Text = sum };
        }

        Notice YearNotice(DateTime now)
        {
            int year = DueYearReview(now);
            if (year <= 0) return null;
            MarkYearReviewShown(year);
            if (!_store.GetSettings().NotifyRecap) return null;
            return new Notice
            {
                Kind = "year", Year = year, Title = "Your " + year + " in review is ready",
                Text = "Top apps, games, sites and records of the year. Click to open it."
            };
        }

        Notice GameNotice(DateTime now)
        {
            List<GameEvent> evs = NewGameEvents();
            if (evs.Count == 0) return null;
            // switched off: no balloon, but the window still gets its confetti (that has a switch of its own)
            return new Notice { Kind = "game", Title = evs[0].Title, Events = evs, Text = GameText(evs), Silent = !_store.GetSettings().NotifyGame };
        }

        /// <summary>The notification's text: what the first event is about, the best badge when that came with a level-up,
        /// the names of any others, then the badge's details, as many whole lines as a notification holds.</summary>
        public static string GameText(List<GameEvent> evs)
        {
            string text = evs[0].Text;
            GameEvent badge = evs.Find(e => e.Kind == "badge");
            var lines = new List<string>();
            if (badge != null && badge != evs[0]) { lines.Add(badge.Title); lines.Add(badge.Text); }
            var others = evs.FindAll(e => e != evs[0] && e != badge).ConvertAll(e => e.Name ?? e.Title);
            if (others.Count > 0) lines.Add("Also: " + string.Join(", ", others.ToArray()));
            if (badge != null) lines.AddRange(badge.Details);
            foreach (string line in lines)
            {
                if (text.Length + 1 + line.Length > Notice.MaxText) break;
                text += "\n" + line;
            }
            return text;
        }

        Notice MilestoneNotice(DateTime now)
        {
            if (_lastMilestoneCheck != DateTime.MinValue && (now - _lastMilestoneCheck).TotalSeconds < MilestoneEvery) return null;
            _lastMilestoneCheck = now;
            var ms = NewMilestones();
            if (ms.Count == 0 || !_store.GetSettings().NotifyMilestones) return null;   // off: noted as reached all the same
            return new Notice
            {
                Kind = "milestone", Title = "Milestone reached",
                Text = ms[0].Value + " hours in " + ms[0].Key + (ms.Count > 1 ? " (and " + (ms.Count - 1) + " more)" : "") + "."
            };
        }
    }
}
