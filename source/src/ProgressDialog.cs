using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>The player card: level ring, title, XP, streak, hours, top app, the three highest badges and the three
    /// newest. Also saved as a PNG.</summary>
    public sealed class PlayerCardPanel : Control
    {
        PlayerCard _card;
        GameState _state;

        public PlayerCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = PreferredHeight();
            _xp = new Motion(this, Spring.Progress, 0, delegate { foreach (Rectangle r in _fills) Invalidate(r); });   // not the whole card, 60 times while the page comes
        }

        readonly Motion _xp;   // how full the ring and the bar are
        readonly Rectangle[] _fills = new Rectangle[2];   // where those two were last painted
        /// <summary>The page opens: the ring and the bar fill up from nothing.</summary>
        public void GrowIn() { if (_state != null) _xp.Run(0, _state.LevelFraction); }

        public PlayerCard Card { get { return _card; } }
        /// <summary>The card frame (a Reward key of kind "frame", checked against the level).</summary>
        public string Frame = "plain";

        public static int PreferredHeight()
        {
            int bh = TextRenderer.MeasureText("Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            int mh = TextRenderer.MeasureText("Ag", Theme.Mid, Size.Empty, GamePaint.Flags).Height;
            return TopPad + mh + Theme.Px(1) + sh + Theme.Px(5) + BarH + Gap + bh + sh + Gap + Medal + RowGap + (Medal + NameLine(bh) + sh) / 2 + Theme.Px(12);
        }

        // the card's measures down the page, for PreferredHeight and PaintCard: the margin, the XP bar, the space around the stats,
        // and the badge rows (a medal and the space between two rows). The two lines of text beside a medal are taller than it: the
        // margin under the last row counts from them
        static int TopPad { get { return Theme.Px(16); } }
        static int BarH { get { return Theme.Px(7); } }
        static int Gap { get { return Theme.Px(10); } }
        static int Medal { get { return Theme.Px(28); } }
        static int RowGap { get { return Theme.Px(18); } }
        static int NameLine(int bh) { return bh - Theme.Px(1); }   // a name and its tier close together, so the rows stand apart

        public void SetCard(PlayerCard card, GameState state)
        {
            _card = card; _state = state;
            if (state != null) _xp.To(state.LevelFraction);
            if (_tipKey != null) HoverTip.Set(this, TipFor(_tipKey));   // filled again every few seconds: the card under the mouse follows
            Invalidate();
        }

        // hover: where each part of the card was last painted on the control, with a key for its text (TipFor)
        readonly List<KeyValuePair<Rectangle, string>> _zones = new List<KeyValuePair<Rectangle, string>>();
        string _tipKey;

        protected override void OnPaint(PaintEventArgs e)
        {
            _zones.Clear();
            PaintCard(e.Graphics, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), Theme.Bg, _zones, _xp.Part);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _tipKey = KeyAt(e.Location);
            HoverTip.Set(this, _tipKey == null ? null : TipFor(_tipKey));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _tipKey = null;
        }

        string KeyAt(Point p)
        {
            foreach (var z in _zones) if (z.Key.Contains(p)) return z.Value;
            return null;
        }

        /// <summary>The hover text at a point on the control, or null (for tests: the card must have been painted).</summary>
        public string TipAt(Point p) { string k = KeyAt(p); return k == null ? null : TipFor(k); }
        /// <summary>The parts of the card that have hover text, where they were last painted (for tests).</summary>
        public List<KeyValuePair<Rectangle, string>> Zones { get { return _zones; } }

        /// <summary>What a part of the card says on hover: the level, title, streak, hours, top app, badge count, or a medal
        /// (the same text as its card in the badge list).</summary>
        public string TipFor(string key)
        {
            if (_card == null || _state == null) return null;
            switch (key)
            {
                case "level": return GamePaint.LevelTip(_state);
                case "title":
                {
                    string rank = Game.Rank(_state.Level);
                    string word = _card.Title.StartsWith(rank + " ", StringComparison.Ordinal) ? _card.Title.Substring(rank.Length + 1) : null;
                    string why = word == null ? "" : word == _card.HabitTitle ? "; \"" + word + "\" is from where your time went in the last 30 days"
                               : "; \"" + word + "\" is the title you picked";
                    return "Your title: " + _card.Title + "\n\"" + rank + "\" grows with your level" + why
                         + ".\nTitles you unlock are under Customise";
                }
                case "streak": return GamePaint.StreakTip(_state);
                case "tracked":
                    return Fmt.Dur(_card.TotalSeconds) + " tracked in all"
                         + (_card.Since != null ? "\nSince " + Fmt.ShortDay(Fmt.ParseDay(_card.Since), _card.Today) : "");
                case "top":
                    if (_card.TopApp == null) return "Your most used app shows here once something is tracked.";
                    return "Your most used app: " + _card.TopApp + "\n" + Fmt.Dur(_card.TopAppSeconds) + " in all"
                         + (_card.TotalSeconds > 0 ? ", " + Math.Round(100 * _card.TopAppSeconds / _card.TotalSeconds) + "% of everything tracked" : "");
                case "badges":
                    return _card.BadgesEarned + " of " + _card.BadgesTotal + " badges earned"
                         + "\nEvery badge is in the list below: hover one for its tiers.";
            }
            if (key.StartsWith("badge|", StringComparison.Ordinal))
            {
                string family = key.Substring(6);
                var tiers = _state.Badges.FindAll(b => b.Family == family);
                if (tiers.Count > 0) return BadgeGrid.FamilyTip(BadgeGrid.Group(tiers)[0], _card.Today);
            }
            return null;
        }

        /// <summary>The card as an image, for "Save card as image".</summary>
        public Bitmap Render()
        {
            int w = Math.Max(Theme.Px(520), Width), h = PreferredHeight() + Theme.Px(24);
            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            // through a buffer, as on screen: Windows draws text with ragged edges straight onto a picture
            using (Graphics to = Graphics.FromImage(bmp))
            using (BufferedGraphics buf = BufferedGraphicsManager.Current.Allocate(to, new Rectangle(0, 0, w, h)))
            {
                Graphics g = buf.Graphics;
                g.Clear(Theme.Bg);
                PaintCard(g, new Rectangle(Theme.Px(12), Theme.Px(12), w - Theme.Px(24), h - Theme.Px(24)), Theme.Bg, null, _state != null ? _state.LevelFraction : 0);
                buf.Render(to);
            }
            return bmp;
        }

        /// <summary>The card's colour at its upper left, where it is the strongest: words are made readable on that.</summary>
        public static Color CardTint { get { return Theme.Blend(GamePaint.Xp, Theme.Bg, Theme.Dark ? 0.22 : 0.12); } }

        /// <summary>Draws the card; zones, when given, gets where each part with hover text went.</summary>
        void PaintCard(Graphics g, Rectangle r, Color bg, List<KeyValuePair<Rectangle, string>> zones, double full)
        {
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            if (_card == null || _state == null || r.Width < Theme.Px(200)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(r.Left, r.Top, r.Width - 1, r.Height - 1);
            Color tint = GamePaint.Xp;
            Color c1 = CardTint, c2 = Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.05 : 0.0);
            using (var lg = new LinearGradientBrush(box, c1, c2, LinearGradientMode.ForwardDiagonal))
            using (GraphicsPath p = HeroPanel.Rounded(box, Theme.Px(14)))
            {
                g.FillPath(lg, p);
                using (var pen = new Pen(Theme.Blend(tint, Theme.Bg, Theme.Dark ? 0.35 : 0.25), Math.Max(1f, Theme.S))) g.DrawPath(pen, p);
            }
            GamePaint.DrawFrame(g, box, Theme.Px(14), Frame);

            int pad = Theme.Px(18);
            int bh = TextRenderer.MeasureText(g, "Ag", Theme.BaseBold, Size.Empty, GamePaint.Flags).Height;
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            int mh = TextRenderer.MeasureText(g, "Ag", Theme.Mid, Size.Empty, GamePaint.Flags).Height;

            // level ring
            int D = Theme.Px(88), th = Theme.Px(8);
            var ring = new RectangleF(box.Left + pad + th / 2f, box.Top + TopPad + th / 2f, D - th, D - th);
            GamePaint.RingXp(g, ring, th, full);
            if (zones != null) _fills[0] = new Rectangle(box.Left + pad - 1, box.Top + TopPad - 1, D + 2, D + 2);
            g.SmoothingMode = SmoothingMode.None;
            string lv = _state.Level.ToString();
            Size ls = TextRenderer.MeasureText(g, lv, Theme.Big, Size.Empty, GamePaint.Flags);
            Size cap = TextRenderer.MeasureText(g, "LEVEL", Theme.Small, Size.Empty, GamePaint.Flags);
            int cx = box.Left + pad + D / 2, cy = box.Top + TopPad + D / 2;
            int stack = cap.Height + ls.Height - Theme.Px(4);
            TextRenderer.DrawText(g, "LEVEL", Theme.Small, new Point(cx - cap.Width / 2, cy - stack / 2), Theme.Muted, GamePaint.Flags);
            TextRenderer.DrawText(g, lv, Theme.Big, new Point(cx - ls.Width / 2, cy - stack / 2 + cap.Height - Theme.Px(4)), Theme.Fg, GamePaint.Flags);
            Zone(zones, new Rectangle(box.Left + pad, box.Top + TopPad, D, D), "level");

            // title, XP line and bar
            int x0 = box.Left + pad + D + Theme.Px(20), right = box.Right - pad;
            int y = box.Top + TopPad;
            TextRenderer.DrawText(g, _card.Title, Theme.Mid, new Rectangle(x0, y, right - x0, mh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            Zone(zones, new Rectangle(x0, y, right - x0, mh), "title");
            y += mh + Theme.Px(1);
            Zone(zones, new Rectangle(x0, y, right - x0, sh + Theme.Px(5) + BarH), "level");
            string xp = Game.Num(_state.Xp - _state.LevelStart) + " / " + Game.Num(_state.NextLevel - _state.LevelStart) + " XP to level " + (_state.Level + 1);
            string today = "+" + Game.Num(_state.TodayXp) + " XP today";
            Size tsz = TextRenderer.MeasureText(g, today, Theme.Small, Size.Empty, GamePaint.Flags);
            TextRenderer.DrawText(g, xp, Theme.Small, new Rectangle(x0, y, right - x0 - tsz.Width - Theme.Px(8), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, today, Theme.Small, new Point(right - tsz.Width, y), Theme.Good, GamePaint.Flags);
            y += sh + Theme.Px(5);
            GamePaint.BarXp(g, new RectangleF(x0, y, right - x0, BarH), full);
            if (zones != null) _fills[1] = new Rectangle(x0 - 1, y - 1, right - x0 + 2, BarH + 2);
            y += BarH + Gap;

            // stats: streak, hours, top app, badges
            string[] vals =
            {
                GamePaint.Days(_state.Streak),
                _card.TotalSeconds >= 36000 ? Game.Num(_card.TotalSeconds / 3600) + "h" : Fmt.Dur(_card.TotalSeconds),
                _card.TopApp ?? "—",
                _card.BadgesEarned + " of " + _card.BadgesTotal
            };
            string[] labels = { "streak · best " + _state.BestStreak, "tracked", "top app", "badges" };
            string[] keys = { "streak", "tracked", "top", "badges" };
            int cols = vals.Length, cw = (right - x0) / cols;
            for (int i = 0; i < cols; i++)
            {
                int sx = x0 + i * cw, tx = sx;
                if (i == 0)
                {
                    Color o, inn;
                    int tier = Game.FlameTier(Math.Max(_state.Streak, _state.TodayCounts ? 1 : 0));
                    GamePaint.FlameColors(tier, _state.TodayCounts || _state.Streak > 0, out o, out inn);
                    GamePaint.DrawFlame(g, new RectangleF(sx, y + Theme.Px(1), Theme.Px(14), Theme.Px(17)), o, inn);
                    tx += Theme.Px(19);
                }
                TextRenderer.DrawText(g, vals[i], Theme.BaseBold, new Rectangle(tx, y, cw - (tx - sx) - Theme.Px(6), bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, labels[i], Theme.Small, new Rectangle(sx, y + bh, cw - Theme.Px(6), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                Zone(zones, new Rectangle(sx, y, cw - Theme.Px(6), bh + sh), keys[i]);
            }

            // the badges along the bottom: the highest, then the newest (one row alone sits in the middle of the space for two)
            int by = y + bh + sh + Gap;
            int msz = Medal, bx = box.Left + pad;
            if (_card.Recent.Count == 0) by += (msz + RowGap) / 2;
            if (_card.Showcase.Count == 0)
            {
                TextRenderer.DrawText(g, "Badges you earn show up here", Theme.Small, new Point(bx, by + (msz - sh) / 2), Theme.Muted, GamePaint.Flags);
            }
            else
            {
                PaintBadges(g, "Highest", _card.Showcase, false, bx, x0, right, by, bh, sh, zones);
                if (_card.Recent.Count > 0) PaintBadges(g, "Newest", _card.Recent, true, bx, x0, right, by + msz + RowGap, bh, sh, zones);
            }
            string brand = "Time Tracker" + (_card.Since != null ? " · since " + Fmt.ShortDay(Fmt.ParseDay(_card.Since), _card.Today) : "");
            Size brs = TextRenderer.MeasureText(g, brand, Theme.Small, Size.Empty, GamePaint.Flags);
            if (_card.Showcase.Count < 3)
                TextRenderer.DrawText(g, brand, Theme.Small, new Point(right - brs.Width, by + (msz - sh) / 2), Theme.Blend(Theme.Fg, Theme.Bg, 0.40), GamePaint.Flags);
        }

        /// <summary>A row of up to three badges: what the row is, under the ring, then each medal with its name and tier, and
        /// for the newest ones when you earned it.</summary>
        void PaintBadges(Graphics g, string label, List<Badge> badges, bool when, int x, int x0, int right, int y, int bh, int sh, List<KeyValuePair<Rectangle, string>> zones)
        {
            TextRenderer.DrawText(g, label, Theme.Small, new Point(x, y + (Medal - sh) / 2), Theme.Muted, GamePaint.Flags);
            int slot = (right - x0) / 3, line = NameLine(bh), ty = y + (Medal - line - sh) / 2;
            for (int i = 0; i < badges.Count; i++)
            {
                Badge b = badges[i];
                int sx = x0 + i * slot, tx = sx + Medal + Theme.Px(8), w = slot - Medal - Theme.Px(14);
                GamePaint.DrawMedal(g, new RectangleF(sx, y, Medal, Medal), b.Glyph, b.Tier, false, b.Art);
                Zone(zones, new Rectangle(sx, y, slot - Theme.Px(6), Medal), "badge|" + b.Family);
                TextRenderer.DrawText(g, b.Name, UI.FitFont(g, b.Name, w, Theme.BaseBold, Theme.SmallBold), new Rectangle(tx, ty, w, bh), Theme.Fg, GamePaint.Flags | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, b.TierName, Theme.Small, new Point(tx, ty + line), GamePaint.TierText(b.Tier, CardTint), GamePaint.Flags);
                if (!when) continue;
                int tw = TextRenderer.MeasureText(g, b.TierName, Theme.Small, Size.Empty, GamePaint.Flags).Width;
                TextRenderer.DrawText(g, " · " + Game.WhenText(b.EarnedDay, _card.Today), Theme.Small, new Rectangle(tx + tw, ty + line, w - tw, sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            }
        }

        static void Zone(List<KeyValuePair<Rectangle, string>> zones, Rectangle r, string key)
        {
            if (zones != null) zones.Add(new KeyValuePair<Rectangle, string>(r, key));
        }
    }

    /// <summary>Progress, as a page of the main window (the level pill in the header, or Insights → Progress &amp; badges):
    /// the player card, the reward track, today's quests and every badge. It covers the window between the header and
    /// the footer (MainForm.ShowProgress); Back, Esc or the level pill again returns to the tracked time.</summary>
    public sealed class ProgressPage : Panel
    {
        readonly MainForm App;

        /// <summary>How XP is earned, in full: the hover text of the note at the bottom.</summary>
        public string XpDetails { get; private set; }
        readonly PlayerCardPanel _card;
        readonly QuestList _quests;
        readonly BadgeGrid _badges;
        readonly Label _questHead, _questNote, _badgeHead, _rewardHead;
        readonly ContextMenuStrip _questMenu = UI.MakeMenu();
        GameState _state;                    // the last Fill's, for the quest menu
        readonly RewardTrack _track;
        readonly RowStyle _trackRow;
        readonly Button _customize, _back;
        readonly Timer _timer = new Timer { Interval = 5000 };
        readonly TableLayoutPanel _grid;
        readonly Panel _fold;                // the rewards and the quests: they slide away under the card (ScrollPage)
        readonly TableLayoutPanel _foldIn;
        int _badgeRow, _foldRow, _foldH, _hidden;

        public PlayerCardPanel CardPanel { get { return _card; } }
        public QuestList QuestControl { get { return _quests; } }
        public Label QuestNote { get { return _questNote; } }
        public Label QuestHead { get { return _questHead; } }
        public ContextMenuStrip QuestMenuStrip { get { return _questMenu; } }
        public BadgeGrid BadgeControl { get { return _badges; } }
        public RewardTrack RewardControl { get { return _track; } }
        public Label RewardHead { get { return _rewardHead; } }
        public Button BackButton { get { return _back; } }

        public ProgressPage(MainForm app)
        {
            App = app;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            var g = new TableLayoutPanel { Location = Point.Empty, ColumnCount = 1, Padding = new Padding(0, Theme.Px(8), 0, 0), BackColor = Theme.Bg };
            _grid = g;
            g.SuspendLayout();   // laid out once, when every row is in and the page has its size
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int row = 0;
            Action<Control, SizeType, float> add = (c, t, v) => { g.Controls.Add(c, 0, row++); g.RowStyles.Add(new RowStyle(t, v)); };

            // the way back on the left, the page's one action on the right
            // Material's top app bar: the back arrow, the title, the page's action. It and what is under it start where they do on
            // every other page (DialogPage: 8 over it, 4 under it, 10 over the content), so nothing jumps from page to page
            var top = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, Theme.Px(4) + Theme.Px(10)), BackColor = Theme.Bg };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _back = UI.MakeIconButton("arrow_back", "Back", delegate { App.HideProgress(); });
            _back.Anchor = AnchorStyles.Left;
            _back.Margin = new Padding(0);
            Label title = UI.MakeLabel("Progress", Theme.Title, Theme.Fg);
            title.Anchor = AnchorStyles.Left;
            title.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            var save = UI.MakeButton("Save card as image…", delegate { SaveCard(); }, false);
            UI.Tonal(save);
            save.Anchor = AnchorStyles.Right;
            save.Margin = new Padding(0);
            top.Controls.Add(_back, 0, 0);
            top.Controls.Add(title, 1, 0);
            top.Controls.Add(save, 2, 0);
            add(top, SizeType.AutoSize, 0);

            _card = new PlayerCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            add(_card, SizeType.Absolute, PlayerCardPanel.PreferredHeight());

            // the rewards and quests have a panel of their own, which the badges push out of the way as you scroll down
            _fold = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Bg };
            _foldIn = new TableLayoutPanel { Location = Point.Empty, ColumnCount = 1, BackColor = Theme.Bg };
            _foldIn.SuspendLayout();
            _foldIn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _fold.Controls.Add(_foldIn);
            _foldRow = row;
            add(_fold, SizeType.Absolute, 0);
            int inner = 0;
            Action<Control, SizeType, float> addIn = (c, t, v) => { _foldIn.Controls.Add(c, 0, inner++); _foldIn.RowStyles.Add(new RowStyle(t, v)); };

            // rewards: the next few things a level unlocks, and the way to the Customize dialog (GameRewards.cs)
            var rh = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(4)), BackColor = Theme.Bg };
            rh.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rh.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _rewardHead = UI.MakeClipLabel("Rewards", Theme.Head, Theme.Fg);
            _rewardHead.Anchor = AnchorStyles.Left;
            _customize = UI.MakeButton("Customise", delegate { App.OpenRewards(); }, false);
            _customize.Anchor = AnchorStyles.Right;
            _customize.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            rh.Controls.Add(_rewardHead, 0, 0);
            rh.Controls.Add(_customize, 1, 0);
            addIn(rh, SizeType.AutoSize, 0);
            _track = new RewardTrack { Dock = DockStyle.Top, Margin = new Padding(0) };
            addIn(_track, SizeType.Absolute, RewardTrack.PreferredHeight());
            _trackRow = _foldIn.RowStyles[_foldIn.RowStyles.Count - 1];

            // today's quests: how many are done on the left; the bonus for all three and when new ones come on the right
            var qh = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(6)), BackColor = Theme.Bg };
            qh.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            qh.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _questHead = UI.MakeClipLabel("Today's quests", Theme.Head, Theme.Fg);
            _questHead.Anchor = AnchorStyles.Left;
            _questHead.Margin = new Padding(0);
            _questNote = UI.MakeLabel("", Theme.Small, Theme.Muted);
            _questNote.Anchor = AnchorStyles.Right;
            _questNote.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            HoverTip.Attach(_questNote, () => _questNote.Text == _left && _worth.Length > 0 ? _worth + "\n" + _left : null);
            qh.Controls.Add(_questHead, 0, 0);
            qh.Controls.Add(_questNote, 1, 0);
            addIn(qh, SizeType.AutoSize, 0);
            _quests = new QuestList { Dock = DockStyle.Top, Margin = new Padding(0) };
            _quests.QuestClicked += QuestMenu;
            addIn(_quests, SizeType.AutoSize, 0);

            _badgeHead = UI.MakeLabel("Badges", Theme.Head, Theme.Fg);
            _badgeHead.Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(8));
            add(_badgeHead, SizeType.AutoSize, 0);
            // the grid scrolls itself: at big sizes all the cards together are taller than a window can be (64K px)
            _badges = new BadgeGrid { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _badges.Wheel = ScrollPage;
            _badges.Dragged = Settle;
            _badges.Toggled = FitPage;
            _badgeRow = row;
            add(_badges, SizeType.Percent, 100);

            // one plain line; the numbers are in its hover text
            var note = DialogUi.Note("XP comes from time at the PC, quests, badges, focus and streaks. Hover for the numbers.", Theme.Px(560));
            XpDetails = "How you earn XP\nTime at the PC, a minute\t1 (Work 2)\nFocus sessions, a minute\t" + Game.FocusXpPerMinute
                + "\nQuests\t50 each, all three +" + Game.AllQuestsBonus
                + "\nBadges\t" + Game.TierXp[1] + "–" + Game.Num(Game.TierXp[Game.TopTier]) + ", one-offs " + Game.TierXp[Game.SpecialTier]
                + "\nStreaks of 3, 7, 30 and 100 days\ta bonus"
                + "\nA day with a quest done keeps your streak. You can swap one quest a day: click it."
                + "\nLevels unlock looks (Customise), more streak freezes and, from level " + Game.BonusQuestLevel + ", an optional bonus quest.";
            HoverTip.Attach(note, () => XpDetails);
            note.Margin = new Padding(0, Theme.Px(10), 0, 0);
            add(note, SizeType.AutoSize, 0);
            _foldIn.ResumeLayout(false);
            g.ResumeLayout(false);
            Controls.Add(g);
            AutoScroll = true;
            HandleCreated += delegate { Theme.DarkControl(this); }; SlimScroll.Attach(this);
            Resize += delegate { FitPage(); };

            // fresh numbers while the page is up, nothing while it isn't
            _timer.Tick += delegate { Fill(); };
            VisibleChanged += delegate { _timer.Enabled = Visible; if (Visible) FitPage(); };
        }

        /// <summary>The reward track folds away (its row goes to 0; the heading stays) when the badges would get
        /// too little room, as in a short window at a big window size (FitPage).</summary>
        public bool TrackShown { get { return _trackRow.Height > 0; } }

        /// <summary>The window is too short for the page, so it scrolls as a whole (FitPage).</summary>
        public bool ScrollsWhole { get { return _grid.Height > Height; } }

        string _worth = "", _left;   // the note beside the quests' heading: what they bring, and when new ones come
        /// <summary>The whole note where it fits beside the heading on one line, else only when new quests come: its hover text has
        /// the rest. By the page's width, before its rows are measured.</summary>
        void FitQuestNote(int width)
        {
            string whole = _worth + (_left != null ? (_worth.Length > 0 ? " · " : "") + _left : "");
            _questNote.Text = whole;
            if (_left != null && _questHead.GetPreferredSize(Size.Empty).Width + _questNote.GetPreferredSize(Size.Empty).Width + _questNote.Margin.Horizontal > width) _questNote.Text = _left;
        }

        bool _fitting;
        /// <summary>The page fills its place in the window. In a window too short for the card, the quests and a few
        /// badges (a small window at a big window size) it keeps that height and scrolls as a whole instead.</summary>
        void FitPage()
        {
            if (_fitting || !Visible || Width <= 0 || Height <= 0) return;   // hidden: when it is shown, with the size it has then
            _fitting = true;
            try
            {
                // measure the rows at the width they will have, not the one from before a resize
                if (_grid.Width > Width || _grid.Width < Width - SlimLook.Gutter) _grid.Width = Width;
                _quests.FitTo(_grid.Width);
                FitQuestNote(_grid.Width);
                _grid.PerformLayout();
                int[] h = _grid.GetRowHeights();
                int th = RewardTrack.PreferredHeight();
                int rest = _grid.Padding.Vertical + BadgeGrid.LeastHeight();   // room for the badges
                for (int i = 0; i < h.Length; i++) if (i != _badgeRow && i != _foldRow) rest += h[i];
                int fold = _foldIn.GetPreferredSize(new Size(_grid.Width, 0)).Height - (int)_trackRow.Height;
                int more = Math.Max(0, Theme.Px(172) - BadgeGrid.LeastHeight());   // the track waits until the badges have a few lines
                int track = Height >= rest + fold + th + more ? th : 0;
                if (_trackRow.Height != track) _trackRow.Height = track;
                _foldH = fold + track;
                PlaceFold(rest, _hidden);
                // more room than badges (a taller window, sections folded away): the rewards and quests come back into it
                int spare = _badges.Height - _badges.ContentHeight;
                if (_hidden > 0 && spare > 0) PlaceFold(rest, _hidden - spare);
            }
            finally { _fitting = false; }
        }

        /// <summary>Puts the rewards and quests as far under the card as asked, and the badges in the space that leaves.</summary>
        void PlaceFold(int rest, int hidden)
        {
            _hidden = Math.Max(0, Math.Min(hidden, _foldH));
            int shown = _foldH - _hidden, need = rest + shown;
            // the width is worked out here, not read back: the scrollbar only comes or goes on the next layout
            bool whole = Height < need;
            _badges.OwnBar = !whole;   // one scrollbar, the page's
            var want = new Size(Width - (whole ? SlimLook.Gutter : 0), Math.Max(Height, need));
            // turned off by hand: Windows counts with its own scrollbar's width, not the slim one's, and would keep both bars
            if (!whole && AutoScroll) AutoScroll = false;
            _grid.SuspendLayout();
            _grid.RowStyles[_foldRow].Height = shown;
            if (_grid.Size != want) _grid.Size = want;
            _foldIn.SetBounds(0, -_hidden, want.Width, _foldH);
            _customize.TabStop = shown > 0;   // the keyboard doesn't go where nothing shows
            _grid.ResumeLayout(true);
            if (whole && !AutoScroll) AutoScroll = true;
            if (HScroll) PerformLayout();   // a scrollbar that has just come is counted at Windows' own width, so a sideways one came with it: count again
        }

        /// <summary>How much of the rewards and quests has slid away under the card, and how much there is.</summary>
        public int FoldHidden { get { return _hidden; } }
        public int FoldHeight { get { return _foldH; } }

        void Slide(int by) { _hidden += by; FitPage(); }

        /// <summary>The wheel anywhere on the page, in pixels (down is positive). Down: the rewards and quests slide away, then
        /// the page itself moves if the window is too short for it, then the badges scroll. Up: the same backwards.
        /// False when there was nothing to move.</summary>
        public bool ScrollPage(int by)
        {
            int left = by;
            if (by > 0)
            {
                // no further than there are badges to show in its place
                int hide = Math.Min(left, Math.Min(_foldH - _hidden, Math.Max(0, _grid.Height - Height) + _badges.MaxScroll));
                if (hide > 0) { Slide(hide); left -= hide; }
                left -= MoveWhole(left);
                left -= MoveBadges(left);
            }
            else
            {
                left -= MoveBadges(left);
                left -= MoveWhole(left);
                int show = Math.Min(-left, _hidden);
                if (show > 0) { Slide(-show); left += show; }
            }
            return left != by;
        }

        int MoveBadges(int by)
        {
            int was = _badges.ScrollOffset;
            if (by != 0) _badges.ScrollOffset = was + by;
            return _badges.ScrollOffset - was;
        }

        int MoveWhole(int by)
        {
            if (by == 0 || !ScrollsWhole) return 0;
            int was = -AutoScrollPosition.Y;
            AutoScrollPosition = new Point(0, Math.Max(0, was + by));
            return -AutoScrollPosition.Y - was;
        }

        /// <summary>After the badges' scroll bar was dragged (during it nothing else moves, or the thumb would run away from
        /// the mouse): below the top, the rewards and quests go while the cards stay where they are; at the top they are back.</summary>
        void Settle()
        {
            int at = _badges.ScrollOffset;
            if (at == 0) { if (_hidden > 0) Slide(-_hidden); return; }
            int hide = Math.Min(at, _foldH - _hidden);
            if (hide <= 0) return;
            Slide(hide);
            _badges.ScrollOffset = at - hide;
        }

        /// <summary>Back to the top, as the page opens.</summary>
        /// <summary>The page has just opened.</summary>
        public void GrowIn() { _card.GrowIn(); }

        public void ToTop()
        {
            _badges.ScrollOffset = 0;
            if (_hidden > 0) Slide(-_hidden);
            AutoScrollPosition = Point.Empty;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // over the card, a heading...: the same as over the badges
            if (!ScrollPage(_badges.WheelPixels(e))) { base.OnMouseWheel(e); return; }
            var he = e as HandledMouseEventArgs;
            if (he != null) he.Handled = true;
        }

        public void Fill()
        {
            try
            {
                GameState s = App.Svc.GetGame();
                Look look = App.Svc.GetLook(s);
                GamePaint.ColorKey = look.Color;
                _card.Frame = look.Frame;
                _card.SetCard(App.Svc.GetPlayerCard(s), s);
                _track.SetState(s);
                Reward next = s.NextReward;
                _rewardHead.Text = next != null ? "Rewards · next: " + next.Name + " at level " + next.Level : "Rewards · all " + (Game.Rewards.Length - Game.LookKinds.Length) + " unlocked";
                _state = s;
                _quests.SetQuests(s.Quests, s.SwapUsed);
                _questHead.Text = "Today's quests · " + s.QuestsDoneToday + " of " + s.MainQuestCount + " done"
                    + (s.BonusQuest != null && s.BonusQuest.Done ? " · bonus done" : "");
                bool all = s.MainQuestCount > 0 && s.QuestsDoneToday == s.MainQuestCount;
                _left = GamePaint.QuestsLeft(s);
                // what they're worth, once for the row (the boxes don't repeat it; their hover text has it)
                int lo = int.MaxValue, hi = 0;
                foreach (Quest q in s.Quests) if (!q.Bonus) { lo = Math.Min(lo, q.Xp); hi = Math.Max(hi, q.Xp); }
                _worth = hi == 0 ? "" : all ? "All three done: +" + Game.AllQuestsBonus + " XP"
                             : "+" + (lo == hi ? lo.ToString() : lo + "–" + hi) + " XP each · all three +" + Game.AllQuestsBonus;
                _questNote.ForeColor = all ? Theme.Good : Theme.Muted;
                _badges.SetBadges(s.Badges, App.Svc.Today);
                _badgeHead.Text = "Badges · " + s.BadgesEarned + " of " + s.Badges.Count;
                FitPage();
            }
            catch (Exception ex) { Log.Error("progress refresh failed", ex); }
        }

        /// <summary>A click on a quest: swap it for another, once a day.</summary>
        void QuestMenu(int index, Point at)
        {
            if (FillQuestMenu(index)) _questMenu.Show(_quests, at);
        }

        /// <summary>The quest menu's items for a quest (QuestMenuStrip); false when there is nothing to offer.</summary>
        public bool FillQuestMenu(int index)
        {
            GameState s = _state;
            if (s == null || index < 0 || index >= s.Quests.Count) return false;
            Quest q = s.Quests[index];
            var olds = new ToolStripItem[_questMenu.Items.Count];
            _questMenu.Items.CopyTo(olds, 0);
            _questMenu.Items.Clear();
            foreach (ToolStripItem old in olds) old.Dispose();
            if (!q.Done && q.Swappable && !s.SwapUsed)
            {
                _questMenu.Items.Add(UI.MenuItem("Swap for another quest (one swap a day)", () => App.Guard(delegate { App.Svc.SwapQuest(index); App.RefreshAll(false, true); Fill(); })));
            }
            return _questMenu.Items.Count > 0;
        }

        void SaveCard()
        {
            App.Guard(delegate
            {
                using (var dlg = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = "TimeTracker-card.png", Title = "Save your player card" })
                {
                    if (dlg.ShowDialog(App) != DialogResult.OK) return;
                    using (Bitmap b = _card.Render()) b.Save(dlg.FileName, ImageFormat.Png);
                    App.Svc.NoteCardSaved();
                }
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _questMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>App details: how far the app is toward its next hour milestone (10, 20, 50, 100, 200... hours).</summary>
    public sealed class MilestoneBar : Control
    {
        double _total; int _prev, _next;
        readonly Motion _full;
        bool _new = true;   // not painted yet: it fills up from nothing

        public MilestoneBar()
        {
            _full = new Motion(this, Spring.Progress);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Height = TextRenderer.MeasureText("Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height + Theme.Px(12);
        }

        public void Set(double total, int prev, int next) { _total = total; _prev = prev; _next = next; _full.To(Fraction); Invalidate(); }

        public string Caption { get { return _next > 0 ? "Next milestone: " + Game.Num(_next) + " hours" : "Every milestone passed (" + Game.Num(_prev) + " hours)"; } }
        public string Detail { get { return _next > 0 ? Fmt.Dur(_total) + " of " + Game.Num(_next) + "h" : Fmt.Dur(_total); } }
        public double Fraction { get { return _next > 0 ? Math.Min(1, _total / (_next * 3600.0)) : 1; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_new) { _new = false; _full.Run(0, Fraction); }
            int sh = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, GamePaint.Flags).Height;
            Size ds = TextRenderer.MeasureText(g, Detail, Theme.Small, Size.Empty, GamePaint.Flags);
            int W = ClientSize.Width;
            TextRenderer.DrawText(g, Caption, Theme.Small, new Rectangle(0, 0, Math.Max(0, W - ds.Width - Theme.Px(8)), sh), Theme.Muted, GamePaint.Flags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Detail, Theme.Small, new Point(W - ds.Width, 0), Theme.Muted, GamePaint.Flags);
            GamePaint.Bar(g, new RectangleF(0, sh + Theme.Px(5), Math.Max(1, W - 1), Theme.Px(5)), _full.Part, _next > 0 ? Theme.Accent : GamePaint.TierColor(3), true);
        }
    }
}
