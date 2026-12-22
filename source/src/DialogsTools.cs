using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    // ===================================================================== focus sessions
    public sealed class FocusDialog : DialogBase
    {
        readonly Panel _setup, _running;
        readonly ComboBox _length;
        readonly ThemedCheckList _cats;
        readonly Label _clock, _detail;
        readonly Timer _timer = new Timer { Interval = 500 };

        public FocusDialog(MainForm app) : base(app, "Focus session")
        {
            // ---- setup
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Work in a focused block. If you switch to an app in a category you tick below, " +
                                         "you'll get a gentle nudge. At the end you get a short summary.", DialogUi.PageWidth), 0, 0);
            var lenRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            var ll = UI.MakeLabel("Length", Theme.Base, Theme.Fg); ll.Margin = new Padding(0, Theme.Px(4), Theme.Px(10), 0);
            _length = Ui3.Combo(false, Theme.Px(130));
            foreach (int m in new[] { 15, 25, 45, 50, 60, 90 }) _length.Items.Add(m + " minutes");
            _length.SelectedIndex = 1;
            lenRow.Controls.Add(ll); lenRow.Controls.Add(_length);
            g.Controls.Add(lenRow, 0, 1);
            g.Controls.Add(Ui3.Head("Count as distractions"), 0, 2);
            _cats = new ThemedCheckList { Dock = DockStyle.Fill };
            foreach (string c in app.Svc.AllCategories())
                _cats.Items.Add(c, Array.IndexOf(Service.DefaultDistractions, c) >= 0);
            g.Controls.Add(_cats, 0, 3);
            var start = UI.MakeButton("Start focus", delegate { Start(); }, true);
            g.Controls.Add(DialogUi.Buttons(start, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _setup = new Panel { Dock = DockStyle.Fill };
            _setup.Controls.Add(g);

            // ---- running
            var r = Grid(1);
            r.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            r.Controls.Add(UI.MakeLabel("Focusing", Theme.Head, Theme.Fg), 0, 0);
            _clock = UI.MakeLabel("25:00", new Font(Theme.Base.FontFamily, Theme.Pt(34f), FontStyle.Bold), Theme.Fg);
            _clock.Margin = new Padding(0, Theme.Px(8), 0, Theme.Px(4));
            r.Controls.Add(_clock, 0, 1);
            _detail = UI.MakeLabel("", Theme.Base, Theme.Muted);
            _detail.MaximumSize = new Size(Theme.Px(380), 0);
            r.Controls.Add(_detail, 0, 2);
            var stop = UI.MakeButton("Stop early", delegate { Stop(); }, false);
            r.Controls.Add(DialogUi.Buttons(stop, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            r.RowStyles.Add(new RowStyle(SizeType.AutoSize)); r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            r.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); r.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _running = new Panel { Dock = DockStyle.Fill };
            _running.Controls.Add(r);

            Controls.Add(_running); Controls.Add(_setup);
            _timer.Tick += delegate { Refresh2(); };
            _timer.Start();
            FormClosed += delegate { _timer.Stop(); _timer.Dispose(); };
            Refresh2();
            Place(430, 420);
        }

        void Refresh2()
        {
            FocusSession f = App.Svc.Focus;
            _setup.Visible = f == null;
            _running.Visible = f != null;
            if (f == null) return;
            int left = (int)Math.Ceiling(f.Remaining(DateTime.Now));
            _clock.Text = (left / 60) + ":" + (left % 60).ToString("00");
            _detail.Text = "Focused " + Fmt.Dur(f.Focused) + "  ·  distracted " + Fmt.Dur(f.Distracted) + "  ·  " + f.Distractions +
                           (f.Distractions == 1 ? " distraction" : " distractions") + "\nEnds at " + f.Ends.ToString("h:mm tt", CultureInfo.CurrentCulture);
        }

        void Start()
        {
            var cats = new List<string>();
            foreach (object o in _cats.CheckedItems) cats.Add((string)o);
            int minutes = new[] { 15, 25, 45, 50, 60, 90 }[Math.Max(0, _length.SelectedIndex)];
            try { App.Svc.StartFocus(minutes, cats, DateTime.Now); Refresh2(); App.RefreshAll(false, true); }
            catch (Exception ex) { Fail(ex); }
        }

        void Stop()
        {
            string s = App.Svc.StopFocus(DateTime.Now);
            Refresh2();
            App.RefreshAll(false, true);
            if (s != null) Msg.Show(this, "Focus session stopped.\n" + s, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // ===================================================================== title rules
    public sealed class RulesDialog : DialogBase
    {
        readonly SimpleList _list;
        readonly TextBox _contains;
        readonly ComboBox _app, _cat;

        public RulesDialog(MainForm app) : base(app, "Title rules")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Sort time by window title. Example: title contains \"YouTube\" in Google Chrome → Entertainment. " +
                                         "Rules apply from now on and change the Categories view, category limits and the timeline; " +
                                         "app totals stay the same.", DialogUi.PageWidth), 0, 0);
            _list = new SimpleList(new[] { "Title contains", "App", "Category" }, new[] { 140, 120 }) { EmptyText = "No rules yet.", Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _list.Align(HorizontalAlignment.Left, 2);
            g.Controls.Add(_list, 0, 1);
            var add = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0) });
            _contains = UI.MakeTextBox(Theme.Px(150));
            _contains.Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0);
            _app = Ui3.Combo(false, Theme.Px(150));
            _cat = Ui3.Combo(true, Theme.Px(120));
            add.Controls.Add(_contains); add.Controls.Add(_app); add.Controls.Add(_cat);
            add.Controls.Add(UI.MakeButton("Add rule", delegate { Add(); }, false));
            g.Controls.Add(add, 0, 2);
            g.Controls.Add(DialogUi.Note("Text the title contains  ·  in which app (or any)  ·  counts as which category", Theme.Px(560)), 0, 3);
            var remove = UI.MakeButton("Remove selected", delegate { Remove(); }, false);
            _list.NeedsRow(remove);
            g.Controls.Add(DialogUi.Buttons(remove, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 4);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            _app.Items.Add(new Choice { Key = "", Text = "Any app" });
            foreach (AppTotal a in app.Svc.GetSummary(null, null).Apps) _app.Items.Add(new Choice { Key = a.Exe, Text = a.Name });
            _app.SelectedIndex = 0;
            foreach (string c in app.Svc.AllCategories()) _cat.Items.Add(c);
            _cat.Text = "Entertainment";
            Reload();
            Place(620, 440);
        }

        void Reload()
        {
            var meta = App.Svc.Store.GetApps();
            var rows = new List<string[]>();
            foreach (TitleRule r in App.Svc.GetRules())
            {
                AppInfo a;
                string appName = string.IsNullOrEmpty(r.Exe) ? "Any app" : (meta.TryGetValue(r.Exe, out a) ? a : new AppInfo { Exe = r.Exe }).DisplayName;
                rows.Add(new[] { r.Contains, appName, r.Category });
            }
            _list.SetRows(rows, null);
        }

        void Add()
        {
            var c = _app.SelectedItem as Choice;
            try { App.Svc.AddRule(_contains.Text, c == null ? "" : c.Key, _cat.Text); _contains.Text = ""; Reload(); App.RefreshAll(true, false); }
            catch (Exception ex) { Fail(ex); }
        }

        void Remove()
        {
            if (_list.SelectedIndices.Count == 0) return;
            App.Svc.RemoveRule(_list.SelectedIndices[0]);
            Reload();
            App.RefreshAll(true, false);
        }
    }

    // ===================================================================== reports
    /// <summary>
    /// Insights > Reports: a day, week, month or year at a glance (Service.GetRecap), with ‹ › to move along, and the
    /// printable report and the year in review from here. The end-of-day notice opens it on today, the Monday recap on
    /// last week: one place for every summary.
    /// </summary>
    public sealed class ReportDialog : DialogBase
    {
        static readonly string[] KindLabels = { "Day", "Week", "Month", "Year" };
        readonly Segmented _kind;
        readonly Button _prev, _next, _review, _print;
        readonly Label _title, _total, _delta;
        readonly TableLayoutPanel _facts;
        readonly SimpleList _apps;
        DateTime _day;

        /// <summary>What is shown (for tests).</summary>
        public Recap Data { get; private set; }
        public string TitleText { get { return _title.Text; } }
        public string DeltaText { get { return _delta.Text; } }
        public bool CanGoBack { get { return _prev.Enabled; } }
        public bool CanGoForward { get { return _next.Enabled; } }
        public SimpleList AppsList { get { return _apps; } }
        /// <summary>The fact rows shown, "label: value".</summary>
        public List<string> FactsText
        {
            get
            {
                var l = new List<string>();
                for (int i = 0; i + 1 < _facts.Controls.Count; i += 2) l.Add(_facts.Controls[i].Text + ": " + _facts.Controls[i + 1].Text);
                return l;
            }
        }
        /// <summary>The busiest day's link (null when the period has none).</summary>
        public Label BusiestLink { get; private set; }

        public ReportDialog(MainForm app) : this(app, "week", app.Svc.Today) { }

        public ReportDialog(MainForm app, string kind, DateTime day) : base(app, "Reports")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;

            // note, period switch, content, actions: the order of every page
            var note = DialogUi.Note("Print or save opens the report in your web browser; use its Print button to save a PDF. Double-click an app for its details.", DialogUi.PageWidth);
            note.Margin = new Padding(0, 0, 0, Theme.Px(10));
            g.Controls.Add(note, 0, row++);
            var head = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _kind = new Segmented(KindLabels) { Margin = new Padding(0), Anchor = AnchorStyles.Left };
            _kind.Picked += i => ShowPeriod(Service.RecapKinds[i], _day);
            head.Controls.Add(_kind, 0, 0);
            var nav = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right };
            _prev = UI.MakeNavButton(false, delegate { Step(-1); });
            _next = UI.MakeNavButton(true, delegate { Step(1); });
            _prev.Margin = new Padding(0, 0, Theme.Px(6), 0);
            nav.Controls.Add(_prev); nav.Controls.Add(_next);
            head.Controls.Add(nav, 1, 0);
            g.Controls.Add(head, 0, row++);

            _title = UI.MakeLabel("", Theme.Head, Theme.Fg);
            _title.Margin = new Padding(0, Theme.Px(14), 0, 0);
            g.Controls.Add(_title, 0, row++);
            _total = UI.MakeLabel("", Theme.Big, Theme.Fg);
            _total.Margin = new Padding(0, Theme.Px(4), 0, 0);
            g.Controls.Add(_total, 0, row++);
            _delta = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _delta.Margin = new Padding(Theme.Px(1), 0, 0, Theme.Px(6));
            g.Controls.Add(_delta, 0, row++);

            _facts = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
            _facts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _facts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(_facts, 0, row++);

            g.Controls.Add(Ui3.Head("Top apps"), 0, row++);
            _apps = new SimpleList("App", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0), EmptyText = "Nothing tracked in this period." };
            _apps.IconFor = app.IconFor;
            _apps.ItemActivate += delegate
            {
                if (_apps.SelectedItems.Count == 0) return;
                string exe = _apps.SelectedItems[0].Tag as string;
                if (!string.IsNullOrEmpty(exe)) App.OpenApp(exe);   // on top: Back returns here
            };
            g.Controls.Add(_apps, 0, row++);

            var left = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _print = UI.MakeButton("Print or save…", delegate { Print(); }, false);
            left.Controls.Add(_print);
            _review = UI.MakeButton("Year in review", delegate { App.OpenYearInReview(Fmt.ParseDay(Data.Start).Year); }, false);
            left.Controls.Add(_review);
            g.Controls.Add(DialogUi.Buttons(left, UI.MakeButton("Close", delegate { Close(); }, false)), 0, row++);
            for (int i = 0; i < row; i++) g.RowStyles.Add(i == 7 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));   // the app list takes the room
            Controls.Add(g);
            Place(560, 600);
            ShowPeriod(kind, day);
        }

        /// <summary>Show the day, week, month or year that has <paramref name="day"/> in it (never after today).</summary>
        public void ShowPeriod(string kind, DateTime day)
        {
            int k = Array.IndexOf(Service.RecapKinds, kind);
            if (k < 0) throw new ArgumentException("no period kind " + kind);
            DateTime today = App.Svc.Today;
            _day = day.Date > today ? today : day.Date;
            _kind.Selected = k;
            try { Fill(App.Svc.GetRecap(kind, _day)); }
            catch (Exception ex) { Log.Error("report failed", ex); }
        }

        public override void Again() { ShowPeriod(Data.Kind, _day); }   // back from an app's details: its name or time may have changed

        void Step(int delta) { ShowPeriod(Data.Kind, Service.RecapStep(Data.Kind, _day, delta)); }

        void Fill(Recap r)
        {
            Data = r;
            DateTime today = App.Svc.Today;
            string first = App.Svc.Store.FirstDay();
            _prev.Enabled = first != null && string.CompareOrdinal(r.Start, first) > 0;
            _next.Enabled = string.CompareOrdinal(r.End, Fmt.Iso(today)) < 0;
            _title.Text = Service.RecapTitle(r) + (r.Running ? (r.Kind == "day" ? " (today)" : " (so far)") : "");
            _total.Text = Fmt.Dur(r.Total);
            _delta.Text = r.PrevLabel.Length == 0 ? "" : Fmt.Delta(r.Total, r.PrevTotal, r.PrevLabel);
            _review.Visible = r.Kind == "year";
            _print.Enabled = r.Total > 0;

            _facts.SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in _facts.Controls) old.Add(c);
            _facts.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            _facts.RowStyles.Clear();
            int row = 0;
            BusiestLink = null;
            if (r.Kind != "day")
            {
                DialogUi.Fact(_facts, ref row, "Daily average", Fmt.Dur(r.DailyAvg));
                Label busy = DialogUi.Fact(_facts, ref row, "Busiest day", r.BusiestDay == null ? "—"
                    : Fmt.DayLabel(Fmt.ParseDay(r.BusiestDay.Day), r.Kind == "year" ? false : Fmt.ParseDay(r.BusiestDay.Day).Year != today.Year) + " · " + Fmt.Dur(r.BusiestDay.Seconds));
                if (r.BusiestDay != null)
                {
                    DateTime bd = Fmt.ParseDay(r.BusiestDay.Day);
                    DialogUi.Link(busy, delegate { App.ShowDay(bd); });
                    BusiestLink = busy;
                }
            }
            DialogUi.Fact(_facts, ref row, "Longest session", r.LongestSession == null ? "—"
                : r.LongestSessionName + " · " + Fmt.Dur(r.LongestSession.Length) + (r.Kind == "day" ? "" : " on " + Fmt.ShortDay(Fmt.ParseDay(r.LongestSessionDay))));
            var cats = new List<string>();
            foreach (AppTotal c in r.TopCategories) cats.Add((c.Name + " " + Fmt.Dur(c.Seconds)).Replace(' ', ' '));   // a line never breaks inside "Work 2h 05m"
            DialogUi.Fact(_facts, ref row, "Top categories", cats.Count == 0 ? "—" : string.Join("  ·  ", cats.ToArray()));
            _facts.ResumeLayout(true);

            var rows = new List<string[]>();
            var keys = new List<string>();
            foreach (AppTotal t in r.TopApps) { rows.Add(new[] { t.Name, Fmt.Dur(t.Seconds) }); keys.Add(t.Exe); }
            _apps.SetRows(rows, keys);
        }

        void Print()
        {
            Recap r = Data;
            if (r == null || r.DaysCounted == 0) return;
            DateTime today = App.Svc.Today, e = Fmt.ParseDay(r.End);
            string end = Fmt.Iso(e < today ? e : today);
            App.Guard(delegate { App.OpenHtml("report-" + r.Start + "-to-" + end + ".html", Report.Period(App.Svc, r.Start, end, "Time report · " + Service.RecapTitle(r), r)); });
        }
    }

}
