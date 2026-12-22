using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>A 24-hour strip showing which app was in front at each moment. Lines up with the hourly chart.</summary>
    public sealed class TimelineControl : Control
    {
        List<Segment> _segs = new List<Segment>();
        public Func<Segment, Color> ColorFor;
        int _hover = -1;
        public event Action<Segment> HoverChanged;   // null when nothing is under the mouse
        /// <summary>The gap between two stretches under the mouse (a break, time away), or null when it leaves one.</summary>
        public event Action<Break> GapHoverChanged;
        Break _gap;
        /// <summary>The gap under the mouse, if any (for tests).</summary>
        public Break HoverGap { get { return _gap; } }
        /// <summary>The stretch under the mouse, if any.</summary>
        public Segment HoverSegment { get { return _hover >= 0 && _hover < _segs.Count ? _segs[_hover] : null; } }

        public TimelineControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            _grow = new Motion(this, Spring.DefaultSpatial, 1);
        }

        readonly Motion _grow;
        /// <summary>Another day: its stretches open from their middle, with the chart's bars.</summary>
        public void Grow() { _grow.Run(0, 1); }

        public void SetSegments(List<Segment> segs)
        {
            bool hadSeg = _hover >= 0, hadGap = _gap != null;
            _segs = segs ?? new List<Segment>();
            _hover = -1;
            _gap = null;
            Invalidate();
            if (_mouseX >= 0) HoverAt(_mouseX);   // the mouse is still there: what it points at now
            Nothing(hadSeg && _hover < 0, hadGap && _gap == null);
        }
        int _mouseX = -1;   // where the mouse is on the strip, -1 when it isn't

        /// <summary>Tells whoever shows the text of a stretch or a gap that it is no longer pointed at.</summary>
        void Nothing(bool seg, bool gap)
        {
            Action<Segment> h = HoverChanged;
            if (h != null && seg) h(null);
            Action<Break> gh = GapHoverChanged;
            if (gh != null && gap) gh(null);
        }

        // same horizontal margins as ChartControl, so 2 PM here sits under the 2 PM bar
        float Left0 { get { return 46 * Theme.S; } }   // the chart's left margin: the two share an axis
        float Width0 { get { return Math.Max(1, ClientSize.Width - 46 * Theme.S - 4 * Theme.S); } }
        /// <summary>Seconds after midnight where the strip starts (the day-start hour).</summary>
        public double Origin;
        /// <summary>Hour positions (unused or night hours narrower). Null = evenly spaced. Must be the chart's axis.</summary>
        public HourAxis Axis;
        float X(double sec)
        {
            double f = Axis != null ? Axis.At(sec - Origin) : (sec - Origin) / 86400.0;
            return Left0 + (float)f * Width0;
        }

        /// <summary>Where a timeline second is drawn (tests hover there).</summary>
        public float XOf(double sec) { return X(sec); }

        /// <summary>The timeline second under x (X turned around), rounded to the minute.</summary>
        public double SecondsAt(float x) { return Origin + Math.Round((ExactAt(x) - Origin) / 60) * 60; }

        double ExactAt(float x)
        {
            double f = Math.Max(0, Math.Min(1, (x - Left0) / Width0)), after;
            if (f >= 1) after = 86400;
            else if (Axis == null) after = f * 86400;
            else
            {
                int slot = Math.Max(0, Axis.SlotAt(f));
                after = (slot + (f - Axis.Left(slot)) / Axis.Width(slot)) * 3600;
            }
            return Origin + after;
        }

        // ---- choosing a stretch: drag across the strip; RangeSelected gets it (a minute or more) on release.
        // The shading stays until ClearSelection, so it shows what the menu that opens will act on.
        public event Action<double, double> RangeSelected;
        public event Action<double, double> Dragging;   // the stretch so far, while the mouse is down
        double _dragFrom = -1, _selA = -1, _selB = -1;
        public bool IsDragging { get { return _dragFrom >= 0; } }
        public bool HasSelection { get { return _selB > _selA && _selA >= 0; } }

        public void ClearSelection()
        {
            bool had = _selA >= 0;
            _dragFrom = _selA = _selB = -1;
            Invalidate();
            if (!had) return;
            _hover = -1; _gap = null;   // the text still tells the stretch that was being chosen
            Nothing(true, true);
        }

        /// <summary>Select [a, b) as a drag would (for tests and the keyboard-free path), and tell RangeSelected.</summary>
        public void SelectRange(double a, double b)
        {
            _selA = Math.Min(a, b); _selB = Math.Max(a, b);
            Invalidate();
            Action<double, double> h = RangeSelected;
            if (h != null && _selB - _selA >= 60) h(_selA, _selB); else ClearSelection();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || RangeSelected == null) return;
            _dragFrom = SecondsAt(e.X);
            _selA = _selB = _dragFrom;
            Capture = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragFrom < 0) return;
            Capture = false;
            double from = _dragFrom;
            _dragFrom = -1;
            SelectRange(from, SecondsAt(e.X));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            // a fully rounded track in Material's tinted container, the narrow hours a step darker inside it
            float h = Math.Min(ClientSize.Height - Theme.Px(4), Theme.Px(12)), top = (ClientSize.Height - h) / 2f, round = h / 2f / Theme.S;
            UI.FillRound(g, Left0, top, Width0, h, round, Theme.Surface1);
            if (Axis != null)
                using (GraphicsPath track = HeroPanel.Rounded(new RectangleF(Left0, top, Width0, h), h / 2f))
                using (var shade = new SolidBrush(Theme.Surface2))
                {
                    Region clip = g.Clip;
                    g.SetClip(track, CombineMode.Intersect);
                    for (int i = 0; i < 24; i++)
                        if (Axis.IsNarrow(i)) g.FillRectangle(shade, Left0 + (float)(Axis.Left(i) * Width0), top, (float)(Axis.Width(i) * Width0), h);
                    g.Clip = clip;
                }
            for (int i = 0; i < _segs.Count; i++)
            {
                Segment s = _segs[i];
                float x0 = X(s.Start), x1 = Math.Max(X(s.End), x0 + 1);
                if (_grow.Moving) { float mid = (x0 + x1) / 2, half = Math.Max(0.5f, (x1 - x0) / 2 * _grow.F); x0 = mid - half; x1 = mid + half; }
                Color c = ColorFor != null ? ColorFor(s) : Theme.Other;
                if (i == _hover) c = Theme.Blend(c, Theme.Fg, 0.75);
                UI.FillRound(g, x0, top, x1 - x0, h, Math.Min(round, (x1 - x0) / 2f / Theme.S), c);
            }
            if (_gap != null && _hover < 0 && _dragFrom < 0)   // the gap under the mouse: a faint band, so it reads as one stretch
            {
                float a = X(_gap.Start), b = Math.Max(X(_gap.End), a + 1);
                using (var br = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Hover, Theme.Dark ? 0.16 : 0.12))) g.FillRectangle(br, a, top, b - a, h);
            }
            if (_selB > _selA && _selA >= 0)
            {
                float a = X(_selA), b = Math.Max(X(_selB), a + 1);
                using (var sel = new SolidBrush(Color.FromArgb(110, Theme.Bg))) g.FillRectangle(sel, a, 0, b - a, ClientSize.Height);
                using (var pen = new Pen(Theme.Accent, Math.Max(1, Theme.S))) g.DrawRectangle(pen, a, 0.5f, b - a, ClientSize.Height - 1.5f);
            }
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right;
            TextRenderer.DrawText(g, "When", Theme.Small, new Rectangle(0, 0, (int)(Left0 - 3 * Theme.S), ClientSize.Height), Theme.Muted, f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HoverAt(e.X);
        }

        /// <summary>What the mouse at x points at: a stretch (HoverChanged) or the gap between two (GapHoverChanged).</summary>
        public void HoverAt(int x)
        {
            _mouseX = x;
            var e = new MouseEventArgs(MouseButtons.None, 0, x, 0, 0);
            if (_dragFrom >= 0)
            {
                double at = SecondsAt(e.X);
                _selA = Math.Min(_dragFrom, at); _selB = Math.Max(_dragFrom, at);
                Action<double, double> dr = Dragging;
                if (dr != null) dr(_selA, _selB);
                Invalidate();
            }
            int found = -1;
            double tol = 3 * Theme.S;   // easier to hit thin slivers
            for (int i = 0; i < _segs.Count; i++)
                if (e.X >= X(_segs[i].Start) - tol && e.X <= X(_segs[i].End) + tol) { found = i; if (e.X >= X(_segs[i].Start) && e.X <= X(_segs[i].End)) break; }
            Break gap = found < 0 && _dragFrom < 0 && e.X >= Left0 && e.X <= Left0 + Width0 ? Service.GapAt(_segs, ExactAt(e.X)) : null;
            bool gapMoved = (gap == null) != (_gap == null) || (gap != null && (gap.Start != _gap.Start || gap.End != _gap.End));
            if (found == _hover && !gapMoved) return;
            bool segMoved = found != _hover;
            _hover = found;
            _gap = gap;
            Invalidate();
            if (segMoved)
            {
                Action<Segment> h = HoverChanged;
                if (h != null) h(found >= 0 ? _segs[found] : null);
            }
            if (gapMoved)
            {
                Action<Break> gh = GapHoverChanged;
                if (gh != null) gh(gap);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mouseX = -1;
            if (_hover < 0 && _gap == null) return;
            bool hadGap = _gap != null, hadSeg = _hover >= 0;
            _hover = -1;
            _gap = null;
            Invalidate();
            Nothing(hadSeg, hadGap);
        }
    }

}
