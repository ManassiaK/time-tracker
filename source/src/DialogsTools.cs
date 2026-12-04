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
        readonly CheckedListBox _cats;
        readonly Label _clock, _detail;
        readonly Timer _timer = new Timer { Interval = 500 };

        public FocusDialog(MainForm app) : base(app, "Focus session")
        {
            // ---- setup
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note("Work in a focused block. If you switch to an app in a category you tick below, " +
                                         "you'll get a gentle nudge. At the end you get a short summary.", Theme.Px(380)), 0, 0);
            var lenRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            var ll = UI.MakeLabel("Length", Theme.Base, Theme.Fg); ll.Margin = new Padding(0, Theme.Px(4), Theme.Px(10), 0);
            _length = Ui3.Combo(false, Theme.Px(130));
            foreach (int m in new[] { 15, 25, 45, 50, 60, 90 }) _length.Items.Add(m + " minutes");
            _length.SelectedIndex = 1;
            lenRow.Controls.Add(ll); lenRow.Controls.Add(_length);
            g.Controls.Add(lenRow, 0, 1);
            g.Controls.Add(Ui3.Head("Count as distractions"), 0, 2);
            _cats = new CheckedListBox
            {
                BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Fg, Font = Theme.Base, CheckOnClick = true,
                Dock = DockStyle.Fill, IntegralHeight = false
            };
            foreach (string c in app.Svc.AllCategories())
                _cats.Items.Add(c, c == "Social" || c == "Entertainment" || c == "Games");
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
            if (s != null) MessageBox.Show(this, "Focus session stopped.\n" + s, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                                         "app totals stay the same.", Theme.Px(560)), 0, 0);
            _list = new SimpleList(new[] { "Title contains", "App", "Category" }, new[] { 140, 120 }) { EmptyText = "No rules yet.", Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_list, 0, 1);
            var add = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            _contains = UI.MakeTextBox(Theme.Px(150));
            _contains.Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0);
            _app = Ui3.Combo(false, Theme.Px(150));
            _cat = Ui3.Combo(true, Theme.Px(120));
            add.Controls.Add(_contains); add.Controls.Add(_app); add.Controls.Add(_cat);
            add.Controls.Add(UI.MakeButton("Add rule", delegate { Add(); }, false));
            g.Controls.Add(add, 0, 2);
            g.Controls.Add(DialogUi.Note("Text the title contains  ·  in which app (or any)  ·  counts as which category", Theme.Px(560)), 0, 3);
            var remove = UI.MakeButton("Remove selected", delegate { Remove(); }, false);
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
    public sealed class ReportDialog : DialogBase
    {
        readonly ComboBox _period, _year;

        public ReportDialog(MainForm app) : base(app, "Reports")
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(UI.MakeLabel("Printable report", Theme.Head, Theme.Fg), 0, 0);
            var r1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            _period = Ui3.Combo(false, Theme.Px(170));
            foreach (string p in new[] { "This week", "Last week", "Last 7 days", "This month", "Last month", "Last 30 days" }) _period.Items.Add(p);
            _period.SelectedIndex = 1;
            r1.Controls.Add(_period);
            r1.Controls.Add(UI.MakeButton("Open report", delegate { OpenPeriod(); }, true));
            g.Controls.Add(r1, 0, 1);

            var yh = UI.MakeLabel("Year in review", Theme.Head, Theme.Fg);
            yh.Margin = new Padding(0, Theme.Px(18), 0, 0);
            g.Controls.Add(yh, 0, 2);
            var r2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            _year = Ui3.Combo(false, Theme.Px(170));
            string first = app.Svc.Store.FirstDay();
            int y0 = first != null ? Fmt.ParseDay(first).Year : app.Svc.Today.Year;
            for (int y = app.Svc.Today.Year; y >= y0; y--) _year.Items.Add(y.ToString(CultureInfo.InvariantCulture));
            _year.SelectedIndex = 0;
            r2.Controls.Add(_year);
            r2.Controls.Add(UI.MakeButton("Open", delegate { App.OpenYearInReview(int.Parse((string)_year.SelectedItem, CultureInfo.InvariantCulture)); }, false));
            g.Controls.Add(r2, 0, 3);
            var note = DialogUi.Note("Reports open in your web browser. Use its Print button to save a PDF.", Theme.Px(380));
            note.Margin = new Padding(0, Theme.Px(16), 0, 0);
            g.Controls.Add(note, 0, 4);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 5);
            for (int i = 0; i < 5; i++) g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(g);
            Place(430, 330);
        }

        void OpenPeriod()
        {
            DateTime t = App.Svc.Today;
            DateTime mon = t.AddDays(-(((int)t.DayOfWeek + 6) % 7));
            DateTime s, e;
            switch (_period.SelectedIndex)
            {
                case 0: s = mon; e = t; break;
                case 1: s = mon.AddDays(-7); e = mon.AddDays(-1); break;
                case 2: s = t.AddDays(-6); e = t; break;
                case 3: s = new DateTime(t.Year, t.Month, 1); e = t; break;
                case 4: e = new DateTime(t.Year, t.Month, 1).AddDays(-1); s = new DateTime(e.Year, e.Month, 1); break;
                default: s = t.AddDays(-29); e = t; break;
            }
            string title = (string)_period.SelectedItem;
            App.Guard(delegate { App.OpenHtml("report-" + Fmt.Iso(s) + "-to-" + Fmt.Iso(e) + ".html", Report.Period(App.Svc, Fmt.Iso(s), Fmt.Iso(e), "Time report · " + title)); });
        }
    }

}
