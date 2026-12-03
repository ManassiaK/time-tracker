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
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right;
            TextRenderer.DrawText(g, "When", Theme.Small, new Rectangle(0, 0, (int)(Left0 - 3 * Theme.S), ClientSize.Height), Theme.Muted, f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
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
