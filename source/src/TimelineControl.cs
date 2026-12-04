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

        public TimelineControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public void SetSegments(List<Segment> segs)
        {
            _segs = segs ?? new List<Segment>();
            _hover = -1;
            Invalidate();
        }

        // same horizontal margins as ChartControl, so 2 PM here sits under the 2 PM bar
        float Left0 { get { return 40 * Theme.S; } }
        float Width0 { get { return Math.Max(1, ClientSize.Width - 40 * Theme.S - 4 * Theme.S); } }
        /// <summary>Seconds after midnight where the strip starts (the day-start hour).</summary>
        public double Origin;
        /// <summary>Hour positions (night hours narrower). Null = evenly spaced. Must be the chart's axis.</summary>
        public HourAxis Axis;
        float X(double sec)
        {
            double f = Axis != null ? Axis.At(sec - Origin) : (sec - Origin) / 86400.0;
            return Left0 + (float)f * Width0;
        }

        /// <summary>The timeline second under x (X turned around), rounded to the minute.</summary>
        public double SecondsAt(float x)
        {
            double f = Math.Max(0, Math.Min(1, (x - Left0) / Width0)), after;
            if (f >= 1) after = 86400;
            else if (Axis == null) after = f * 86400;
            else
            {
                int slot = Math.Max(0, Axis.SlotAt(f));
                after = (slot + (f - Axis.Left(slot)) / Axis.Width(slot)) * 3600;
            }
            return Origin + Math.Round(after / 60) * 60;
        }

        // ---- choosing a stretch: drag across the strip; RangeSelected gets it (a minute or more) on release.
        // The shading stays until ClearSelection, so it shows what the menu that opens will act on.
        public event Action<double, double> RangeSelected;
        public event Action<double, double> Dragging;   // the stretch so far, while the mouse is down
        double _dragFrom = -1, _selA = -1, _selB = -1;
        public bool IsDragging { get { return _dragFrom >= 0; } }
        public bool HasSelection { get { return _selB > _selA && _selA >= 0; } }

        public void ClearSelection() { _dragFrom = _selA = _selB = -1; Invalidate(); }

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
            float top = Theme.Px(3), h = ClientSize.Height - Theme.Px(6);
            using (var track = new SolidBrush(Theme.Hover)) g.FillRectangle(track, Left0, top, Width0, h);
            if (Axis != null)
                using (var shade = new SolidBrush(Theme.Blend(Theme.Fg, Theme.Bg, Theme.Dark ? 0.14 : 0.11)))
                    for (int i = 0; i < 24; i++)
                        if (Axis.IsNightSlot(i)) g.FillRectangle(shade, Left0 + (float)(Axis.Left(i) * Width0), top, (float)(Axis.Width(i) * Width0), h);
            for (int i = 0; i < _segs.Count; i++)
            {
                Segment s = _segs[i];
                float x0 = X(s.Start), x1 = Math.Max(X(s.End), x0 + 1);
                Color c = ColorFor != null ? ColorFor(s) : Theme.Other;
                if (i == _hover) c = Theme.Blend(c, Theme.Fg, 0.75);
                using (var br = new SolidBrush(c)) g.FillRectangle(br, x0, top, x1 - x0, h);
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
            if (found == _hover) return;
            _hover = found;
            Invalidate();
            Action<Segment> h = HoverChanged;
            if (h != null) h(found >= 0 ? _segs[found] : null);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover < 0) return;
            _hover = -1;
            Invalidate();
            Action<Segment> h = HoverChanged;
            if (h != null) h(null);
        }
    }

}
