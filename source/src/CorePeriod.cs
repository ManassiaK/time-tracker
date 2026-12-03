using System;

namespace TimeTracker
{
    /// <summary>
    /// The periods every view offers: Today, 7 days, 30 days, All time. The main window's switch, <c>RangePicker</c> and the
    /// list dialogs all read <see cref="All"/>, so a new period (or a new label) is one row here.
    /// </summary>
    public sealed class Period
    {
        public readonly string Key;     // saved in settings.ini ("view"): never change one
        public readonly string Label;   // on the switch: "7 days"
        public readonly string Caption; // above a total: "Last 7 days"
        public readonly int Days;       // 0 = all time

        Period(string key, string label, string caption, int days) { Key = key; Label = label; Caption = caption; Days = days; }

        public static readonly Period[] All =
        {
            new Period("today", "Today", "Today", 1),
            new Period("7", "7 days", "Last 7 days", 7),
            new Period("30", "30 days", "Last 30 days", 30),
            new Period("all", "All time", "All time", 0),
        };

        /// <summary>The period with this key, or null.</summary>
        public static Period Find(string key)
        {
            foreach (Period p in All) if (p.Key == key) return p;
            return null;
        }

        /// <summary>Where the period with this key sits in <see cref="All"/>, or -1.</summary>
        public static int IndexOf(string key)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return i;
            return -1;
        }

        /// <summary>The labels in order, for a switch.</summary>
        public static string[] Labels()
        {
            var l = new string[All.Length];
            for (int i = 0; i < All.Length; i++) l[i] = All[i].Label;
            return l;
        }

        /// <summary>The first day (yyyy-MM-dd), or null for all time.</summary>
        public string Start(DateTime today) { return Days == 0 ? null : Fmt.Iso(today.AddDays(1 - Days)); }

        /// <summary>The last day: today.</summary>
        public string End(DateTime today) { return Fmt.Iso(today); }
    }
}
