using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One row of the app list.</summary>
    public sealed class AppRow
    {
        public string Exe, Name;   // on a detail row, Exe is a unique key (parent exe + separator + name), not an app
        public double Seconds, Share;
        public double Limit;     // daily limit in seconds, 0 = none
        public bool Ignored;
        public bool Spicy;       // a pepper after the name (CoreSpicy.cs: Service.IsSpicyApp / IsSpicyName)
        public bool Over { get { return Limit > 0 && Seconds >= Limit; } }
        /// <summary>A limit shows on the row from the first minute, where the hours milestone sits otherwise.</summary>
        public bool HasLimit { get { return Limit > 0 && !IsDetail && !MoreRow; } }
        public double LimitFraction { get { return Limit > 0 ? Math.Min(1, Seconds / Limit) : 0; } }
        /// <summary>Amber from 80% of the limit; red once it is reached (Over).</summary>
        public bool LimitNear { get { return Limit > 0 && !Over && LimitFraction >= 0.8; } }
        /// <summary>"20m / 1h".</summary>
        public string LimitText { get { return Fmt.DurShort(Seconds) + " / " + Fmt.DurShort(Limit); } }

        // expandable apps (browsers -> websites, editors -> documents)
        public bool Expandable, Expanded;
        public string DetailHint;      // e.g. "12 sites", shown after the name of an expandable app
        public string Parent;          // set on a detail row: the exe of the app it belongs to
        public string DetailKind;      // on a detail row: "site" or "doc" (a site shows its icon)
        public bool MoreRow;           // the "+N more" row at the end of an expanded app's details
        public bool IsDetail { get { return Parent != null; } }

        // change vs the previous period of the same length (the "Change" column)
        public bool HasChange;         // false: no comparison (e.g. All time)
        public double Change;          // seconds, + = more than before
        public bool IsNew;             // nothing at all in the previous period
        public int Tone;               // Categories.Tone of the app's category: colours the arrow

        // all-time hour milestones (10, 20, 50... hours), shown at the right of the name line
        public double Lifetime;        // all-time seconds; 0 = not shown
        public int MsNext;             // the next milestone (0 = all passed)
        /// <summary>Shown from 1 hour in all, so apps used for a few minutes don't get clutter.</summary>
        public bool HasMilestone { get { return !IsDetail && !MoreRow && Lifetime >= 3600; } }
        /// <summary>The row itself shows the milestone only when the next one is close (90%); the app's details always have it.</summary>
        public bool MilestoneClose { get { return HasMilestone && MsNext > 0 && MsFraction >= 0.9; } }
        public double MsFraction { get { return MsNext > 0 ? Math.Min(1, Lifetime / (MsNext * 3600.0)) : 1; } }
        /// <summary>"46h of 50h" (a limit is "20m / 1h": the two never look alike), or "5,000h" when every milestone is passed.</summary>
        public string MsText
        {
            get { string h = Game.Num(Lifetime / 3600) + "h"; return MsNext > 0 ? h + " of " + Game.Num(MsNext) + "h" : h; }
        }
    }

    /// <summary>What an owner-drawn list draws a cell in before it goes on the screen. Windows' own buffer for a list is a
    /// bitmap GDI+ can't write to: it copies the place out and back for every rounded shape. While a period changed, the few
    /// rows of the app list took longer than all the rest of the window.</summary>
    public sealed class CellBuffer : IDisposable
    {
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);

        readonly BufferedGraphicsContext _context = new BufferedGraphicsContext();
        BufferedGraphics _buffer;
        Size _size;

        /// <summary>What to draw on instead, in the same coordinates; <paramref name="size"/>: the list's client area.</summary>
        public Graphics For(Graphics screen, Size size)
        {
            if (_buffer == null || size != _size)
            {
                if (_buffer != null) _buffer.Dispose();
                _buffer = _context.Allocate(screen, new Rectangle(Point.Empty, size));
                _size = size;
            }
            return _buffer.Graphics;
        }

        /// <summary>This cell is drawn: show it.</summary>
        public void Show(Graphics screen, Rectangle cell)
        {
            cell.Intersect(new Rectangle(Point.Empty, _size));
            IntPtr to = screen.GetHdc(), from = _buffer.Graphics.GetHdc();
            try { BitBlt(to, cell.X, cell.Y, cell.Width, cell.Height, from, cell.X, cell.Y, 0xCC0020); }   // SRCCOPY
            finally { _buffer.Graphics.ReleaseHdc(from); screen.ReleaseHdc(to); }
        }

        public void Dispose() { if (_buffer != null) _buffer.Dispose(); _buffer = null; _context.Dispose(); }
    }

    /// <summary>Owner-drawn, double-buffered list of apps with a colour dot, icon, time and share.</summary>
    public sealed class AppList : ListView
    {
        public Func<string, Color> ColorFor;
        public Func<string, string, Bitmap> IconFor;       // exe, name -> icon or letter badge (cached by the owner)
        public Func<string, Bitmap> SiteIconFor;           // a website's name -> its icon or letter badge (cached by the owner)
        readonly Label _empty = new Label();
        // the bars under the names grow to another period's, with the chart's
        Motion _grow;
        public void GrowBars()
        {
            if (_grow == null) _grow = new Motion(this, Spring.DefaultSpatial, 1, PaintBars);
            _grow.Run(0, 1);
        }

        void PaintBars()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                Rectangle r = Items[i].Bounds;
                if (r.Top > ClientSize.Height) break;
                if (r.Bottom > 0) Invalidate(new Rectangle(0, r.Bottom - BarSpace, Columns[0].Width, BarSpace));
            }
        }

        double Grown(double share) { return _grow != null && _grow.Moving ? share * _grow.Part : share; }

        int _hot = -1;   // the row under the mouse (highlighted)
        /// <summary>That row, -1 for none (for tests).</summary>
        public int HotRow { get { return _hot; } }

        /// <summary>The row at a point in client coordinates, or null.</summary>
        public AppRow RowAt(int x, int y)
        {
            ListViewItem it = GetItemAt(x, y);
            return it != null ? (AppRow)it.Tag : null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Light(e.Location);
        }

        /// <summary>Light the row at this point, and no other.</summary>
        void Light(Point at)
        {
            ListViewItem it = ClientRectangle.Contains(at) ? GetItemAt(at.X, at.Y) : null;
            AppRow r = it != null ? (AppRow)it.Tag : null;
            int hot = r != null ? it.Index : -1;
            Cursor = r != null && (r.Expandable || r.MoreRow) ? Cursors.Hand : Cursors.Default;   // the hand: one click does something
            if (hot == _hot) return;
            int old = _hot;
            _hot = hot;
            if (old >= 0 && old < Items.Count) Invalidate(Items[old].Bounds);
            if (hot >= 0) Invalidate(Items[hot].Bounds);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot >= 0 && _hot < Items.Count) Invalidate(Items[_hot].Bounds);
            _hot = -1;
            Cursor = Cursors.Default;
        }

        /// <summary>What stands in the middle while there are no rows.</summary>
        public string EmptyText { get { return _empty.Text; } set { _empty.Text = value; } }

        public AppList()
        {
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;

            MultiSelect = true;   // Ctrl+click or Shift+click several apps, then right-click: MainForm.BuildManyMenu
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            DoubleBuffered = true;
            Font = Theme.Base;
            Columns.Add("App", 300);
            Columns.Add("Time", Theme.Px(130), HorizontalAlignment.Right);
            Columns.Add("Share", Theme.Px(64), HorizontalAlignment.Right);
            Columns.Add("Change", Theme.Px(104), HorizontalAlignment.Right);
            // a 1px-wide image list is the standard trick to set the row height
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(44)) };   // room for the name and its share bar

            _empty.ForeColor = Theme.Muted;
            _empty.BackColor = Theme.Bg;
            _empty.AutoSize = true;
            _empty.Font = Theme.Base;
            Controls.Add(_empty);
            SizeChanged += delegate
            {
                // Windows sees the old, wider columns first and shows its sideways scrollbar: the end of an update looks again
                BeginUpdate();
                try { FitColumns(); } finally { EndUpdate(); }
                CenterEmpty();
            };
        }

        HeaderFiller _filler;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x020A) Light(PointToClient(Cursor.Position));   // WM_MOUSEWHEEL: another row lies under the mouse now
            int h = _filler != null ? _filler.Height : 0;
            ListTail.After(this, ref m, h > 0 ? h : Font.Height + Theme.Px(10), null);   // no column lines under the last row
        }

        /// <summary>The header's empty end that HeaderFiller paints (for tests).</summary>
        public Rectangle HeaderStrip { get { return _filler != null ? _filler.EmptyStrip : Rectangle.Empty; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkControl(this);
            SlimScroll.Attach(this);
            _filler = HeaderFiller.Attach(this);
            HoverTip.NoWindowsTips(this);   // and no card of the app's own either: hovering a row only lights it (the user asked)
            FitColumns();
        }

        void CenterEmpty()
        {
            _empty.Location = new Point(Math.Max(0, (ClientSize.Width - _empty.Width) / 2), Math.Max(0, (ClientSize.Height - _empty.Height) / 2));
        }

        void FitColumns()
        {
            if (Columns.Count < 4) return;
            // always leave room for a scrollbar so a horizontal one never appears. Room for Windows' own, wider than
            // the slim strip: the list itself decides on a horizontal bar as if its vertical one were that wide
            int w = Width - Columns[1].Width - Columns[2].Width - Columns[3].Width - SystemInformation.VerticalScrollBarWidth;
            if (w > 100 && Columns[0].Width != w) Columns[0].Width = w;
        }

        public string SelectedExe
        {
            get { return SelectedItems.Count > 0 ? ((AppRow)SelectedItems[0].Tag).Exe : null; }
        }

        public AppRow SelectedRow
        {
            get { return SelectedItems.Count > 0 ? (AppRow)SelectedItems[0].Tag : null; }
        }

        /// <summary>Every selected row, in list order.</summary>
        public List<AppRow> SelectedRows
        {
            get
            {
                var l = new List<AppRow>();
                foreach (ListViewItem it in SelectedItems) l.Add((AppRow)it.Tag);
                return l;
            }
        }

        static string Text0(AppRow r) { return r.Name + (r.Ignored ? "  (not tracked)" : ""); }
        static string Text1(AppRow r) { return r.MoreRow ? "" : Fmt.Dur(r.Seconds); }   // a limit has its own marker on the name line
        static string Text2(AppRow r) { return r.MoreRow ? "" : r.Share > 0 && r.Share < 0.005 ? "<1%" : Glance.ShareText(r.Share); }
        public static string Text3(AppRow r)
        {
            if (!r.HasChange || r.IsDetail) return "";
            return Glance.ChangeText(r.Change, r.IsNew);
        }
        /// <summary>Colour of the change text: green when it's good news (more productive / less distracting time), red when not.</summary>
        public static Color ChangeColor(AppRow r)
        {
            if (!r.HasChange || r.IsNew || Math.Abs(r.Change) < 60) return Theme.Muted;
            int s = Math.Sign(r.Change) * r.Tone;
            return s > 0 ? Theme.Good : s < 0 ? Theme.Bad : Theme.Muted;
        }

        /// <summary>What the first column lists: "App", or "Category" in the Categories view.</summary>
        public string NameHeader
        {
            get { return Columns[0].Text; }
            set { if (Columns[0].Text != value) Columns[0].Text = value; }
        }

        public void SetRows(List<AppRow> rows)
        {
            string selected = SelectedExe;   // the first one gets the focus back
            var selectedAll = new HashSet<string>(StringComparer.Ordinal);
            foreach (ListViewItem it in SelectedItems) selectedAll.Add(((AppRow)it.Tag).Exe);
            bool sameOrder = rows.Count == Items.Count;
            for (int i = 0; sameOrder && i < rows.Count; i++)
                sameOrder = ((AppRow)Items[i].Tag).Exe == rows[i].Exe;

            // "Change" stands over the column only while a row has one: not for All time, one hour, or a first day
            string change = rows.Exists(r => Text3(r).Length > 0) ? "Change" : "";
            if (Columns[3].Text != change) Columns[3].Text = change;
            _empty.Visible = rows.Count == 0;
            FitColumns();
            if (sameOrder)
            {
                // no BeginUpdate: the end of one paints the whole list at once, and the list was painted twice every two seconds
                for (int i = 0; i < rows.Count; i++)
                {
                    ListViewItem it = Items[i];
                    it.Tag = rows[i];
                    Put(it.SubItems[0], Text0(rows[i]));
                    Put(it.SubItems[1], Text1(rows[i]));
                    Put(it.SubItems[2], Text2(rows[i]));
                    Put(it.SubItems[3], Text3(rows[i]));
                }
                Invalidate();
            }
            else
            {
                // the order changed (an app overtook another): rebuild, but keep the scroll position
                int top = TopItem != null ? TopItem.Index : 0;
                bool lit = _hot >= 0;
                BeginUpdate();
                try
                {
                    Items.Clear();
                    _hot = -1;
                    var items = new ListViewItem[rows.Count];
                    for (int i = 0; i < rows.Count; i++)
                    {
                        AppRow r = rows[i];
                        var it = new ListViewItem(Text0(r)) { Tag = r };
                        it.SubItems.Add(Text1(r));
                        it.SubItems.Add(Text2(r));
                        it.SubItems.Add(Text3(r));

                        items[i] = it;
                    }
                    Items.AddRange(items);
                    if (selectedAll.Count > 0)
                    {
                        foreach (ListViewItem it in Items)
                        {
                            string exe = ((AppRow)it.Tag).Exe;
                            if (!selectedAll.Contains(exe)) continue;
                            it.Selected = true;
                            if (exe == selected) it.Focused = true;
                        }
                    }
                }
                finally { EndUpdate(); }
                if (top > 0 && top < Items.Count) { try { TopItem = Items[top]; } catch (Exception) { } }
                if (lit) Light(PointToClient(Cursor.Position));   // the mouse may rest on it
            }
            CenterEmpty();
        }

        /// <summary>The room at both ends of a cell, and the size of an app's round tile, which its name stands beside and its websites' names
        /// and the line before them stand under.</summary>
        public static int CellPad { get { return Theme.Px(8); } }
        static int Tile { get { return Theme.Px(34); } }
        static int NameAt { get { return CellPad + Tile + Theme.Px(12); } }

        static void Put(ListViewItem.ListViewSubItem cell, string text) { if (cell.Text != text) cell.Text = text; }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            // Google's tables: no rules, the column names small and quiet in the medium weight
            using (var br = new SolidBrush(Theme.Bg)) e.Graphics.FillRectangle(br, e.Bounds.X - 1, e.Bounds.Y, e.Bounds.Width + 2, e.Bounds.Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                        | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            Rectangle r = Rectangle.Inflate(e.Bounds, -CellPad, 0);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.SmallBold, r, Theme.Muted, flags);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { /* drawn per sub item */ }

        readonly CellBuffer _cell = new CellBuffer();

        protected override void Dispose(bool disposing) { if (disposing) _cell.Dispose(); base.Dispose(disposing); }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            DrawCell(_cell.For(e.Graphics, ClientSize), e);
            _cell.Show(e.Graphics, e.Bounds);
        }

        void DrawCell(Graphics g, DrawListViewSubItemEventArgs e)
        {
            var row = (AppRow)e.Item.Tag;
            bool sel = e.Item.Selected;
            Rectangle b = e.Bounds;
            // the row's highlight is one rounded block across its cells (Material's list item): the selected row in the
            // secondary container colour, the one under the mouse in the 8% state layer
            Color back = sel ? Theme.AccentSoft
                       : e.Item.Index == _hot ? Theme.Hover
                       : row.IsDetail ? DetailBack : Theme.Bg;
            using (var br = new SolidBrush(Theme.Bg)) g.FillRectangle(br, b);
            if (back != Theme.Bg)
            {
                Rectangle whole = e.Item.Bounds;
                whole = new Rectangle(whole.X + Theme.Px(2), whole.Y + Theme.Px(1), Math.Max(0, ClientSize.Width - whole.X - Theme.Px(4)), whole.Height - Theme.Px(2));
                Region clip = g.Clip;
                g.SetClip(b, CombineMode.Intersect);
                UI.FillRound(g, whole.X, whole.Y, whole.Width, whole.Height, row.IsDetail && !sel && e.Item.Index != _hot ? 4 : 14, back);
                g.Clip = clip;
            }
            Color fore = row.Ignored ? Theme.Muted : Theme.Fg;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;

            if (e.ColumnIndex == 0 && row.IsDetail)
            {
                // a website / document under its app: its name under the app's, and a guide line under the middle of the app's tile
                int x = b.Left + CellPad + Tile / 2;
                using (var pen = new Pen(Theme.Border, Math.Max(1f, Theme.S)))
                    g.DrawLine(pen, x, b.Top, x, b.Bottom);
                x = b.Left + NameAt;
                int right = Math.Min(b.Right, b.Left + Columns[0].Width);
                if (!row.MoreRow && row.DetailKind == StatKeys.Site && SiteIconFor != null)
                    DrawSiteIcon(g, row, new Rectangle(x - Theme.Px(22), b.Top + (b.Height - BarSpace - Theme.Px(16)) / 2, Theme.Px(16), Theme.Px(16)), back);
                var tr = new Rectangle(x, b.Top, Math.Max(0, right - x - Theme.Px(16) - PepperRoom(row)), b.Height - (row.MoreRow ? 0 : BarSpace));
                TextRenderer.DrawText(g, e.SubItem.Text, Theme.Base, tr, row.MoreRow ? Theme.Accent : fore, flags | TextFormatFlags.Left);
                DrawPepperAfter(g, row, e.SubItem.Text, tr);
                if (!row.MoreRow)
                {
                    Color pc = ColorFor != null ? ColorFor(row.Parent) : Theme.Other;
                    DrawShareBar(g, x, right - Theme.Px(16), b.Bottom - BarSpace, Theme.Px(3), Grown(row.Share), Theme.Blend(pc, back, 0.6));
                }
            }
            else if (e.ColumnIndex == 0)
            {
                int tile = Tile, icon = Theme.Px(20);
                int x = b.Left + CellPad;
                int cy = b.Top + (b.Height - BarSpace) / 2;   // name, hint and chevron share the line above the share bar
                Color c = ColorFor != null ? ColorFor(row.Exe) : Theme.Other;
                // the icon sits on a round avatar in the app's colour, as tall as the name and the bar together
                int ty = b.Top + (b.Height - tile) / 2;
                UI.FillRound(g, x, ty, tile, tile, tile / 2f / Theme.S, Theme.Blend(row.Ignored ? Theme.Other : c, back, Theme.Dark ? 0.30 : 0.18));
                Bitmap bmp = IconFor != null ? IconFor(row.Exe, row.Name) : null;
                string letter = bmp != null ? bmp.Tag as string : null;
                if (letter != null)   // no icon of its own: its first letter, in the tile's colour
                    TextRenderer.DrawText(g, letter, Theme.Head, new Rectangle(x, ty, tile, tile), Theme.Dark ? Theme.Blend(c, Theme.Fg, 0.70) : Theme.Blend(c, Color.Black, 0.70),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                else if (bmp != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, new Rectangle(x + (tile - icon) / 2, ty + (tile - icon) / 2, icon, icon));
                }
                x = b.Left + NameAt;
                int right = Math.Min(b.Right, b.Left + Columns[0].Width);   // never paint over the Time column
                int nameRight = right - Theme.Px(10);   // a cut name ends with its bar
                if (row.HasLimit || row.MilestoneClose)   // a limit takes the milestone's place: today matters more than the all-time total
                {
                    int w = row.HasLimit ? LimitWidth(g, row) : MilestoneWidth(g, row);
                    if (right - Theme.Px(16) - w - x >= Theme.Px(90))   // only when the name keeps room
                    {
                        if (row.HasLimit) DrawLimit(g, row, right - Theme.Px(16) - w, cy, back);
                        else DrawMilestone(g, row, right - Theme.Px(16) - w, cy, back);
                        nameRight = right - Theme.Px(16) - w - Theme.Px(4);
                    }
                }
                var tr = new Rectangle(x, b.Top, Math.Max(0, nameRight - x - Theme.Px(6) - PepperRoom(row)), b.Height - BarSpace);
                TextRenderer.DrawText(g, e.SubItem.Text, Theme.Base, tr, fore, flags | TextFormatFlags.Left);
                DrawPepperAfter(g, row, e.SubItem.Text, tr);
                DrawShareBar(g, x, right - Theme.Px(16), b.Bottom - BarSpace, Theme.Px(4), Grown(row.Share), row.Ignored ? Theme.Muted : c);
                right = nameRight;   // the hint and chevron stop before the milestone
                if (row.Expandable)
                {
                    // after the name: "12 sites" and a chevron (› closed, ⌄ open), so it reads as clickable
                    Size ns = TextRenderer.MeasureText(g, e.SubItem.Text, Theme.Base, new Size(int.MaxValue, b.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    int hx = x + Math.Min(ns.Width, tr.Width) + Theme.Px(10) + PepperRoom(row);
                    Color hc = e.Item.Index == _hot ? Theme.Accent : Theme.Muted;
                    if (!string.IsNullOrEmpty(row.DetailHint) && hx < right - Theme.Px(60))
                    {
                        Size hs = TextRenderer.MeasureText(g, row.DetailHint, Theme.Small, new Size(int.MaxValue, b.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, row.DetailHint, Theme.Small, new Rectangle(hx, tr.Top, hs.Width + Theme.Px(4), tr.Height), hc, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Left);
                        hx += hs.Width + Theme.Px(6);
                    }
                    if (hx < right - Theme.Px(14)) UI.DrawChevron(g, hx + Theme.Px(5), cy, Theme.Px(4), row.Expanded ? Arrow.Down : Arrow.Right, hc);
                }
            }
            else
            {
                var tr = new Rectangle(b.Left, b.Top, b.Width - Theme.Px(10), b.Height - (row.MoreRow ? 0 : BarSpace));
                Color c = e.ColumnIndex == 3 ? ChangeColor(row)
                        : e.ColumnIndex == 2 || row.IsDetail ? Theme.Muted : fore;
                Font font = e.ColumnIndex == 1 && !row.IsDetail ? Theme.BaseBold : e.ColumnIndex == 3 ? Theme.SmallBold : Theme.Base;
                UI.DrawChange(g, e.SubItem.Text, font, tr, c, flags);   // the change's triangle as Material's arrow
            }
        }

        const TextFormatFlags MsFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        static int MsRing { get { return Theme.Px(12); } }

        /// <summary>Width of the milestone marker: a progress ring and "46h of 50h".</summary>
        public static int MilestoneWidth(Graphics g, AppRow r)
        {
            return MsRing + Theme.Px(5) + TextRenderer.MeasureText(g, r.MsText, Theme.Small, Size.Empty, MsFlags).Width;
        }

        /// <summary>Width of the limit marker: a ring of today's share of the limit and "20m / 1h".</summary>
        public static int LimitWidth(Graphics g, AppRow r)
        {
            return MsRing + Theme.Px(5) + TextRenderer.MeasureText(g, r.LimitText, Theme.Small, Size.Empty, MsFlags).Width;
        }

        /// <summary>The ring fills with today's time against the limit: muted while there is room, amber from 80%, red and
        /// full once the limit is reached; the text takes the same colour.</summary>
        static void DrawLimit(Graphics g, AppRow r, int x, int cy, Color back)
        {
            int d = MsRing;
            float pw = Math.Max(1.5f, 2f * Theme.S);
            var rc = new RectangleF(x + pw / 2, cy - d / 2f + pw / 2, d - pw, d - pw);
            Color c = r.Over ? Theme.Bad : r.LimitNear ? Theme.Warn : Theme.Muted;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Theme.Blend(Theme.Fg, back, Theme.Dark ? 0.16 : 0.12), pw)) g.DrawEllipse(track, rc);
            float sweep = (float)(r.LimitFraction * 360);
            if (r.Over)
                using (var br = new SolidBrush(c)) g.FillEllipse(br, rc);
            else if (sweep >= 1)
                using (var pen = new Pen(c, pw)) g.DrawArc(pen, rc, -90, sweep);
            g.SmoothingMode = SmoothingMode.Default;
            int th = TextRenderer.MeasureText(g, r.LimitText, Theme.Small, Size.Empty, MsFlags).Height;
            TextRenderer.DrawText(g, r.LimitText, Theme.Small, new Point(x + d + Theme.Px(5), cy - th / 2), c, MsFlags);
        }

        /// <summary>The ring fills toward the next milestone in the colour of the last one reached (grey before the
        /// first, then bronze 10h, silver 20h, gold 50h, platinum 100h, diamond 200h); the text turns accent when the next one is close.</summary>
        static void DrawMilestone(Graphics g, AppRow r, int x, int cy, Color back)
        {
            int d = MsRing;
            float pw = Math.Max(1.5f, 2f * Theme.S);
            var rc = new RectangleF(x + pw / 2, cy - d / 2f + pw / 2, d - pw, d - pw);
            int tier = Service.MilestoneTier(r.Lifetime / 3600);
            Color fill = tier > 0 ? GamePaint.TierColor(tier) : Theme.Accent;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Theme.Blend(Theme.Fg, back, Theme.Dark ? 0.16 : 0.12), pw)) g.DrawEllipse(track, rc);
            float sweep = (float)(r.MsFraction * 360);
            if (r.MsNext == 0)
                using (var br = new SolidBrush(fill)) g.FillEllipse(br, rc);
            else if (sweep >= 1)
                using (var pen = new Pen(fill, pw)) g.DrawArc(pen, rc, -90, sweep);
            g.SmoothingMode = SmoothingMode.Default;
            bool close = r.MsNext > 0 && r.MsFraction >= 0.9;
            int th = TextRenderer.MeasureText(g, r.MsText, Theme.Small, Size.Empty, MsFlags).Height;
            TextRenderer.DrawText(g, r.MsText, Theme.Small, new Point(x + d + Theme.Px(5), cy - th / 2), close ? Theme.Accent : Theme.Muted, MsFlags);
        }

        /// <summary>The pepper's size on spicy rows (PepperIcon.cs).</summary>
        public static int PepperSize { get { return PepperIcon.Snap(Theme.Px(16)); } }

        /// <summary>Room the pepper takes after a spicy row's name (none on other rows).</summary>
        public static int PepperRoom(AppRow r) { return PepperRoom(r.Spicy); }
        public static int PepperRoom(bool spicy) { return spicy ? PepperSize + Theme.Px(5) : 0; }

        static void DrawPepperAfter(Graphics g, AppRow row, string name, Rectangle tr) { DrawPepperAfter(g, row.Spicy, name, tr); }

        /// <summary>The pepper right after the name, which was drawn in tr (cut short there to leave the room). SimpleList uses it too.</summary>
        public static void DrawPepperAfter(Graphics g, bool spicy, string name, Rectangle tr)
        {
            if (!spicy || tr.Width <= 0) return;
            Size ns = TextRenderer.MeasureText(g, name, Theme.Base, new Size(int.MaxValue, tr.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int s = PepperSize;
            GamePaint.DrawPepper(g, new RectangleF(tr.Left + Math.Min(ns.Width, tr.Width) + Theme.Px(5), tr.Top + (tr.Height - s) / 2f, s, s));
        }

        /// <summary>Space under the name for the share bar (the bar sits at the top of it).</summary>
        static int BarSpace { get { return Theme.Px(12); } }

        /// <summary>A rounded track from x0 to x1 with the share filled in the app's colour.</summary>
        /// <summary>A website's icon left of its name, between the guide line and the text; one not on the list shows its first
        /// letter on a small tile in its app's colour.</summary>
        void DrawSiteIcon(Graphics g, AppRow row, Rectangle r, Color back)
        {
            Bitmap bmp = SiteIconFor(row.Name);
            string letter = bmp != null ? bmp.Tag as string : null;
            if (letter != null)
            {
                Color c = ColorFor != null ? ColorFor(row.Parent) : Theme.Other;
                UI.FillRound(g, r.X, r.Y, r.Width, r.Height, 4, Theme.Blend(c, back, Theme.Dark ? 0.34 : 0.22));
                TextRenderer.DrawText(g, letter, Theme.Small, r, Theme.Blend(c, Theme.Fg, Theme.Dark ? 0.35 : 0.5),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            else if (bmp != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(bmp, r);
                g.PixelOffsetMode = PixelOffsetMode.Default;
            }
        }

        static void DrawShareBar(Graphics g, int x0, int x1, int y, int h, double share, Color c)
        {
            int w = x1 - x0;
            if (w < Theme.Px(20)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;   // sharp above and below
            // Material's linear progress: a tinted track, the share flat in the app's colour
            using (GraphicsPath tp = HeroPanel.Rounded(new RectangleF(x0, y, w, h), h / 2f))
            using (var br = new SolidBrush(Theme.Surface2)) g.FillPath(br, tp);
            float fw = (float)(Math.Max(0, Math.Min(1, share)) * w);
            if (fw >= 1)
                using (GraphicsPath fp = HeroPanel.Rounded(new RectangleF(x0, y, Math.Max(fw, h), h), h / 2f))
                using (var br = new SolidBrush(c)) g.FillPath(br, fp);
            g.SmoothingMode = SmoothingMode.Default; g.PixelOffsetMode = PixelOffsetMode.Default;
        }

        /// <summary>Background of website / document rows: a faint tint that groups them under their app.</summary>
        public static Color DetailBack { get { return Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.05 : 0.03); } }

        /// <summary>A small chevron centred on (cx, cy): pointing right when closed, down when open.</summary>
    }

}
