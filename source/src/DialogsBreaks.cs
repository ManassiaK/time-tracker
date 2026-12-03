using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    // ===================================================================== Insights > Breaks
    public sealed class BreaksDialog : DialogBase
    {
        public const int Days = 30;
        readonly SimpleList _today, _days;
        readonly Label _facts;

        public BreakInfo Data { get; private set; }
        public SimpleList TodayList { get { return _today; } }
        public SimpleList DayList { get { return _days; } }
        public string FactsText { get { return _facts.Text; } }

        public BreaksDialog(MainForm app) : base(app, "Breaks")
        {
            // one column, the lists stacked: side by side they don't fit a narrow screen at 200%
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var note = DialogUi.Note("A break is 3 minutes or more with nothing tracked: away (after the pause-when-away time), " +
                                     "locked, asleep or paused. A stretch is the time between two breaks. Read from the timeline.", Theme.Px(560));
            g.Controls.Add(note, 0, 0);
            _facts = UI.MakeLabel("", Theme.BaseBold, Theme.Fg);
            _facts.MaximumSize = new Size(Theme.Px(560), 0);
            _facts.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(_facts, 0, 1);
            _today = new SimpleList(new[] { "Today's breaks", "Length" }, new[] { 90 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _days = new SimpleList(new[] { "Day", "Breaks", "Longest stretch", "Away" }, new[] { 60, 110, 80 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(14), 0, 0) };
            g.Controls.Add(_today, 0, 2); g.Controls.Add(_days, 0, 3);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 35)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Fill(DateTime.Now);
            Place(600, 660);
        }

        /// <summary>Clock time of a timeline position (seconds since the day's midnight; past 24 h is after midnight).</summary>
        static string At(double secs)
        {
            return DateTime.Today.AddSeconds(secs % 86400).ToString("h:mm tt", CultureInfo.CurrentCulture);
        }

        public void Fill(DateTime now)
        {
            BreakInfo b = App.Svc.GetBreaks(Days, now);
            Data = b;
            BreakDay t = b.Today;
            if (t == null) _facts.Text = "Nothing tracked yet today.";
            else
            {
                string s = t.Breaks.Count == 0 ? "No breaks yet today" :
                           (t.Breaks.Count == 1 ? "1 break" : t.Breaks.Count + " breaks") + " today, " + Fmt.Dur(t.Away) + " away";
                s += ". Longest stretch " + Fmt.Dur(t.LongestStretch);
                if (b.SinceBreak >= 60) s += "; without a break now for " + Fmt.Dur(b.SinceBreak);
                _facts.Text = s + ".";
            }
            var rows = new List<string[]>();
            if (t != null) for (int i = t.Breaks.Count - 1; i >= 0; i--)
                rows.Add(new[] { At(t.Breaks[i].Start) + " \u2013 " + At(t.Breaks[i].End), Fmt.Dur(t.Breaks[i].Length) });
            _today.SetRows(rows, null);
            rows = new List<string[]>();
            foreach (BreakDay d in b.Days)
                rows.Add(new[] { Fmt.DayLabel(Fmt.ParseDay(d.Day), false), d.Breaks.Count.ToString(CultureInfo.CurrentCulture),
                                 Fmt.Dur(d.LongestStretch), d.Breaks.Count > 0 ? Fmt.Dur(d.Away) : "" });
            _days.SetRows(rows, null);
        }
    }

    // ===================================================================== Insights > Other screens
    public sealed class ScreensDialog : DialogBase
    {
        static readonly int[] RangeDays = { 1, 7, 30, 0 };   // 0 = all time
        readonly Segmented _range;
        readonly SimpleList _list;
        readonly Label _empty;

        public List<NameTime> Data { get; private set; }
        public SimpleList List { get { return _list; } }
        public string EmptyText { get { return _empty.Visible ? _empty.Text : ""; } }

        public ScreensDialog(MainForm app) : base(app, "Other screens")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var note = DialogUi.Note("With more than one screen: the apps that showed on the screens you weren't working on, while you " +
                                     "used the PC. Kept apart from every total, which only counts the window in front. Counted from this version on.", Theme.Px(560));
            g.Controls.Add(note, 0, 0);
            _range = new Segmented("Today", "7 days", "30 days", "All time") { Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _range.Picked += delegate { Fill(); };
            g.Controls.Add(_range, 0, 1);
            _empty = UI.MakeLabel("Nothing yet for this period: it needs a second screen.", Theme.Base, Theme.Muted);
            _empty.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(_empty, 0, 2);
            _list = new SimpleList(new[] { "App", "Time" }, new[] { 90 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_list, 0, 3);
            var bt = DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(bt, 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Pick(0);
            Place(600, 500);
        }

        public void Pick(int range) { _range.Selected = range; Fill(); }

        void Fill()
        {
            int days = RangeDays[Math.Max(0, Math.Min(_range.Selected, RangeDays.Length - 1))];
            DateTime today = App.Svc.Today;
            Data = App.Svc.GetOtherScreens(days == 0 ? null : Fmt.Iso(today.AddDays(1 - days)), Fmt.Iso(today));
            var rows = new List<string[]>();
            var keys = new List<string>();
            foreach (NameTime n in Data)
            {
                rows.Add(new[] { n.Name, Fmt.Dur(n.Seconds) });
                keys.Add(n.Detail);
            }
            _list.SetRows(rows, keys);
            _empty.Visible = Data.Count == 0;
        }
    }
}
