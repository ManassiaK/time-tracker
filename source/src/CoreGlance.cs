using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>What the main window and the quick glance say about the numbers, as pure functions: the chip, the tiles, the
    /// state line, the short texts. The windows only show them, and the phone's page has a port of the same rules, tested
    /// against the answers these give (phone/fixtures/expected.json, written by tools\phone.cs).</summary>
    public static class Glance
    {
        /// <summary>The "vs before" chip ("▲ 1h 05m more than yesterday at this time") and whether that is good news
        /// (+1), bad (-1) or neither (0), weighed by category (Categories.Tone). Null when there is too little to compare.
        /// cats is the period's summary by category.</summary>
        public static string Chip(Comparison c, Summary cats, out int tone)
        {
            tone = 0;
            if (c == null || (c.Previous < 60 && c.Current < 60)) return null;
            string rest = c.Label.StartsWith("vs ") ? c.Label.Substring(3) : c.Label;
            double delta = c.Delta;
            string chip = Math.Abs(delta) < 60 ? "About the same as " + rest
                        : (delta > 0 ? "▲ " : "▼ ") + Fmt.Dur(Math.Abs(delta)) + (delta > 0 ? " more than " : " less than ") + rest;
            double toned = 0;
            var seen = new HashSet<string>();
            foreach (AppTotal a in cats.Apps) { toned += Categories.Tone(a.Exe) * (a.Seconds - c.PreviousOf(a.Exe)); seen.Add(a.Exe); }
            foreach (var kv in c.PrevCats) if (!seen.Contains(kv.Key)) toned -= Categories.Tone(kv.Key) * kv.Value;
            tone = Math.Abs(toned) < 5 * 60 ? 0 : Math.Sign(toned);
            return chip;
        }

        /// <summary>The quick glance's line about what the PC is doing. pausedText: Tracker.PausedText.</summary>
        public static string StateLine(Status st, string pausedText)
        {
            switch (st.State)
            {
                case "active": return "Tracking · " + Fmt.Clip(st.Name ?? "", 28);
                case "idle": return "Paused · you're away";
                case "paused": return pausedText;
                case "ignored": return "Not tracking · ignored app";
                default: return "Waiting for a window";
            }
        }

        const int TopCount = 5;

        /// <summary>The apps the quick glance lists (biggest first, as they come), and how many more there were.</summary>
        public static List<AppTotal> TopApps(List<AppTotal> apps, out int more)
        {
            var top = new List<AppTotal>();
            more = 0;
            foreach (AppTotal a in apps)
            {
                if (a.Ignored || a.Seconds < 30) continue;
                if (top.Count >= TopCount) { more++; continue; }
                top.Add(a);
            }
            return top;
        }

        /// <summary>"+1 more app", or null when the list is whole.</summary>
        public static string MoreText(int more) { return more <= 0 ? null : "+" + more + (more == 1 ? " more app" : " more apps"); }

        public static string StreakLine(GameState s) { return s.Streak == 0 && !s.TodayCounts ? "No streak yet" : s.Streak + "-day streak"; }

        /// <summary>"New quests in 7h 12m", or null when the clock isn't on today.</summary>
        public static string QuestsLeft(GameState s)
        {
            if (s.QuestSecondsLeft < 0) return null;
            return "New quests in " + Fmt.DurShort(Math.Max(60, Math.Ceiling(s.QuestSecondsLeft / 60) * 60));
        }

        /// <summary>An app that had nothing at all in the period before (seconds now and before).</summary>
        public static bool IsNew(double now, double before) { return before < 1 && now >= 60; }

        /// <summary>An app's change against the period before, in seconds.</summary>
        public static string ChangeText(double change, bool isNew)
        {
            if (isNew) return "";   // nothing before to compare with: an empty cell, not a column full of "new"
            if (Math.Abs(change) < 60) return "\u2013";
            return (change > 0 ? "\u25B2 " : "\u25BC ") + Fmt.Dur(Math.Abs(change));
        }

        /// <summary>An app's part of the whole (0 to 1): "12%". A half goes to the even number.</summary>
        public static string ShareText(double share) { return Math.Round(share * 100).ToString(Fmt.Inv) + "%"; }

        /// <summary>A daily limit's sentence: "1h 40m of 2h 00m", " · reached" once it is over.</summary>
        public static string LimitText(LimitStatus st)
        {
            return st.Today ? Fmt.Dur(st.UsedSeconds) + " of " + Fmt.Dur(st.LimitSeconds) + (st.Over ? " · reached" : "")
                            : Fmt.Dur(st.LimitSeconds) + " · not today";
        }

        /// <summary>The bar with the most time (the first of equals), or null in an empty period.</summary>
        public static Bucket Busiest(Summary d)
        {
            Bucket busiest = null;
            if (d.Total > 0) foreach (Bucket b in d.Buckets) if (busiest == null || b.Total > busiest.Total) busiest = b;
            return busiest;
        }

        // the tiles' labels, which the window also goes by for their clicks
        public const string BusiestHour = "Busiest hour", BusiestDay = "Busiest day", BusiestWeek = "Busiest week", MostUsed = "Most used";

        /// <summary>The facts beside a day's total: label and value. culture: how the clock times are written.</summary>
        public static List<KeyValuePair<string, string>> DayTiles(Summary d, DayLength dl, bool byCategory, CultureInfo culture)
        {
            var tiles = new List<KeyValuePair<string, string>>();
            Bucket busiest = Busiest(d);
            if (busiest != null) Tile(tiles, BusiestHour, Fmt.HourLabel(int.Parse(busiest.Key, Fmt.Inv), false) + " \u00b7 " + Fmt.Dur(busiest.Total));
            Tile(tiles, MostUsed, Top(d));
            if (dl.First.HasValue) Tile(tiles, "First \u2013 last", dl.First.Value.ToString("h:mm tt", culture) + " \u2013 " + dl.Last.Value.ToString("h:mm tt", culture));
            if (dl.OnSeconds >= 60) Tile(tiles, "PC on", Fmt.Dur(dl.OnSeconds));
            else Tile(tiles, byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv));
            return tiles;
        }

        /// <summary>The facts beside a period's total. One day gets a day's (dl: its length, null for a longer period; culture:
        /// see DayTiles), and "All time" is one day on the very first. A longer one's date is in the thread's culture (Fmt.ShortDay).</summary>
        public static List<KeyValuePair<string, string>> PeriodTiles(Summary d, DayLength dl, DateTime today, bool byCategory, CultureInfo culture)
        {
            if (d.Kind == "hour") return DayTiles(d, dl, byCategory, culture);
            var tiles = new List<KeyValuePair<string, string>>();
            Bucket busiest = Busiest(d);
            Tile(tiles, "Daily average", Fmt.Dur(d.DailyAvg));
            if (busiest != null) Tile(tiles, d.Kind == "week" ? BusiestWeek : BusiestDay, Fmt.ShortDay(Fmt.ParseDay(busiest.Key), today) + " \u00b7 " + Fmt.Dur(busiest.Total));
            Tile(tiles, MostUsed, Top(d));
            Tile(tiles, byCategory ? "Categories" : "Apps", d.Apps.Count.ToString(Fmt.Inv));
            return tiles;
        }

        static void Tile(List<KeyValuePair<string, string>> tiles, string label, string value) { tiles.Add(new KeyValuePair<string, string>(label, value)); }
        static string Top(Summary d) { return d.Apps.Count > 0 ? Fmt.Clip(d.Apps[0].Name, 24) : "\u2014"; }
    }
}
