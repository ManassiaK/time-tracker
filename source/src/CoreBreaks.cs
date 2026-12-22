using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>Time with nothing tracked between two stretches of use: away, locked, asleep or paused.
    /// Seconds since the day's midnight, like <see cref="Segment"/>.</summary>
    public sealed class Break
    {
        public double Start, End;
        public double Length { get { return End - Start; } }
        /// <summary>Two hours or more: time away (out, asleep, PC off), not a break. It ends a stretch, and is listed,
        /// but stays out of the break count and the break time.</summary>
        public bool Long { get { return Length >= Service.LongBreak; } }
    }

    /// <summary>One day's breaks, read from its timeline (no data of its own: works on every day with a timeline).</summary>
    public sealed class BreakDay
    {
        public string Day;
        public double First, Last;       // first and last activity
        public double LongestStretch;    // the longest time between two breaks (short gaps inside count as use)

        public readonly List<Break> Breaks = new List<Break>();   // every gap, long ones too
        /// <summary>The breaks that count: not the long gaps.</summary>
        public int Count { get { int n = 0; foreach (Break b in Breaks) if (!b.Long) n++; return n; } }
        public double BreakTime { get { double s = 0; foreach (Break b in Breaks) if (!b.Long) s += b.Length; return s; } }
        public double Longest { get { double m = 0; foreach (Break b in Breaks) if (!b.Long) m = Math.Max(m, b.Length); return m; } }
    }

    /// <summary>Insights > Breaks: today in detail and the days before it.</summary>
    public sealed class BreakInfo
    {
        public BreakDay Today;           // null when nothing is tracked today
        public double SinceBreak;        // how long you have gone without a break, now (0 when away)
        public readonly List<BreakDay> Days = new List<BreakDay>();   // newest first, today included, only days with use

        /// <summary>The line at the top of Insights > Breaks: "2 breaks today (30m), and 1 longer time away. Longest stretch
        /// 2h 00m; without a break now for 1h 01m." Only a gap of two hours or more is called "away".</summary>
        public string Facts()
        {
            if (Today == null) return "Nothing tracked yet today.";
            int n = Today.Count;
            int longer = Today.Breaks.Count - n;
            string s = n == 0 ? "No breaks yet today" : (n == 1 ? "1 break" : n + " breaks") + " today (" + Fmt.Dur(Today.BreakTime) + ")";
            if (longer > 0) s += (n == 0 ? ", but " : ", and ") + (longer == 1 ? "1 longer time away" : longer + " longer times away");
            s += ". Longest stretch " + Fmt.Dur(Today.LongestStretch);
            if (SinceBreak >= 60) s += "; without a break now for " + Fmt.Dur(SinceBreak);
            return s + ".";
        }
    }

    public sealed partial class Service
    {
        /// <summary>The shortest gap that counts as a break. The pause-when-away time comes on top of a gap, since
        /// tracking stops only after it: with the default 5 minutes, a gap of 3 means about 8 minutes away.</summary>
        public const double BreakGap = 3 * 60;
        /// <summary>A gap this long or longer is time away, not a break (<see cref="Break.Long"/>).</summary>
        public const double LongBreak = 2 * 3600;

        /// <summary>The breaks of one day from its segments (in any order).</summary>
        public static BreakDay BreaksOf(string day, List<Segment> segments)
        {
            var bd = new BreakDay { Day = day };
            if (segments.Count == 0) return bd;
            var segs = new List<Segment>(segments);
            segs.Sort((a, b) => a.Start.CompareTo(b.Start));
            double from = segs[0].Start, end = segs[0].End;
            bd.First = from;
            for (int i = 1; i < segs.Count; i++)
            {
                Segment g = segs[i];
                if (g.Start - end >= BreakGap)
                {
                    bd.Breaks.Add(new Break { Start = end, End = g.Start });
                    bd.LongestStretch = Math.Max(bd.LongestStretch, end - from);
                    from = g.Start;
                }
                end = Math.Max(end, g.End);
            }
            bd.LongestStretch = Math.Max(bd.LongestStretch, end - from);
            bd.Last = end;
            return bd;
        }

        /// <summary>The gap in a day's timeline at a moment (seconds since midnight, like a segment): from the end of the
        /// use before it to the start of the use after it. Null on a stretch of use, before the first or after the last.</summary>
        public static Break GapAt(List<Segment> segments, double at)
        {
            double before = double.MinValue, after = double.MaxValue;
            foreach (Segment g in segments)
            {
                if (g.Start <= at && at < g.End) return null;   // in use then
                if (g.End <= at) before = Math.Max(before, g.End);
                if (g.Start > at) after = Math.Min(after, g.Start);
            }
            if (before == double.MinValue || after == double.MaxValue || after - before < 1) return null;
            return new Break { Start = before, End = after };
        }

        /// <summary>What a gap is, as the timeline says under the mouse: "Break \u00b7 12m", "Away \u00b7 2h 10m" (two hours or
        /// more), or "Not tracked \u00b7 1m" (shorter than a break).</summary>
        public static string GapText(Break b)
        {
            string what = b.Long ? "Away" : b.Length >= BreakGap ? "Break" : "Not tracked";
            return what + " \u00b7 " + Fmt.Dur(b.Length);
        }

        /// <summary>Breaks for the last <paramref name="days"/> days (today included). <paramref name="now"/> gives
        /// <see cref="BreakInfo.SinceBreak"/>.</summary>
        public BreakInfo GetBreaks(int days, DateTime now)
        {
            _tracker.Commit();
            var info = new BreakInfo();
            DateTime today = Today;
            for (int i = 0; i < days; i++)
            {
                string day = Fmt.Iso(today.AddDays(-i));
                List<Segment> segs = _store.Segments(day);
                if (segs.Count == 0) continue;
                BreakDay bd = BreaksOf(day, segs);
                info.Days.Add(bd);
                if (i == 0) info.Today = bd;
            }
            if (info.Today != null)
            {
                double at = (now - today).TotalSeconds;
                if (at - info.Today.Last < BreakGap)
                {
                    int n = info.Today.Breaks.Count;
                    info.SinceBreak = Math.Max(0, at - (n > 0 ? info.Today.Breaks[n - 1].End : info.Today.First));
                }
            }
            return info;
        }

        // ================================================================ break reminder (opt-in)
        /// <summary>The choices in Settings, in minutes (0 = off).</summary>
        public static readonly int[] BreakReminderChoices = { 0, 45, 60, 90, 120 };

        public int BreakReminder { get { return _store.GetSettings().BreakReminder; } }

        public void SetBreakReminder(int minutes)
        {
            if (minutes < 0 || minutes > 600) throw new UserException("Pick a time for the break reminder.");
            _store.EditSettings(s => s.BreakReminder = minutes);
            _store.Save();
        }

        double _remindedStretch = -1;   // timeline position where the stretch already reminded about began (one per stretch)
        string _remindedDay;

        /// <summary>How long you have gone without a break, when the reminder is due now (once per stretch), else 0.</summary>
        public double DueBreakReminder(DateTime now)
        {
            int minutes = BreakReminder;
            if (minutes <= 0) return 0;
            BreakInfo b = GetBreaks(1, now);
            if (b.SinceBreak < minutes * 60) return 0;
            string day = Fmt.Iso(Today);
            double stretchStart = Math.Round((now - Today).TotalSeconds - b.SinceBreak);
            if (day == _remindedDay && Math.Abs(stretchStart - _remindedStretch) < BreakGap) return 0;
            _remindedDay = day;
            _remindedStretch = stretchStart;
            return b.SinceBreak;
        }
    }
}
