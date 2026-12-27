using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Shared look and behaviour for the small windows opened from the main one.</summary>
    /// <summary>A dialog shown as a page of the main window (MainForm.PushPage): a Back button and the dialog's title on
    /// top, the dialog itself (borderless, no longer a window of its own) filling the rest. In a window smaller than
    /// the size the dialog was laid out for, the dialog keeps that size and the page scrolls.</summary>
    public sealed class DialogPage : Panel
    {
        public readonly Form Dialog;
        readonly Panel _body;
        readonly int _most;             // the widest the dialog gets, 0 for the whole page (DialogCatalog.FormWidth)
        readonly TableLayoutPanel _top;
        Size _min;
        public Button BackButton { get; private set; }
        /// <summary>The switch to the other pages of its group (DialogCatalog.Groups), in place of the title; null for none.</summary>
        public Segmented Tabs { get; private set; }

        /// <summary>The page a dialog is shown in; null for one that is a window of its own.</summary>
        public static DialogPage Of(Form f) { return f.Parent != null ? f.Parent.Parent as DialogPage : null; }

        public DialogPage(MainForm app, Form f)
        {
            Dialog = f;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            // the smallest the dialog allowed itself as a window; never wider than the page is in the narrowest main window
            Size chrome = f.Size - f.ClientSize;
            _min = f.MinimumSize.IsEmpty ? f.ClientSize : f.MinimumSize - chrome;
            Trim(f);
            _min.Width = Math.Min(_min.Width, Theme.Px(500));
            f.MinimumSize = Size.Empty;
            f.TopLevel = false;
            f.FormBorderStyle = FormBorderStyle.None;
            f.Location = Point.Empty;

            _body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, TabIndex = 1 };
            _body.HandleCreated += delegate { Theme.DarkControl(_body); }; SlimScroll.Attach(_body);
            _body.Controls.Add(f);
            Controls.Add(_body);

            // Material's top app bar: the back arrow as an icon button, the title beside it
            _most = Theme.Px(DialogCatalog.MaxWidthOf(f.GetType()));
            var top = _top = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, Theme.Px(8), 0, Theme.Px(4)), BackColor = Theme.Bg, TabIndex = 0 };   // first with Tab as well, though added last
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            BackButton = UI.MakeIconButton("arrow_back", "Back", delegate { app.ClosePage(this); });
            BackButton.Text = "";
            BackButton.Anchor = AnchorStyles.Left;
            BackButton.Margin = new Padding(0);
            Label title = UI.MakeClipLabel(f.Text, Theme.Title, Theme.Fg);
            title.Anchor = AnchorStyles.Left;
            title.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            f.TextChanged += delegate { title.Text = f.Text; };
            top.Controls.Add(BackButton, 0, 0);
            // a page of a group (Calendar, Trends, Rhythm...) has a pill switch to the others where the title would be
            CatalogEntry entry = DialogCatalog.ForType(f.GetType());
            if (entry != null && entry.Group != null)
            {
                DialogCatalog.Shown(entry);
                List<CatalogEntry> members = DialogCatalog.Members(entry.Group);
                var labels = new string[members.Count];
                for (int i = 0; i < labels.Length; i++) labels[i] = members[i].Tab;
                Tabs = new Segmented(labels) { Anchor = AnchorStyles.Left, Margin = new Padding(Theme.Px(10), 0, 0, 0) };
                Tabs.Selected = members.IndexOf(entry);
                Tabs.Picked += i =>
                {
                    if (members[i] == entry) return;
                    string id = members[i].Id;
                    app.BeginInvoke((Action)delegate { app.SwitchPage(this, id); });   // not while the switch is handling its click
                };
                top.Controls.Add(Tabs, 1, 0);
                title.Dispose();
            }
            else top.Controls.Add(title, 1, 0);
            Controls.Add(top);

            _body.Resize += delegate { Fit(); };
            f.FormClosed += delegate
            {
                app.PopPage(this, delegate { _body.Controls.Remove(f); });   // the dialog disposes itself; the page goes without it
            };
        }

        /// <summary>What a window needs and a page doesn't: the margin around the content (the main window has its
        /// own, and the content should line up with the header and footer) and the Close button (Back does that).</summary>
        void Trim(Form f)
        {
            // the margin is on the grid that fills the dialog, or on the grids of the panels that do (Focus has two,
            // one showing at a time)
            int pad = Theme.Px(18);
            bool had = false;
            foreach (Control c in f.Controls)
            {
                if (c.Dock != DockStyle.Fill) continue;
                if (DropMargin(c, pad)) { had = true; continue; }
                foreach (Control k in c.Controls) if (k.Dock == DockStyle.Fill && DropMargin(k, pad)) had = true;
            }
            if (had) _min = new Size(_min.Width - 2 * pad, _min.Height - 2 * pad + Theme.Px(10));
            // a dialog whose content scrolls by itself (Settings, Records) fits any height
            foreach (Control c in f.Controls)
            {
                ScrollableControl sc = c as ScrollableControl;
                if (sc == null || !sc.AutoScroll) continue;
                _min.Height = Math.Min(_min.Height, Theme.Px(240));
                if (sc.IsHandleCreated) Theme.DarkControl(sc); else sc.HandleCreated += delegate { Theme.DarkControl(sc); };
                SlimScroll.Attach(sc);
            }
            var closes = new List<Button>();
            FindCloses(f, closes);
            bool rowGone = false;
            foreach (Button close in closes)
            {
                close.Visible = false;
                Control row = close.Parent;
                bool alone = row != null && row != f;
                if (alone) foreach (Control c in row.Controls) if (c != close) alone = false;
                if (!alone) continue;
                if (!rowGone) _min.Height -= row.Height > 0 ? row.Height + row.Margin.Vertical : Theme.Px(48);
                rowGone = true;
                row.Visible = false;
            }
        }

        static bool DropMargin(Control c, int pad)
        {
            if (c.Padding != new Padding(pad)) return false;
            c.Padding = new Padding(0, Theme.Px(10), 0, 0);
            return true;
        }

        /// <summary>Every Close button of a dialog (one per panel in a dialog that swaps panels).</summary>
        static void FindCloses(Control c, List<Button> found)
        {
            foreach (Control k in c.Controls)
            {
                Button b = k as Button;
                if (b != null && b.Text == "Close") found.Add(b);
                else FindCloses(k, found);
            }
        }

        /// <summary>Show the dialog in the page (first time) and give it the keyboard.</summary>
        public void Start()
        {
            Fit();
            if (!Dialog.Visible) Dialog.Show();
            Dialog.Select();
        }

        bool _fitting;
        void Fit()
        {
            if (_fitting || Dialog.IsDisposed || _body.Width <= 0 || _body.Height <= 0) return;
            _fitting = true;
            try
            {
                // worked out here, not read back: a scrollbar only comes or goes on the next layout
                int bar = SlimLook.Gutter, hbar = SystemInformation.HorizontalScrollBarHeight;
                bool down = _body.Height < _min.Height, across = _body.Width - (down ? bar : 0) < _min.Width;
                if (across && !down) down = _body.Height - hbar < _min.Height;
                var want = new Size(Math.Max(_min.Width, _body.Width - (down ? bar : 0)), Math.Max(_min.Height, _body.Height - (across ? hbar : 0)));
                // a form is a column in the middle, its title with it. Only the dialog is narrower, not the panel it scrolls in:
                // the scrollbar stays at the card's edge
                int side = _most > 0 && !across ? Math.Max(0, (want.Width - _most) / 2) : 0;
                want.Width -= 2 * side;
                if (_top.Padding.Left != side) _top.Padding = new Padding(side, _top.Padding.Top, side, _top.Padding.Bottom);
                int left = side + _body.AutoScrollPosition.X;
                if (Dialog.Size != want || Dialog.Left != left)
                {
                    Dialog.SetBounds(left, Dialog.Top, want.Width, want.Height);
                    // a window made narrower: the scrollbars came for the old size, and would keep their room over the page's edge
                    if (IsHandleCreated) BeginInvoke((Action)delegate { if (!IsDisposed && !_body.IsDisposed) _body.PerformLayout(); });
                }
            }
            finally { _fitting = false; }
        }
    }

    public abstract class DialogBase : Form
    {
        protected readonly MainForm App;

        protected DialogBase(MainForm app, string title)
        {
            App = app;
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            Icon = app.Icon;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape && !UI.DropDownOpen(this)) Close(); };
        }

        /// <summary>A form in a page would keep Tab to itself: after its last control comes the page's bar with Back.</summary>
        protected override bool ProcessTabKey(bool forward)
        {
            DialogPage page = DialogPage.Of(this);
            if (page == null) return base.ProcessTabKey(forward);
            return SelectNextControl(ActiveControl, forward, true, true, false) || page.SelectNextControl(this, forward, true, true, true);
        }

        /// <summary>The page is on top again after one opened from it closed: refill what that one may have changed.</summary>
        public virtual void Again() { }

        /// <summary>Whether something typed here isn't saved: closing asks about it first.</summary>
        protected virtual bool Unsaved { get { return false; } }
        /// <summary>Saves it, or throws what is wrong with it.</summary>
        protected virtual void SaveTyped() { }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || !Unsaved) return;
            if (App.Leaving || !App.Visible)   // the window itself is going, and nobody is looking: no question
            {
                try { SaveTyped(); } catch (Exception ex) { Log.Error("what was typed couldn't be saved", ex); }
                return;
            }
            bool save = Msg.Show(this, "Save what you changed here?", "Time Tracker", MessageBoxButtons.YesNo, MessageBoxIcon.Question, yes: "Save", no: "Don't save") == DialogResult.Yes;
            if (IsDisposed || !save) return;   // disposed: the window went under the question and has saved it. Its boxes are empty now: never save those
            try { SaveTyped(); }
            catch (Exception ex)
            {
                if (!App.Visible) { Log.Error("what was typed couldn't be saved", ex); return; }   // hidden under the question: nobody is looking
                Fail(ex); e.Cancel = true;
            }
        }

        protected void Place(int w, int h)
        {
            ClientSize = new Size(Theme.Px(w), Theme.Px(h));
            MinimumSize = Size;
            Rectangle wa = Screen.FromControl(App).WorkingArea;
            int x = App.Left + Math.Max(0, (App.Width - Width) / 2);
            int y = App.Top + Math.Max(0, (App.Height - Height) / 3);
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
            Location = new Point(x, y);
        }

        /// <summary>For a dialog whose middle scrolls by itself: as a page it may be this short (96-DPI px) before the page
        /// scrolls too, so a big window size doesn't put two scrollbars side by side. Call after <see cref="Place"/>.</summary>
        protected void LeastHeight(int h)
        {
            MinimumSize = new Size(MinimumSize.Width, Math.Min(MinimumSize.Height, Theme.Px(h) + Height - ClientSize.Height));
        }

        /// <summary>Resize to a remembered client size ("w,h" in 96-DPI px, from <see cref="SizeText"/>), kept
        /// within the default minimum and the screen, then centre on the main window again. Bad text is ignored.</summary>
        protected void RestoreSize(string saved)
        {
            Size s;
            if (!ParseSize(saved, out s)) return;
            Rectangle wa = Screen.FromControl(App).WorkingArea;
            Size chrome = Size - ClientSize;
            int w = Math.Max(MinimumSize.Width, Math.Min(Theme.Px(s.Width) + chrome.Width, wa.Width));
            int h = Math.Max(MinimumSize.Height, Math.Min(Theme.Px(s.Height) + chrome.Height, wa.Height));
            Size = new Size(w, h);
            int x = App.Left + Math.Max(0, (App.Width - Width) / 2);
            int y = App.Top + Math.Max(0, (App.Height - Height) / 3);
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
            Location = new Point(x, y);
        }

        /// <summary>The current client size as "w,h" in 96-DPI px, or null when minimised or maximised.</summary>
        protected string SizeText()
        {
            if (WindowState != FormWindowState.Normal) return null;
            return string.Format(Fmt.Inv, "{0},{1}",
                (int)Math.Round(ClientSize.Width / Theme.S), (int)Math.Round(ClientSize.Height / Theme.S));
        }

        public static bool ParseSize(string text, out Size size)
        {
            size = Size.Empty;
            if (string.IsNullOrEmpty(text)) return false;
            string[] p = text.Split(',');
            int w, h;
            if (p.Length != 2 || !int.TryParse(p[0], System.Globalization.NumberStyles.Integer, Fmt.Inv, out w)
                || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, Fmt.Inv, out h)) return false;
            if (w < 100 || h < 100 || w > 20000 || h > 20000) return false;
            size = new Size(w, h);
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected void Fail(Exception ex)
        {
            UserException ue = ex as UserException;
            if (ue != null) { Msg.Show(this, ue.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Log.Error("dialog action failed", ex);
            Msg.Show(this, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected static TableLayoutPanel Grid(int cols)
        {
            var t = new BlockGrid
            {
                Dock = DockStyle.Fill, ColumnCount = cols, Padding = new Padding(Theme.Px(18)), BackColor = Theme.Bg
            };
            return t;
        }
    }

    /// <summary>The Overview of a hub page (an app's or a category's): four facts, this year's calendar, the weekly
    /// rhythm, top websites and documents, all for that one thing (Service.GetAppOverview).</summary>
    public sealed class OverviewPanel : Panel
    {
        readonly MainForm _app;
        readonly string _noun;   // "app" or "category", for the empty texts
        AppOverview _overview;
        readonly KeyNumbers _facts = new KeyNumbers(4);
        readonly CalendarStrip _cal;
        RowStyle _calRow;
        readonly Label _calHead, _rhythmText;
        readonly RhythmGrid _rhythm;
        readonly SimpleList _sites, _docs;

        public AppOverview Overview { get { return _overview; } }
        public CalendarStrip Calendar { get { return _cal; } }
        public RhythmGrid RhythmView { get { return _rhythm; } }
        public SimpleList SitesList { get { return _sites; } }
        public SimpleList DocsList { get { return _docs; } }
        /// <summary>The four facts, "value text" each (for tests).</summary>
        public string FactsText { get { return _facts.Words; } }
        /// <summary>The best day: a link to it in the main window.</summary>
        public Label BestDayLink { get { return _facts.Number(2); } }

        public OverviewPanel(MainForm app, string noun)
        {
            _app = app; _noun = noun;
            // a scrolling panel with the content docked to its top: as wide as the panel, as tall as it needs
            Dock = DockStyle.Fill; AutoScroll = true; Margin = new Padding(0);
            HandleCreated += delegate { Theme.DarkControl(this); }; SlimScroll.Attach(this);   // a dark scrollbar in dark mode
            var p = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0), Padding = new Padding(0, 0, Theme.Px(4), 0) };
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            int row = 0;

            DialogUi.Link(BestDayLink, delegate { if (_overview != null && _overview.BestDay != null) _app.ShowDay(Fmt.ParseDay(_overview.BestDay.Day)); });
            p.Controls.Add(_facts, 0, row); p.SetColumnSpan(_facts, 2); row++;

            _calHead = Ui3.Head("");
            _calHead.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(6));
            p.Controls.Add(_calHead, 0, row); p.SetColumnSpan(_calHead, 2); row++;
            _cal = new CalendarStrip { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _cal.DayClicked += d => _app.ShowDay(d);
            // the strip's row follows its width (smaller squares, shorter strip)
            _cal.SizeChanged += delegate
            {
                int h = CalendarStrip.HeightFor(Math.Max(1, _cal.Width));
                if (_calRow != null && Math.Abs(_calRow.Height - h) > 0.5f) _calRow.Height = h;
            };
            p.Controls.Add(_cal, 0, row); p.SetColumnSpan(_cal, 2); row++;

            var rh = Ui3.Head("When you use it · last " + AppOverview.RhythmWeeks + " weeks");
            rh.Margin = new Padding(0, Theme.Px(16), 0, 0);
            p.Controls.Add(rh, 0, row); p.SetColumnSpan(rh, 2); row++;
            _rhythm = new RhythmGrid { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(6), 0, 0), BackColor = Theme.Bg, Height = Theme.Px(170) };
            p.Controls.Add(_rhythm, 0, row); p.SetColumnSpan(_rhythm, 2); row++;
            _rhythmText = DialogUi.Note("", DialogUi.PageWidth);
            _rhythmText.Margin = new Padding(0, Theme.Px(4), 0, 0);
            p.Controls.Add(_rhythmText, 0, row); p.SetColumnSpan(_rhythmText, 2); row++;

            var sitesHead = Ui3.Head("Top websites");
            sitesHead.Margin = new Padding(0, Theme.Px(16), Theme.Px(8), Theme.Px(4));
            var docsHead = Ui3.Head("Top documents");
            docsHead.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(4));
            p.Controls.Add(sitesHead, 0, row); p.Controls.Add(docsHead, 1, row); row++;
            _sites = new SimpleList("Website", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(8), 0), Height = Theme.Px(150) };
            _docs = new SimpleList("Document", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0), Height = Theme.Px(150) };
            p.Controls.Add(_sites, 0, row); p.Controls.Add(_docs, 1, row); row++;

            for (int i = 0; i < row; i++)
            {
                RowStyle rs = new RowStyle(SizeType.AutoSize);
                if (i == 2) { rs = new RowStyle(SizeType.Absolute, Theme.Px(110)); _calRow = rs; }
                if (i == 4) rs = new RowStyle(SizeType.Absolute, Theme.Px(176));
                if (i == row - 1) rs = new RowStyle(SizeType.Absolute, Theme.Px(150));
                p.RowStyles.Add(rs);
            }
            Controls.Add(p);
        }

        /// <summary>Fills in the overview of an app (its exe) or a category ("cat:Name"), for this year, in the category's colour.</summary>
        public void Load(string key, string category)
        {
            try { _overview = _app.Svc.GetAppOverview(key, _app.Svc.Today.Year); }
            catch (Exception ex) { Log.Error("overview failed", ex); return; }
            AppOverview o = _overview;
            DateTime today = _app.Svc.Today;
            _facts.Set(0, Fmt.Dur(o.Total), o.FirstDay == null ? "in total" : "since " + Fmt.ShortDay(Fmt.ParseDay(o.FirstDay), today));
            _facts.Set(1, o.DaysUsed.ToString(CultureInfo.CurrentCulture), o.DaysUsed == 1 ? "day used" : "days used");
            if (o.BestDay == null) _facts.Set(2, "\u2014", "busiest day");
            else _facts.Set(2, Fmt.Dur(o.BestDay.Seconds), "busiest day, " + Fmt.ShortDay(Fmt.ParseDay(o.BestDay.Day), today), "busiest day");
            BestDayLink.Cursor = o.BestDay != null ? Cursors.Hand : Cursors.Default;
            if (o.LongestSession == null) _facts.Set(3, "\u2014", "longest session");
            else _facts.Set(3, Fmt.Dur(o.LongestSession.Length), "longest session, " + Fmt.ShortDay(Fmt.ParseDay(o.LongestSessionDay), today), "longest session");

            _calHead.Text = today.Year.ToString(CultureInfo.InvariantCulture);
            _cal.Tint = _rhythm.Tint = _app.CategoryColor(category);
            _cal.SetData(o.Year, 0);
            _rhythm.Data = o.Rhythm;
            _rhythm.Invalidate();
            _rhythmText.Text = o.Rhythm == null ? "" : DialogUi.Unbroken(o.Rhythm.Facts(""));

            FillNames(_sites, o.Sites, "No websites recorded for this " + _noun + ".", StatKeys.Site);
            FillNames(_docs, o.Docs, "No documents recorded for this " + _noun + ".", StatKeys.Doc);
        }

        void FillNames(SimpleList list, List<NameTime> items, string empty, string kind)
        {
            list.EmptyText = empty;
            var rows = new List<string[]>(); var keys = new List<string>();
            for (int i = 0; i < items.Count && i < 30; i++) { rows.Add(new[] { Fmt.Clip(items[i].Name, 60), Fmt.Dur(items[i].Seconds) }); keys.Add(items[i].Name); }
            list.SetRows(rows, keys);
            Dictionary<string, bool> marks = _app.Svc.SpicyMarksNow();   // the pepper (CoreSpicy.cs): by the full name, the row may be clipped
            list.Pepper = _app.Svc.SpicyOn ? (Func<ListViewItem, bool>)(it => Service.IsSpicyName(marks, kind, (string)it.Tag)) : null;
        }
    }

    /// <summary>A category's hub (a double-click or "Details…" on its row in the Categories view): how many apps and
    /// how much time, its daily limit, and the same Overview an app has. Its apps are one click away.</summary>
    public sealed class CategoryDialog : DialogBase
    {
        readonly string _key;
        readonly Label _sub;
        readonly TextBox _limit;
        readonly Label _limHint;
        string _limitWas = "";
        protected override bool Unsaved { get { return _limit.Text.Trim() != _limitWas; } }
        protected override void SaveTyped() { App.Svc.SetLimit(_key, _limit.Text.Trim()); App.RefreshAll(true, false); }
        readonly OverviewPanel _ov;
        public string Key { get { return _key; } }
        public AppOverview Overview { get { return _ov.Overview; } }
        public OverviewPanel Panel { get { return _ov; } }
        public TextBox LimitBox { get { return _limit; } }

        public CategoryDialog(MainForm app, string catKey) : base(app, Categories.NameOf(catKey))
        {
            _key = Categories.KeyOf(Categories.NameOf(catKey));
            var g = Grid(3);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _sub = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _sub.Margin = new Padding(0, 0, 0, Theme.Px(4));
            g.Controls.Add(_sub, 0, 0); g.SetColumnSpan(_sub, 3);

            // its daily limit (all its apps together), the same box the app hub has
            g.Controls.Add(UI.FieldLabel("Daily limit", Theme.Px(8)), 0, 1);
            var limBox = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0), Anchor = AnchorStyles.Left });
            _limit = UI.MakeTextBox(Theme.Px(84), "e.g. 2h");
            _limit.AccessibleName = "Daily limit";
            _limit.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _limit.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveLimit(); } };
            _limHint = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _limHint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            limBox.Controls.Add(_limit); limBox.Controls.Add(_limHint);
            g.Controls.Add(limBox, 1, 1);
            var save = UI.MakeButton("Save", delegate { SaveLimit(); }, true);
            save.Margin = new Padding(0, Theme.Px(8), 0, 0);
            g.Controls.Add(save, 2, 1);

            _ov = new OverviewPanel(app, "category") { Margin = new Padding(0, Theme.Px(12), 0, 0) };
            g.Controls.Add(_ov, 0, 2); g.SetColumnSpan(_ov, 3);

            var apps = UI.MakeButton("Show its apps", delegate { App.ClosePages(); App.ShowCategory(_key); }, false);
            Control buttons = DialogUi.Buttons(apps, UI.MakeButton("Close", delegate { Close(); }, false));
            g.Controls.Add(buttons, 0, 3); g.SetColumnSpan(buttons, 3);

            for (int i = 0; i < 4; i++) g.RowStyles.Add(i == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
            Fill();
            Place(560, 700);
            LeastHeight(440);
        }

        void Fill()
        {
            string name = Categories.NameOf(_key);
            List<CategoryApp> apps = App.Svc.AppsInCategory(name, null, null);
            _ov.Load(_key, name);
            double total = _ov.Overview != null ? _ov.Overview.Total : 0;
            _sub.Text = "Category · " + apps.Count + (apps.Count == 1 ? " app" : " apps") + " · " + Fmt.Dur(total) + " in total";
            double lim;
            _limit.Text = _limitWas = App.Svc.Store.GetLimits().TryGetValue(_key, out lim) ? Fmt.Dur(lim) : "";
            _limHint.Text = DialogUi.LimitHint(App.Svc.DayLimitsText(_key), "For all its apps together. Leave empty for no limit.");
        }

        void SaveLimit()
        {
            try { App.Svc.SetLimit(_key, _limit.Text.Trim()); Fill(); App.RefreshAll(true, false); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    public sealed class AppDialog : DialogBase
    {
        readonly string _exe;
        AppDetail _detail;
        TextBox _name, _day, _dur, _limit;
        ComboBox _cat;
        Label _sub, _hint;
        SimpleList _days, _titles;
        // the hub: Overview (this app's calendar, rhythm, records, sites and documents) | Time per day | Window titles
        static readonly string[] TabNames = { "Overview", "Time per day", "Window titles" };
        readonly Segmented _tabs;
        readonly Control[] _panels = new Control[3];
        OverviewPanel _ov;   // the Overview tab, shared with a category's hub
        Button _ignore;
        Label _limHint;
        MilestoneBar _milestone;
        public MilestoneBar Milestone { get { return _milestone; } }   // for tests
        public TextBox NameBox { get { return _name; } }
        public TextBox LimitBox { get { return _limit; } }
        public bool CategoryWasAuto { get { return _detail.CategoryIsAuto; } }
        public int Tab { get { return _tabs.Selected; } }
        public AppOverview Overview { get { return _ov.Overview; } }
        public CalendarStrip Calendar { get { return _ov.Calendar; } }
        public RhythmGrid RhythmView { get { return _ov.RhythmView; } }
        public SimpleList SitesList { get { return _ov.SitesList; } }
        public SimpleList DaysList { get { return _days; } }
        /// <summary>The Overview's four facts, "value text" each (for tests).</summary>
        public string FactsText { get { return _ov.FactsText; } }
        /// <summary>The best day: a link to it in the main window.</summary>
        public Label BestDayLink { get { return _ov.BestDayLink; } }

        public AppDialog(MainForm app, string exe) : base(app, "App details")
        {
            _exe = exe;
            var g = Grid(3);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // name row
            g.Controls.Add(UI.FieldLabel("Name", 0), 0, 0);
            _name = UI.MakeTextBox(100);
            _name.Dock = DockStyle.Fill;
            _name.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            _name.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            g.Controls.Add(_name, 1, 0);
            g.SetColumnSpan(_name, 2);

            _sub = UI.MakeLabel(exe, Theme.Small, Theme.Muted);
            _sub.Margin = new Padding(Theme.Px(8) + Theme.FieldPad - Theme.Px(4), Theme.Px(2), 0, 0);   // its text under the name's (a label adds a little room itself)
            // the exe and total, with the progress to the next hour milestone under it
            var subBox = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Margin = new Padding(0) };
            subBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _milestone = new MilestoneBar { Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0) };
            subBox.Controls.Add(_sub, 0, 0); subBox.Controls.Add(_milestone, 0, 1);
            g.Controls.Add(subBox, 1, 1);
            g.SetColumnSpan(subBox, 2);

            // category row
            g.Controls.Add(UI.FieldLabel("Category", Theme.Px(10)), 0, 2);
            _cat = new ThemedCombo
            {
                DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat, BackColor = Theme.Input, ForeColor = Theme.Fg,
                Font = Theme.Base, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(8), Theme.Px(10), 0, 0), MaxLength = 30
            };
            _cat.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            g.Controls.Add(_cat, 1, 2);
            g.SetColumnSpan(_cat, 2);

            // daily limit row
            g.Controls.Add(UI.FieldLabel("Daily limit", Theme.Px(8)), 0, 3);   // label, box and Save share one centre line
            var limBox = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0), Anchor = AnchorStyles.Left });
            _limit = UI.MakeTextBox(Theme.Px(84), "e.g. 2h");
            _limit.AccessibleName = "Daily limit";
            _limit.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _limit.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAll(); } };
            _limHint = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _limHint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            limBox.Controls.Add(_limit); limBox.Controls.Add(_limHint);
            g.Controls.Add(limBox, 1, 3);
            // one Save for the name, category and limit (Enter in any of them does the same)
            var saveLim = UI.MakeButton("Save", delegate { SaveAll(); }, true);
            saveLim.Margin = new Padding(0, Theme.Px(8), 0, 0);
            g.Controls.Add(saveLim, 2, 3);

            // the switch between the three views; each is a panel in one cell, so only one shows
            _tabs = new Segmented(TabNames) { Anchor = AnchorStyles.Left, Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(10)) };
            _tabs.Picked += i => ShowTab(i);
            g.Controls.Add(_tabs, 0, 4);
            g.SetColumnSpan(_tabs, 3);
            var host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _ov = new OverviewPanel(app, "app");
            _panels[0] = _ov;
            _panels[1] = BuildDays(app);
            _titles = new SimpleList("Title", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0), EmptyText = "No window titles recorded for this app." };
            _panels[2] = _titles;
            foreach (Control c in _panels) host.Controls.Add(c);
            g.Controls.Add(host, 0, 5);
            g.SetColumnSpan(host, 3);

            // bottom row
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(16), 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var bl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _ignore = UI.MakeButton("Stop tracking", delegate { ToggleIgnore(); }, false);
            bl.Controls.Add(_ignore);
            bl.Controls.Add(UI.MakeButton("Delete all its data…", delegate { DeleteAll(); }, false));
            var close = UI.MakeButton("Close", delegate { Close(); }, false);
            close.Margin = new Padding(0);
            bottom.Controls.Add(bl, 0, 0); bottom.Controls.Add(close, 1, 0);
            g.Controls.Add(bottom, 0, 6);
            g.SetColumnSpan(bottom, 3);

            for (int i = 0; i < 7; i++)
                g.RowStyles.Add(i == 5 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(g);

            LoadDetail();
            Place(560, 760);
            LeastHeight(500);
            ShowTab(0);
        }

        /// <summary>Show Overview (0), Time per day (1) or Window titles (2).</summary>
        public void ShowTab(int i)
        {
            if (i < 0 || i >= _panels.Length) return;
            _tabs.Selected = i;
            for (int k = 0; k < _panels.Length; k++) _panels[k].Visible = k == i;
            if (i == 1 && IsHandleCreated && Visible) _dur.Focus();
        }

        /// <summary>Puts the cursor in the daily limit box (the row menu's "Set daily limit…").</summary>
        public void FocusLimit()
        {
            ShowTab(0);
            if (IsHandleCreated) { _limit.Focus(); _limit.SelectAll(); }
        }

        Control BuildDays(MainForm app)
        {
            var p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0) };
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _days = new SimpleList("Day", "Time") { Dock = DockStyle.Fill, Margin = new Padding(0), EmptyText = "No time recorded for this app." };
            _days.SelectedIndexChanged += delegate { PickDay(); };
            p.Controls.Add(_days, 0, 0);

            // edit row
            var edit = UI.CentreRow(new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(10), 0, 0), Dock = DockStyle.Fill });
            var l1 = UI.MakeLabel("Day", Theme.Base, Theme.Fg); l1.Margin = new Padding(0, Theme.Px(4), Theme.Px(6), 0);
            _day = UI.MakeTextBox(Theme.Px(100)); _day.Text = Fmt.Iso(app.Svc.Today); _day.Margin = new Padding(0, 0, Theme.Px(12), 0);
            var l2 = UI.MakeLabel("Time", Theme.Base, Theme.Fg); l2.Margin = new Padding(0, Theme.Px(4), Theme.Px(6), 0);
            _dur = UI.MakeTextBox(Theme.Px(84)); _dur.Margin = new Padding(0, 0, Theme.Px(8), 0);
            _dur.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SetTime(); } };
            var set = UI.MakeButton("Set", delegate { SetTime(); }, false);
            var delDay = UI.MakeButton("Delete day", delegate { DeleteDay(); }, false);
            edit.Controls.Add(l1); edit.Controls.Add(_day); edit.Controls.Add(l2); edit.Controls.Add(_dur);
            edit.Controls.Add(set); edit.Controls.Add(delDay);
            p.Controls.Add(edit, 0, 1);

            _hint = UI.MakeLabel("Day as YYYY-MM-DD. Time like 1h 30m, 90m or 1:30. Pick a day above to fill these in.", Theme.Small, Theme.Muted);
            _hint.Margin = new Padding(0, Theme.Px(4), 0, 0);
            p.Controls.Add(_hint, 0, 2);
            p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return p;
        }

        void LoadDetail()
        {
            // a button here (Stop tracking, Set time) fills the page again: what is typed but not saved stays
            string typedName = NameTyped ? _name.Text : null, typedCat = CatTyped ? _cat.Text : null, typedLimit = LimitTyped ? _limit.Text : null;
            _detail = App.Svc.GetAppDetail(_exe, null, null);
            Text = _detail.Name;
            _name.Text = typedName ?? _detail.Name;
            _sub.Text = _exe + (_detail.Ignored ? " · not tracked" : "");
            int prevMs, nextMs;
            double msTotal = App.Svc.AppMilestone(_exe, out prevMs, out nextMs);
            _milestone.Set(msTotal, prevMs, nextMs);

            string auto = AutoCat + " (" + _detail.AutoCategory + ")";
            _cat.Items.Clear();
            _cat.Items.Add(auto);
            foreach (string c in App.Svc.AllCategories()) _cat.Items.Add(c);
            _cat.Text = typedCat ?? (_detail.CategoryIsAuto ? auto : _detail.Category);
            _cat.Select(0, 0);   // setting the text selects it all
            _limit.Text = typedLimit ?? (_detail.LimitSeconds.HasValue ? Fmt.Dur(_detail.LimitSeconds.Value) : "");
            _limHint.Text = DialogUi.LimitHint(_detail.DayLimits, "Leave empty for no limit.");

            var rows = new List<string[]>(); var keys = new List<string>();
            for (int i = 0; i < _detail.Days.Count && i < 730; i++)
            {
                DayTotal d = _detail.Days[i];
                rows.Add(new[] { Fmt.DayLabel(Fmt.ParseDay(d.Day), true), Fmt.Dur(d.Seconds) });
                keys.Add(d.Day);
            }
            _days.SetRows(rows, keys);

            var tr = new List<string[]>();
            for (int i = 0; i < _detail.Titles.Count && i < 50; i++)
                tr.Add(new[] { Fmt.Clip(_detail.Titles[i].Title, 90), Fmt.Dur(_detail.Titles[i].Seconds) });
            _titles.SetRows(tr, null);
            _ov.Load(_exe, _detail.Category);
            _ignore.Text = _detail.Ignored ? "Track again" : "Stop tracking";
        }

        const string AutoCat = "Automatic";

        // what is typed in a box but not saved yet (false before the first load)
        bool NameTyped { get { return _detail != null && _name.Text.Trim() != _detail.Name; } }
        bool CatAuto { get { string c = _cat.Text.Trim(); return c.Length == 0 || c.StartsWith(AutoCat, StringComparison.OrdinalIgnoreCase); } }
        bool CatTyped { get { return _detail != null && (CatAuto != _detail.CategoryIsAuto || (!CatAuto && _cat.Text.Trim() != _detail.Category)); } }
        bool LimitTyped { get { return _detail != null && _limit.Text.Trim() != (_detail.LimitSeconds.HasValue ? Fmt.Dur(_detail.LimitSeconds.Value) : ""); } }

        bool _deleted;
        protected override bool Unsaved { get { return !_deleted && (NameTyped || CatTyped || LimitTyped); } }
        protected override void SaveTyped()
        {
            if (NameTyped) App.Svc.Rename(_exe, _name.Text);
            if (CatTyped) App.Svc.SetCategory(_exe, CatAuto ? "" : _cat.Text.Trim());
            if (LimitTyped) App.Svc.SetLimit(_exe, _limit.Text.Trim());
            App.RefreshAll(true, false);
        }

        /// <summary>Saves whichever of the name, category and limit differ from what is stored.</summary>
        public void SaveAll()
        {
            try
            {
                SaveTyped();
                _detail = null;   // saved: every box is filled again
                LoadDetail();
            }
            catch (Exception ex)
            {
                Fail(ex);
                App.RefreshAll(true, false);   // an earlier field may have been saved; what was typed stays for a retry
            }
        }

        void PickDay()
        {
            if (_days.SelectedItems.Count == 0) return;
            ListViewItem it = _days.SelectedItems[0];
            _day.Text = (string)it.Tag;
            _dur.Text = it.SubItems[1].Text;
        }

        void Changed()
        {
            LoadDetail();
            App.RefreshAll(true, false);
        }

        void SetTime()
        {
            string day = _day.Text.Trim(), text = _dur.Text.Trim();
            if (text.Length == 0) { Msg.Show(this, "Enter a time, for example 1h 30m.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            try
            {
                App.Svc.SetUsage(_exe, day, text);
                Changed();
                foreach (ListViewItem it in _days.Items)
                    if ((string)it.Tag == day) { it.Selected = true; it.EnsureVisible(); break; }
            }
            catch (Exception ex) { Fail(ex); }
        }

        void DeleteDay()
        {
            string day = _day.Text.Trim();
            DateTime d;
            if (!Fmt.TryParseDay(day, out d))
            {
                Msg.Show(this, "Bad day \"" + day + "\". Use YYYY-MM-DD.", "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (Msg.Show(this, "Delete " + _detail.Name + " time on " + Fmt.DayLabel(d, true) + "?", "Delete day",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, "Delete", "Cancel") != DialogResult.Yes) return;
            try { App.Svc.DeleteUsage(_exe, day); _dur.Text = ""; Changed(); }
            catch (Exception ex) { Fail(ex); }
        }

        void ToggleIgnore()
        {
            try { App.Svc.SetIgnored(_exe, !_detail.Ignored); Changed(); }
            catch (Exception ex) { Fail(ex); }
        }

        void DeleteAll()
        {
            if (Msg.Show(this, "Delete ALL recorded time for " + _detail.Name + "?\n\n" + DialogUi.BeforeDeleteNote, "Delete data",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, "Delete", "Cancel") != DialogResult.Yes) return;
            try { App.Svc.DeleteUsage(_exe, null); _deleted = true; App.RefreshAll(true, false); Close(); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    static class DialogUi
    {
        /// <summary>The text beside an app's or category's limit box: when weekdays or weekends have a limit of their own, that
        /// one, since it replaces what the box sets.</summary>
        public static string LimitHint(string dayLimits, string usual)
        {
            return dayLimits.Length == 0 ? usual : "but " + dayLimits + " (Tools > Daily limits)";
        }

        /// <summary>Said before deleting data: the copy <see cref="Service.ClearAll"/> and deleting an app make first.</summary>
        public const string BeforeDeleteNote = "A \"before delete\" copy is saved first: Settings > Data > Backups can bring it back.";

        /// <summary>How wide the note at the top of a page runs before it wraps: the same on every page, and it fits
        /// the narrowest the main window goes.</summary>
        public static int PageWidth { get { return Theme.Px(640); } }

        public static Label Note(string text, int maxWidthPx)
        {
            var l = UI.MakeLabel(text, Theme.Small, Theme.Muted);
            l.MaximumSize = new Size(maxWidthPx, 0);
            return l;
        }

        public static TableLayoutPanel Buttons(Control left, Button close)
        {
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, Theme.Px(14), 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            if (left != null) bottom.Controls.Add(left, 0, 0);
            close.Margin = new Padding(0);
            bottom.Controls.Add(close, 1, 0);
            return bottom;
        }

        /// <summary>Label/value rows for the records and recap windows, each on a block of its own in a <see cref="BlockGrid"/>.
        /// Returns the value's label (to make it a <see cref="Link"/>).</summary>
        public static Label Fact(TableLayoutPanel g, ref int row, string label, string value)
        {
            var l = UI.MakeLabel(label, Theme.Base, Theme.Muted);
            l.Margin = new Padding(Theme.Px(10), Theme.Px(5), Theme.Px(16), Theme.Px(5));
            var v = UI.MakeLabel(value, Theme.BaseBold, Theme.Fg);
            v.Margin = new Padding(0, Theme.Px(5), Theme.Px(10), Theme.Px(5));
            var blocks = g as BlockGrid;
            if (blocks != null) blocks.Blocks.Add(row);
            g.Controls.Add(l, 0, row); g.Controls.Add(v, 1, row);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row++;
            return v;
        }

        /// <summary>A sentence whose hours never end up on two lines ("9 / AM").</summary>
        public static string Unbroken(string text) { return text.Replace(" AM", "\u00a0AM").Replace(" PM", "\u00a0PM"); }

        /// <summary>Make a label act as a link (a day that opens in the main window): the hand cursor, the accent colour
        /// under the mouse, and a click.</summary>
        public static void Link(Label l, Action click)
        {
            Color normal = l.ForeColor;
            l.Cursor = Cursors.Hand;
            l.MouseEnter += delegate { l.ForeColor = Theme.Accent; };
            l.MouseLeave += delegate { l.ForeColor = normal; };
            l.Click += (o, e) => { if (UI.LeftClick(e)) click(); };
        }

    }

    /// <summary>A page's key numbers in a row, each over a small caption and as wide as its text needs. With little room they
    /// stand closer; then captions take their brief form (no date, no category), the last one first.</summary>
    public sealed class KeyNumbers : Panel
    {
        readonly Label[] _number, _caption;
        readonly string[] _full, _brief;
        bool _placing = true;   // until every label is there

        public KeyNumbers(int count)
        {
            _number = new Label[count]; _caption = new Label[count]; _full = new string[count]; _brief = new string[count];
            for (int i = 0; i < count; i++)
            {
                Controls.Add(_number[i] = UI.MakeLabel("", Theme.Mid, Theme.Fg));
                Controls.Add(_caption[i] = UI.MakeLabel("", Theme.Small, Theme.Muted));
                _full[i] = _brief[i] = "";
            }
            Dock = DockStyle.Fill; Margin = new Padding(0);
            Height = count == 0 ? 0 : _number[0].PreferredHeight + _caption[0].PreferredHeight;
            _placing = false;
        }

        /// <summary>A number's label, to make it a <see cref="DialogUi.Link"/>.</summary>
        public Label Number(int i) { return _number[i]; }
        /// <summary>"number caption" each, with every date (for tests).</summary>
        public string Words { get { var l = new List<string>(); for (int i = 0; i < _number.Length; i++) l.Add(_number[i].Text + " " + _full[i]); return string.Join(" | ", l.ToArray()); } }

        /// <summary>One number and its caption; <paramref name="brief"/>: what the caption says when there is too little room (null: the same).</summary>
        public void Set(int i, string number, string caption, string brief = null)
        {
            _number[i].Text = number; _full[i] = caption; _brief[i] = brief ?? caption;
            PerformLayout();
        }

        int Need(int gap)
        {
            int w = gap * (_number.Length - 1);
            for (int i = 0; i < _number.Length; i++) w += Math.Max(_number[i].PreferredWidth, _caption[i].PreferredWidth);
            return w;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_placing) return;
            _placing = true;
            try
            {
                int near = Theme.Px(14), wide = Theme.Px(28);
                for (int i = 0; i < _caption.Length; i++) _caption[i].Text = _full[i];
                for (int i = _caption.Length - 1; i >= 0 && Need(near) > Width; i--) _caption[i].Text = _brief[i];
                int gap = Need(wide) <= Width ? wide : near, x = 0;
                for (int i = 0; i < _number.Length; i++)
                {
                    _number[i].Location = new Point(x, 0);
                    _caption[i].Location = new Point(x, _number[i].PreferredHeight);
                    x += Math.Max(_number[i].PreferredWidth, _caption[i].PreferredWidth) + gap;
                }
            }
            finally { _placing = false; }
        }
    }

    /// <summary>
    /// The shape of the small Insights lists: a note, an optional period switch (<see cref="RangePicker"/>: it opens on the
    /// main window's period), a list (or a line saying there's nothing yet) and Close. A subclass passes its columns and
    /// fills the list in <see cref="Fill"/>; it calls <see cref="Refill"/> and Place at the end of its constructor.
    /// </summary>
    public abstract class ListDialog : DialogBase
    {
        readonly RangePicker _range;   // null: no period switch
        readonly SimpleList _list;

        public SimpleList List { get { return _list; } }
        /// <summary>What the page says while the list is empty, "" when it isn't.</summary>
        public string EmptyText { get { return _list.Items.Count == 0 ? _list.EmptyText ?? "" : ""; } }

        protected ListDialog(MainForm app, string title, string note, bool periods, string[] columns, int[] widths, string emptyText, string emptyIcon = null)
            : base(app, title)
        {
            var g = Grid(1);
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.Controls.Add(DialogUi.Note(note, DialogUi.PageWidth), 0, 0);
            if (periods)
            {
                _range = new RangePicker(app) { Margin = new Padding(0, Theme.Px(10), 0, 0) };
                _range.Changed += Refill;
            }
            g.Controls.Add(_range != null ? (Control)_range : new Label { AutoSize = true, Margin = new Padding(0) }, 0, 1);   // keeps the rows in place
            _list = new SimpleList(columns, widths) { EmptyText = emptyText, EmptyIcon = emptyIcon, Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(10), 0, 0) };
            g.Controls.Add(_list, 0, 2);
            g.Controls.Add(DialogUi.Buttons(null, UI.MakeButton("Close", delegate { Close(); }, false)), 0, 3);
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize)); g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            g.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(g);
        }

        /// <summary>Show the period at this index of <see cref="Period.All"/> (ignored without a switch). The main window
        /// stays as it is: only a click on the switch moves it.</summary>
        public void Pick(int range)
        {
            if (_range != null) _range.SetPeriod(Period.All[Math.Max(0, Math.Min(range, Period.All.Length - 1))].Key);
            Refill();
        }

        /// <summary>The period switch (null without one).</summary>
        public RangePicker Range { get { return _range; } }

        /// <summary>Fill the list again for the period shown.</summary>
        protected void Refill()
        {
            if (_range == null) Fill(null, null);
            else Fill(_range.Start, _range.End);
        }

        /// <summary>Fill the list for these days (start null: from the first day; both null without a switch), through
        /// <see cref="SetRows"/>.</summary>
        protected abstract void Fill(string start, string end);

        /// <summary>The rows (keys: one per row, or null); none shows the empty text instead.</summary>
        protected void SetRows(List<string[]> rows, List<string> keys) { _list.SetRows(rows, keys); }
    }

    /// <summary>
    /// The Today / 7 days / 30 days / All time switch for the stats pages: the same pill as everywhere else. One period
    /// across the app: it opens on the main window's period (a past day the main window shows: no pill lit, the day
    /// beside it), and a click on it moves the main window too, so Back shows the same period.
    /// </summary>
    public sealed class RangePicker : FlowLayoutPanel
    {
        readonly MainForm _app;
        readonly Segmented _seg;
        readonly Label _dayLabel;
        DateTime _day;
        /// <summary>A <see cref="Period"/> key, or "day": the past day the main window showed when the page opened.</summary>
        public string Mode { get; private set; }
        /// <summary>Raised when the user picks a period (not when it is set in code).</summary>
        public event Action Changed;

        public RangePicker(MainForm app)
        {
            _app = app;
            AutoSize = true; WrapContents = false; Margin = new Padding(0, 0, 0, Theme.Px(10));
            _seg = new Segmented(Period.Labels()) { Margin = new Padding(0) };
            _dayLabel = UI.MakeLabel("", Theme.Base, Theme.Fg);
            _dayLabel.Visible = false;
            _seg.SizeChanged += delegate { PlaceDay(); };
            _seg.Picked += delegate(int i)
            {
                SetPeriod(Period.All[i].Key);
                _app.PickRange(Mode);
                var h = Changed; if (h != null) h();
            };
            Controls.Add(_seg);
            Controls.Add(_dayLabel);
            string m = app.Mode;
            _day = app.Day;
            Mode = m == "day" ? "day" : Period.IndexOf(m) >= 0 ? m : Period.All[0].Key;
            ShowMode();
        }

        /// <summary>Show this period (a <see cref="Period"/> key) without moving the main window.</summary>
        public void SetPeriod(string key)
        {
            if (Period.IndexOf(key) < 0) throw new ArgumentException("no period " + key);
            Mode = key;
            ShowMode();
        }

        /// <summary>The pill itself (tests click it with Pick).</summary>
        public Segmented Switch { get { return _seg; } }

        /// <summary>Where the period shown sits in <see cref="Period.All"/>; -1 for a past day.</summary>
        public int Index { get { return Period.IndexOf(Mode); } }

        // the day sits beside the pill, centred on it
        void PlaceDay() { _dayLabel.Margin = new Padding(Theme.Px(14), Math.Max(0, (_seg.Height - _dayLabel.PreferredHeight) / 2), 0, 0); }

        void ShowMode()
        {
            bool day = Mode == "day";
            _seg.Selected = day ? -1 : Period.IndexOf(Mode);
            _dayLabel.Text = day ? Fmt.DayLabel(_day, _day.Year != _app.Svc.Today.Year) : "";
            _dayLabel.Visible = day;
            PlaceDay();
        }

        public string Start { get { return Mode == "day" ? Fmt.Iso(_day) : Period.Find(Mode).Start(_app.Svc.Today); } }
        public string End { get { return Mode == "day" ? Fmt.Iso(_day) : Period.Find(Mode).End(_app.Svc.Today); } }
    }

    static class Ui3
    {
        public static Label Head(string text)
        {
            var l = UI.MakeLabel(text, Theme.Head, Theme.Fg);
            l.Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(4));
            return l;
        }

        public static ThemedCombo Combo(bool editable, int widthPx)
        {
            return new ThemedCombo
            {
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Width = widthPx, MaxDropDownItems = 16,
                Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0)
            };
        }

        public static string Count(double v) { return Math.Round(v).ToString("#,0", CultureInfo.CurrentCulture); }

        public static string Distance(double mm)
        {
            if (RegionInfo.CurrentRegion.IsMetric) return mm >= 1e6 ? (mm / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + " km" : Count(mm / 1000) + " m";
            double ft = mm / 304.8;
            return ft >= 5280 ? (ft / 5280).ToString("0.00", CultureInfo.CurrentCulture) + " miles" : Count(ft) + " ft";
        }

        /// <summary>Sequential colour (one hue, light to dark) for heatmaps.</summary>
        public static Color Heat(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Theme.Blend(Theme.Accent, Theme.Bg, 0.10 + 0.90 * t);
        }
    }

}
