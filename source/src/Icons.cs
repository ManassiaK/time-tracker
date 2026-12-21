using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>
    /// Google's Material icons (Apache License 2.0, github.com/google/material-design-icons), kept as their SVG path data
    /// on the 24-unit grid and drawn filled at any size: the side rail, the Back button, the hero's chip. No icon font, no
    /// files. A new icon is one row in <see cref="Data"/> (copy the "d" of the icon's 24 px SVG).
    /// </summary>
    public static class Icons
    {
        static readonly Dictionary<string, string> Data = new Dictionary<string, string>
        {
            { "home", "M10 20v-6h4v6h5v-8h3L12 3 2 12h3v8z" },
            { "bar_chart", "M5 9.2h3V19H5zM10.6 5h2.8v14h-2.8zm5.6 8H19v6h-2.8z" },
            { "build", "M22.7 19l-9.1-9.1c.9-2.3.4-5-1.5-6.9-2-2-5-2.4-7.4-1.3L9 6 6 9 1.6 4.7C.4 7.1.9 10.1 2.9 12.1c1.9 1.9 4.6 2.4 6.9 1.5l9.1 9.1c.4.4 1 .4 1.4 0l2.3-2.3c.5-.4.5-1.1.1-1.4z" },
            { "trophy", "M19 5h-2V3H7v2H5c-1.1 0-2 .9-2 2v1c0 2.55 1.92 4.63 4.39 4.94.63 1.5 1.98 2.63 3.61 2.96V19H7v2h10v-2h-4v-3.1c1.63-.33 2.98-1.46 3.61-2.96C19.08 12.63 21 10.55 21 8V7c0-1.1-.9-2-2-2zM5 8V7h2v3.82C5.84 10.4 5 9.3 5 8zm14 0c0 1.3-.84 2.4-2 2.82V7h2v1z" },
            { "settings", "M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58a.49.49 0 0 0 .12-.61l-1.92-3.32a.488.488 0 0 0-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54a.484.484 0 0 0-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58a.49.49 0 0 0-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z" },
            { "upgrade", "M16 18v2H8v-2h8zM11 7.99V16h2V7.99h3L12 4 8 7.99h3z" },
            { "arrow_back", "M20 11H7.83l5.59-5.59L12 4l-8 8 8 8 1.41-1.41L7.83 13H20v-2z" },
            { "arrow_upward", "M4 12l1.41 1.41L11 7.83V20h2V7.83l5.58 5.59L20 12l-8-8-8 8z" },
            { "arrow_downward", "M20 12l-1.41-1.41L13 16.17V4h-2v12.17l-5.58-5.59L4 12l8 8 8-8z" },
            { "check", "M9 16.17 4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z" },
            { "schedule", "M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z" },
            { "pause", "M6 19h4V5H6v14zm8-14v14h4V5h-4z" },
            { "remove", "M19 13H5v-2h14v2z" }
        };

        static readonly Dictionary<string, GraphicsPath> Parsed = new Dictionary<string, GraphicsPath>();

        /// <summary>Whether there is an icon of this name.</summary>
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }

        /// <summary>Fill the icon into a square of <paramref name="size"/> pixels at (x, y). Unknown names draw nothing.</summary>
        public static void Draw(Graphics g, string name, float x, float y, float size, Color color)
        {
            GraphicsPath p = PathOf(name);
            if (p == null || size <= 0) return;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var copy = (GraphicsPath)p.Clone())
            using (var m = new Matrix())
            using (var br = new SolidBrush(color))
            {
                m.Translate(x, y);
                m.Scale(size / 24f, size / 24f);
                copy.Transform(m);
                g.FillPath(br, copy);
            }
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>The icon centred on (cx, cy).</summary>
        public static void DrawCentred(Graphics g, string name, float cx, float cy, float size, Color color)
        {
            Draw(g, name, cx - size / 2f, cy - size / 2f, size, color);
        }

        static GraphicsPath PathOf(string name)
        {
            string d;
            if (name == null || !Data.TryGetValue(name, out d)) return null;
            lock (Parsed)
            {
                GraphicsPath p;
                if (!Parsed.TryGetValue(name, out p)) { p = Parse(d); Parsed[name] = p; }
                return p;
            }
        }

        /// <summary>SVG path data to a GraphicsPath (M L H V C S Q T A Z, upper and lower case; arcs without rotation,
        /// which is all the Material icons use). Filled by the non-zero rule, as SVG does.</summary>
        public static GraphicsPath Parse(string d)
        {
            var path = new GraphicsPath(FillMode.Winding);
            var nums = new List<float>();
            float cx = 0, cy = 0, sx = 0, sy = 0, lcx = 0, lcy = 0;   // current point, subpath start, last control point
            char last = ' ';
            int i = 0;
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                if (!char.IsLetter(c)) { i++; continue; }
                i++;
                nums.Clear();
                while (true)
                {
                    float v;
                    int n = Number(d, i, out v);
                    if (n == 0) break;
                    nums.Add(v);
                    i += n;
                }
                bool rel = char.IsLower(c);
                char cmd = char.ToUpperInvariant(c);
                int k = 0;
                if (cmd == 'Z') { path.CloseFigure(); cx = sx; cy = sy; last = 'Z'; continue; }
                do
                {
                    float ox = rel ? cx : 0, oy = rel ? cy : 0;
                    switch (cmd)
                    {
                        case 'M':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            cx = ox + nums[k]; cy = oy + nums[k + 1]; k += 2;
                            if (k == 2) { path.StartFigure(); sx = cx; sy = cy; }
                            else path.AddLine(cx, cy, cx, cy);
                            cmd = 'L';   // more pairs after a move are lines
                            continue;
                        case 'L':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            { float nx = ox + nums[k], ny = oy + nums[k + 1]; path.AddLine(cx, cy, nx, ny); cx = nx; cy = ny; k += 2; }
                            break;
                        case 'H':
                            { float nx = (rel ? cx : 0) + nums[k]; path.AddLine(cx, cy, nx, cy); cx = nx; k += 1; }
                            break;
                        case 'V':
                            { float ny = (rel ? cy : 0) + nums[k]; path.AddLine(cx, cy, cx, ny); cy = ny; k += 1; }
                            break;
                        case 'C':
                            if (k + 5 >= nums.Count) { k = nums.Count; break; }
                            {
                                float x1 = ox + nums[k], y1 = oy + nums[k + 1], x2 = ox + nums[k + 2], y2 = oy + nums[k + 3], x = ox + nums[k + 4], y = oy + nums[k + 5];
                                path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                                lcx = x2; lcy = y2; cx = x; cy = y; k += 6;
                            }
                            break;
                        case 'S':
                            if (k + 3 >= nums.Count) { k = nums.Count; break; }
                            {
                                bool smooth = last == 'C' || last == 'S';
                                float x1 = smooth ? 2 * cx - lcx : cx, y1 = smooth ? 2 * cy - lcy : cy;
                                float x2 = ox + nums[k], y2 = oy + nums[k + 1], x = ox + nums[k + 2], y = oy + nums[k + 3];
                                path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                                lcx = x2; lcy = y2; cx = x; cy = y; k += 4;
                            }
                            break;
                        case 'Q':
                            if (k + 3 >= nums.Count) { k = nums.Count; break; }
                            {
                                float qx = ox + nums[k], qy = oy + nums[k + 1], x = ox + nums[k + 2], y = oy + nums[k + 3];
                                path.AddBezier(cx, cy, cx + 2f / 3f * (qx - cx), cy + 2f / 3f * (qy - cy), x + 2f / 3f * (qx - x), y + 2f / 3f * (qy - y), x, y);
                                lcx = qx; lcy = qy; cx = x; cy = y; k += 4;
                            }
                            break;
                        case 'T':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            {
                                bool smooth = last == 'Q' || last == 'T';
                                float qx = smooth ? 2 * cx - lcx : cx, qy = smooth ? 2 * cy - lcy : cy, x = ox + nums[k], y = oy + nums[k + 1];
                                path.AddBezier(cx, cy, cx + 2f / 3f * (qx - cx), cy + 2f / 3f * (qy - cy), x + 2f / 3f * (qx - x), y + 2f / 3f * (qy - y), x, y);
                                lcx = qx; lcy = qy; cx = x; cy = y; k += 2;
                            }
                            break;
                        case 'A':
                            if (k + 6 >= nums.Count) { k = nums.Count; break; }
                            {
                                float x = ox + nums[k + 5], y = oy + nums[k + 6];
                                Arc(path, cx, cy, nums[k], nums[k + 1], nums[k + 3] != 0, nums[k + 4] != 0, x, y);
                                cx = x; cy = y; k += 7;
                            }
                            break;
                        default:
                            k = nums.Count;
                            break;
                    }
                    last = cmd;
                } while (k < nums.Count);
                last = cmd;
            }
            return path;
        }

        /// <summary>An SVG arc from (x1, y1) to (x2, y2), its ellipse unrotated (SVG spec, appendix F.6.5).</summary>
        static void Arc(GraphicsPath path, float x1, float y1, float rx, float ry, bool large, bool sweep, float x2, float y2)
        {
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (rx < 1e-4f || ry < 1e-4f || (x1 == x2 && y1 == y2)) { path.AddLine(x1, y1, x2, y2); return; }
            double dx = (x1 - x2) / 2.0, dy = (y1 - y2) / 2.0;
            double lambda = dx * dx / (rx * rx) + dy * dy / (ry * ry);
            if (lambda > 1) { rx *= (float)Math.Sqrt(lambda); ry *= (float)Math.Sqrt(lambda); }
            double num = rx * rx * ry * ry - rx * rx * dy * dy - ry * ry * dx * dx, den = rx * rx * dy * dy + ry * ry * dx * dx;
            double coef = den <= 0 ? 0 : Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
            double cxp = coef * rx * dy / ry, cyp = -coef * ry * dx / rx;
            double ccx = cxp + (x1 + x2) / 2.0, ccy = cyp + (y1 + y2) / 2.0;
            double a1 = Math.Atan2((dy - cyp) / ry, (dx - cxp) / rx), a2 = Math.Atan2((-dy - cyp) / ry, (-dx - cxp) / rx);
            double delta = a2 - a1;
            if (sweep && delta < 0) delta += 2 * Math.PI;
            else if (!sweep && delta > 0) delta -= 2 * Math.PI;
            path.AddArc((float)(ccx - rx), (float)(ccy - ry), 2 * rx, 2 * ry, (float)(a1 * 180 / Math.PI), (float)(delta * 180 / Math.PI));
        }

        /// <summary>One number of path data at <paramref name="at"/> (after any separators): its length in characters, 0 when
        /// none starts there. ".5.5" is two numbers, as are "1-2" and "1e-2.5" (SVG's compact forms).</summary>
        static int Number(string d, int at, out float value)
        {
            value = 0;
            int i = at;
            while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ',')) i++;
            int start = i;
            if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++;
            bool digits = false, dot = false;
            while (i < d.Length)
            {
                char c = d[i];
                if (c >= '0' && c <= '9') { digits = true; i++; }
                else if (c == '.' && !dot) { dot = true; i++; }
                else break;
            }
            if (!digits) return 0;
            if (i < d.Length && (d[i] == 'e' || d[i] == 'E'))
            {
                int j = i + 1;
                if (j < d.Length && (d[j] == '-' || d[j] == '+')) j++;
                if (j < d.Length && d[j] >= '0' && d[j] <= '9') { i = j; while (i < d.Length && d[i] >= '0' && d[i] <= '9') i++; }
            }
            value = float.Parse(d.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            return i - at;
        }
    }
}
