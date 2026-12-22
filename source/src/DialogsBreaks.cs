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
            var note = DialogUi.Note("A break is 3 minutes or more with nothing tracked: the PC locked, asleep or paused, or you gone for longer than the pause-when-away time in Settings. " +
                                     "2 hours or more is time away, not a break: it is listed and ends a stretch, but isn't counted as a break.", DialogUi.PageWidth);
            g.Controls.Add(note, 0, 0);
            _facts = UI.MakeLabel("", Theme.BaseBold, Theme.Fg);
            _facts.MaximumSize = new Size(Theme.Px(560), 0);
            _facts.Margin = new Padding(0, Theme.Px(10), 0, 0);
            g.Controls.Add(_facts, 0, 1);
            _today = new SimpleList(new[] { "Today's breaks and time away", "Length" }, new[] { 130 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _days = new SimpleList(new[] { "Day", "Breaks", "Longest stretch", "Break time" }, new[] { 60, 110, 90 }) { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(14), 0, 0) };
            _days.Align(HorizontalAlignment.Right, 1, 2);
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
            _facts.Text = b.Facts();
            var rows = new List<string[]>();
            if (t != null) for (int i = t.Breaks.Count - 1; i >= 0; i--)
                rows.Add(new[] { At(t.Breaks[i].Start) + " \u2013 " + At(t.Breaks[i].End), Fmt.Dur(t.Breaks[i].Length) + (t.Breaks[i].Long ? " (away)" : "") });
            _today.SetRows(rows, null);
            rows = new List<string[]>();
            foreach (BreakDay d in b.Days)
                rows.Add(new[] { Fmt.DayLabel(Fmt.ParseDay(d.Day), Fmt.ParseDay(d.Day).Year != App.Svc.Today.Year), d.Count.ToString(CultureInfo.CurrentCulture),
                                 Fmt.Dur(d.LongestStretch), d.Count > 0 ? Fmt.Dur(d.BreakTime) : "" });
            _days.SetRows(rows, null);
        }
    }

    // ===================================================================== Insights > Other screens
    public sealed class ScreensDialog : ListDialog
    {
        public List<NameTime> Data { get; private set; }

        public ScreensDialog(MainForm app)
            : base(app, "Other screens",
                   "With more than one screen: the apps that showed on the screens you weren't working on, while you " +
                   "used the PC. Kept apart from every total, which only counts the window in front.",
                   true, new[] { "App", "Time" }, new[] { 90 }, "Nothing yet for this period: it needs a second screen.")
        {
            List.IconFor = app.IconFor;
            Refill();
            Place(600, 500);
        }

        protected override void Fill(string start, string end)
        {
            Data = App.Svc.GetOtherScreens(start, end);
            var rows = new List<string[]>();
            var keys = new List<string>();
            foreach (NameTime n in Data)
            {
                rows.Add(new[] { n.Name, Fmt.Dur(n.Seconds) });
                keys.Add(n.Detail);
            }
            SetRows(rows, keys);
        }
    }

    // ===================================================================== Insights > Calls & sound
    public sealed class CallsDialog : ListDialog
    {
        public List<AppCallsSound> Data { get; private set; }

        public CallsDialog(MainForm app)
            : base(app, "Calls & sound",
                   "Calls: apps that had the microphone or camera (from the record Windows keeps for its privacy settings). " +
                   "Sound: apps playing sound while you used another one, like music. Both count while you're at the PC, " +
                   "kept apart from every total.",
                   true, new[] { "App", "Calls", "Sound" }, new[] { 80, 80 }, "Nothing yet for this period.")
        {
            List.IconFor = app.IconFor;
            List.Align(HorizontalAlignment.Right, 1);
            Refill();
            Place(600, 500);
        }

        protected override void Fill(string start, string end)
        {
            Data = App.Svc.GetCallsAndSound(start, end);
            var rows = new List<string[]>();
            var keys = new List<string>();
            foreach (AppCallsSound a in Data)
            {
                rows.Add(new[] { a.Name, a.Calls >= 1 ? Fmt.Dur(a.Calls) : "", a.Sound >= 1 ? Fmt.Dur(a.Sound) : "" });
                keys.Add(a.Exe);
            }
            SetRows(rows, keys);
        }
    }
}
