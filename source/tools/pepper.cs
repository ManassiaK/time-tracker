using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using TimeTracker;

/// <summary>
/// The spicy pepper (CoreSpicy.cs), drawn once on this PC and built into the exe as assets\pepper.png (PepperIcon.cs).
/// A chili modelled in 3D: balls swept along a curve make the body and the stem, the green cap is painted on the body's
/// shoulder, two lights and a gloss shade it. Each of PepperIcon.Sizes is drawn on its own with many samples a pixel (a
/// thin stem stays at least a pixel and a half wide), in colour (up to PepperIcon.ColourMax) and as a two-tone mask for the
/// medals.
/// Usage: pepper.exe outDir [write]   sheets in outDir; write: also assets\pepper.png
/// </summary>
static class PepperTool
{
    static int Main(string[] args)
    {
        string outDir = args[0];
        bool write = args.Length > 1 && args[1].Equals("write", StringComparison.OrdinalIgnoreCase);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int max = PepperIcon.MaxSize;
        var strip = new Bitmap(PepperIcon.OffsetOf(max) + max, 2 * max, PixelFormat.Format32bppArgb);
        foreach (int s in PepperIcon.Sizes)
        {
            Bitmap colour, mask;
            Render(s, out colour, out mask);
            using (Graphics g = Graphics.FromImage(strip))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                if (s <= PepperIcon.ColourMax) g.DrawImage(colour, new Rectangle(PepperIcon.OffsetOf(s), 0, s, s), 0, 0, s, s, GraphicsUnit.Pixel);
                g.DrawImage(mask, new Rectangle(PepperIcon.OffsetOf(s), max, s, s), 0, 0, s, s, GraphicsUnit.Pixel);
            }
            colour.Dispose(); mask.Dispose();
        }
        PepperIcon.Use(strip);   // the medals on the sheet draw from it
        Bitmap big, bigMask;
        Render(320, out big, out bigMask);
        big.Save(Path.Combine(outDir, "pepper-320.png"), ImageFormat.Png);
        Sheet(strip, big, bigMask, Path.Combine(outDir, "sheet.png"));
        strip.Save(Path.Combine(outDir, "strip.png"), ImageFormat.Png);
        if (write)
        {
            strip.Save(@"assets\pepper.png", ImageFormat.Png);
            Console.WriteLine("Wrote assets\\pepper.png (" + new FileInfo(@"assets\pepper.png").Length / 1024 + " KB)");
        }
        Console.WriteLine("Sheets in " + outDir + " (" + watch.Elapsed.TotalSeconds.ToString("0.0") + " s)");
        return 0;
    }

    // ---- the model -------------------------------------------------------------------------------------------------

    struct V
    {
        public double X, Y, Z;
        public V(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V operator +(V a, V b) { return new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V operator -(V a, V b) { return new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V operator *(V a, double k) { return new V(a.X * k, a.Y * k, a.Z * k); }
        public double Dot(V b) { return X * b.X + Y * b.Y + Z * b.Z; }
        public V Cross(V b) { return new V(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X); }
        public double Len { get { return Math.Sqrt(Dot(this)); } }
        public V Unit { get { double l = Len; return l > 0 ? this * (1 / l) : this; } }
    }

    static V Bez(V a, V b, V c, V d, double t)
    {
        double u = 1 - t;
        return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
    }

    /// <summary>Balls along a curve, closer together where it is thin: their outer surface is a smooth tube.</summary>
    class Tube
    {
        public V[] C; public double[] R, T;
        public static Tube Along(V p0, V p1, V p2, V p3, Func<double, double> radius)
        {
            const int dense = 6000;
            var c = new List<V>(); var r = new List<double>(); var t = new List<double>();
            V last = Bez(p0, p1, p2, p3, 0);
            double since = double.MaxValue;
            for (int i = 0; i <= dense; i++)
            {
                double ti = i / (double)dense, ri = radius(ti);
                V p = Bez(p0, p1, p2, p3, ti);
                if (i > 0) since += (p - last).Len;
                last = p;
                if (since >= ri / 40 || i == dense) { c.Add(p); r.Add(ri); t.Add(ti); since = 0; }

            }
            return new Tube { C = c.ToArray(), R = r.ToArray(), T = t.ToArray() };
        }
    }

    class Model
    {
        public Tube Body, Stem;
        public V B0, A, E1, E2;   // the shoulder's centre, the axis out through the cap, two directions across it
        public double R0;         // the shoulder's radius
        public double MinX, MinY, Span;
        public double MaskCap, Gap;   // the mask's cap and the gap round it (radians from the axis)
        public const double LeafTurn = -Math.PI / 2;   // a leaf of the cap points straight at the eye, down the front

        /// <summary>How far the green cap reaches from the axis (radians) at an angle around it: five pointed leaves.</summary>
        public double Cap(double phi)
        {
            double s = Math.Abs(Math.Sin(2.5 * (phi - LeafTurn)));
            return 0.60 + 1.05 * Math.Pow(1 - s, 1.5);
        }
    }

    /// <summary>How far the pepper leans: the stem a little to the right, the tip to the left.</summary>
    const double Lean = 20 * Math.PI / 180;

    /// <summary>Turns the whole pepper in the picture's plane, round a point near its middle (the lights stay put).</summary>
    static void Turn(Model m, double a)
    {
        double c = Math.Cos(a), s = Math.Sin(a);
        var mid = new V(0.5, 0.6, 0);
        Func<V, V> dir = v => new V(v.X * c - v.Y * s, v.X * s + v.Y * c, v.Z);
        Func<V, V> pt = v => dir(v - mid) + mid;
        foreach (Tube t in new[] { m.Body, m.Stem })
            for (int i = 0; i < t.C.Length; i++) t.C[i] = pt(t.C[i]);
        m.B0 = pt(m.B0); m.A = dir(m.A); m.E1 = dir(m.E1); m.E2 = dir(m.E2);
    }

    /// <summary>The chili for an icon of <paramref name="size"/> pixels: the stem on top curling right, the body hanging down,
    /// its tip curling left, then all of it leaning by <see cref="Lean"/>. The shoulder tips toward the eye, so the cap shows
    /// from above.</summary>

    static Model Build(int size)
    {
        double px = 1.0 / size;   // about a pixel, before fitting
        var m = new Model();
        V b0 = new V(0.50, 0.30, 0.22), b1 = new V(0.50, 0.55, 0.04), b2 = new V(0.66, 0.78, -0.05), b3 = new V(0.42, 0.99, -0.10);
        double tipR = Math.Max(0.012, 0.75 * px);
        Func<double, double> bodyR = t =>
        {
            double shape = Math.Pow(1 - t, 1.2) * (1 + 1.4 * t);
            return tipR + (0.225 - tipR) * shape;
        };
        m.Body = Tube.Along(b0, b1, b2, b3, bodyR);
        m.B0 = b0; m.R0 = bodyR(0);
        m.MaskCap = 0.95;

        m.Gap = Math.Max(0.14, 1.4 * px / m.R0);


        m.A = (b0 - Bez(b0, b1, b2, b3, 0.02)).Unit;
        m.E1 = m.A.Cross(new V(0, 0, 1)).Unit;
        m.E2 = m.A.Cross(m.E1).Unit;
        V pole = b0 + m.A * m.R0;
        double stemR = Math.Max(0.044, 0.85 * px);
        V s0 = pole - m.A * 0.06, s1 = pole + m.A * 0.07, s2 = pole + new V(0.01, -0.16, 0.10), s3 = pole + new V(0.08, -0.24, 0.08);


        m.Stem = Tube.Along(s0, s1, s2, s3, t => stemR * (1.45 - 0.45 * Math.Min(1, t * 2.2)));
        Turn(m, Lean);

        // fit the whole outline into the square, a little in from its edges
        double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
        foreach (Tube tb in new[] { m.Body, m.Stem })
            for (int i = 0; i < tb.C.Length; i++)
            {
                x0 = Math.Min(x0, tb.C[i].X - tb.R[i]); x1 = Math.Max(x1, tb.C[i].X + tb.R[i]);
                y0 = Math.Min(y0, tb.C[i].Y - tb.R[i]); y1 = Math.Max(y1, tb.C[i].Y + tb.R[i]);
            }
        double span = Math.Max(x1 - x0, y1 - y0), pad = span * Math.Max(0.02, 0.35 / size);
        m.Span = span + 2 * pad;
        m.MinX = (x0 + x1) / 2 - m.Span / 2; m.MinY = (y0 + y1) / 2 - m.Span / 2;
        return m;
    }

    // ---- drawing ---------------------------------------------------------------------------------------------------

    struct Hit { public double Z; public int Part, I; public V N, P; }

    static void Cast(Tube t, int part, List<int> rows, double x, double y, ref Hit h)
    {
        foreach (int i in rows)
        {
            V c = t.C[i];
            double dx = x - c.X, dy = y - c.Y, r = t.R[i], d2 = dx * dx + dy * dy;
            if (d2 >= r * r) continue;
            double dz = Math.Sqrt(r * r - d2), z = c.Z + dz;
            if (z > h.Z) { h.Z = z; h.Part = part; h.I = i; h.N = new V(dx / r, dy / r, dz / r); h.P = new V(x, y, z); }
        }
    }

    static List<int> Near(Tube t, double ya, double yb)
    {
        var l = new List<int>();
        for (int i = 0; i < t.C.Length; i++) if (t.C[i].Y + t.R[i] > ya && t.C[i].Y - t.R[i] < yb) l.Add(i);
        return l;
    }

    static void Render(int size, out Bitmap colour, out Bitmap mask)
    {
        Model m = Build(size);
        int k = Math.Max(6, (int)Math.Ceiling(300.0 / size));   // samples across a pixel
        int n = size * k;
        double cell = m.Span / n;
        colour = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        mask = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var cpx = new int[size * size];
        var mpx = new int[size * size];
        for (int py = 0; py < size; py++)
        {
            double ya = m.MinY + py * k * cell, yb = ya + k * cell;
            List<int> body = Near(m.Body, ya, yb), stem = Near(m.Stem, ya, yb);
            for (int pxl = 0; pxl < size; pxl++)
            {
                double r = 0, g = 0, b = 0, cover = 0, red = 0, green = 0;   // the mask leaves a gap round the cap
                for (int sy = 0; sy < k; sy++)
                    for (int sx = 0; sx < k; sx++)
                    {
                        double x = m.MinX + (pxl * k + sx + 0.5) * cell, y = m.MinY + (py * k + sy + 0.5) * cell;
                        var h = new Hit { Z = double.MinValue, Part = -1 };
                        Cast(m.Body, 0, body, x, y, ref h);
                        Cast(m.Stem, 1, stem, x, y, ref h);
                        if (h.Part < 0) continue;
                        double[] c = Shade(m, h);
                        r += c[0]; g += c[1]; b += c[2]; cover++;
                        int kind = MaskKind(m, h);
                        if (kind == 1) green++; else if (kind == 0) red++;
                    }
                int samples = k * k;
                if (cover == 0) continue;
                double a = cover / samples;
                cpx[py * size + pxl] = Argb(a, ToSrgb(r / cover), ToSrgb(g / cover), ToSrgb(b / cover));
                if (red + green > 0) mpx[py * size + pxl] = Argb((red + green) / samples, red / (red + green), green / (red + green), 0);
            }
        }
        Put(colour, cpx);
        Put(mask, mpx);
    }

    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double Smooth(double a, double b, double v) { double t = Clamp((v - a) / (b - a)); return t * t * (3 - 2 * t); }
    static double ToLinear(int c) { double v = c / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
    static double ToSrgb(double v) { v = Clamp(v); return v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055; }
    static int Argb(double a, double r, double g, double b)
    {
        Func<double, int> B = v => (int)Math.Round(Clamp(v) * 255);
        return (B(a) << 24) | (B(r) << 16) | (B(g) << 8) | B(b);
    }
    static void Put(Bitmap bmp, int[] px)
    {
        BitmapData d = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(px, 0, d.Scan0, px.Length); } finally { bmp.UnlockBits(d); }
    }

    static readonly V Key = new V(-0.50, -0.68, 0.78).Unit, Back = new V(0.75, 0.55, 0.25).Unit, Eye = new V(0, 0, 1);
    static readonly double[] Red = { ToLinear(226), ToLinear(28), ToLinear(22) };
    static readonly double[] DeepRed = { ToLinear(150), ToLinear(8), ToLinear(14) };
    static readonly double[] Leaf = { ToLinear(84), ToLinear(166), ToLinear(52) };
    static readonly double[] DeepLeaf = { ToLinear(28), ToLinear(98), ToLinear(36) };
    static readonly double[] CutEnd = { ToLinear(196), ToLinear(214), ToLinear(120) };

    /// <summary>The medals' mask, a plainer pepper: 0 the body, 1 a round cap and the stem, 2 the gap between them.</summary>
    static int MaskKind(Model m, Hit h)
    {
        if (h.Part == 1) return 1;
        V u = (h.P - m.B0).Unit;
        double th = Math.Acos(Math.Max(-1, Math.Min(1, u.Dot(m.A))));
        double cap = m.MaskCap + 0.32 * Math.Pow(1 - Math.Abs(Math.Sin(2.5 * (Math.Atan2(u.Dot(m.E2), u.Dot(m.E1)) - Model.LeafTurn))), 2.2);

        return th < cap ? 1 : th < cap + m.Gap ? 2 : 0;
    }

    /// <summary>The colour (linear light) where the eye meets the pepper.</summary>
    static double[] Shade(Model m, Hit h)
    {
        V n = h.N;
        double[] baseLight, baseDark;
        double gloss, sharp, shadow = 0;
        if (h.Part == 1)
        {
            double t = m.Stem.T[h.I];
            baseLight = Leaf; baseDark = DeepLeaf; gloss = 0.32; sharp = 40;
            if (h.I == m.Stem.C.Length - 1)   // the cut end
            {
                V dir = (m.Stem.C[h.I] - m.Stem.C[h.I - 3]).Unit;
                if (n.Dot(dir) > 0.55) { baseLight = CutEnd; baseDark = Leaf; gloss = 0.1; }
            }
            shadow = 0.35 * (1 - Smooth(0.0, 0.35, t));   // where it leaves the cap
        }
        else
        {
            V u = (h.P - m.B0).Unit;
            double cos = Math.Max(-1, Math.Min(1, u.Dot(m.A))), th = Math.Acos(cos), sin = Math.Max(0.08, Math.Sin(th));
            double phi = Math.Atan2(u.Dot(m.E2), u.Dot(m.E1)), cap = m.Cap(phi);
            double dcap = (m.Cap(phi + 1e-3) - m.Cap(phi - 1e-3)) / 2e-3;
            double slope = dcap / sin, grad = Math.Sqrt(1 + slope * slope);
            double edge = (th - cap) / grad;   // radians across the shoulder to the cap's edge: below 0 on the cap
            V eTh = (u * cos - m.A).Unit, ePhi = m.A.Cross(u).Unit;
            V outward = (eTh - ePhi * slope).Unit;
            if (edge < 0)
            {
                baseLight = Leaf; baseDark = DeepLeaf; gloss = 0.4; sharp = 50;
                double w = 1 - Smooth(0, 0.16, -edge);   // the leaves' rounded edges
                n = (n + outward * (0.85 * w * w)).Unit;
                // darker around the stem
                double near = double.MaxValue;
                for (int i = 0; i < m.Stem.C.Length / 3; i++) near = Math.Min(near, (h.P - m.Stem.C[i]).Len - m.Stem.R[i]);
                shadow = 0.45 * (1 - Smooth(0, 0.07, near));
            }
            else
            {
                baseLight = Red; baseDark = DeepRed; gloss = 0.95; sharp = 70;
                shadow = 0.55 * (1 - Smooth(0, 0.10, edge));   // the cap's shadow on the red
            }
        }
        double diff = Math.Max(0, n.Dot(Key));
        double sky = 0.5 + 0.5 * -n.Y;   // more light from above
        double rim = Math.Pow(1 - Math.Max(0, n.Z), 2) * Math.Max(0, n.Dot(Back));
        V half = (Key + Eye).Unit;
        double nh = Math.Max(0, n.Dot(half));
        double spec = gloss * Math.Pow(nh, sharp) + 0.10 * gloss * Math.Pow(nh, 6);
        double lit = (0.20 + 0.12 * sky + 0.85 * diff) * (1 - shadow);
        var c = new double[3];
        for (int i = 0; i < 3; i++)
        {
            double body = baseDark[i] + (baseLight[i] - baseDark[i]) * Clamp(lit * 1.25);
            body *= 0.45 + 0.75 * lit;
            c[i] = body + 0.45 * rim * baseLight[i] + spec * (1 - shadow);
        }
        return c;
    }

    // ---- the sheet -------------------------------------------------------------------------------------------------


    static Bitmap Cut(Bitmap strip, int s, bool maskRow)
    {
        var b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(strip, new Rectangle(0, 0, s, s), PepperIcon.OffsetOf(s), maskRow ? PepperIcon.MaxSize : 0, s, s, GraphicsUnit.Pixel);
        }
        return b;
    }

    static void Sheet(Bitmap strip, Bitmap big, Bitmap bigMask, string file)
    {
        int[] sizes = Array.FindAll(PepperIcon.Sizes, s => s <= PepperIcon.ColourMax);

        int w = 1500, h = 1000;
        using (var sheet = new Bitmap(w, h))
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(128, 128, 128));
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            for (int theme = 0; theme < 2; theme++)
            {
                Theme.Init(theme == 1);
                int top = theme * 500;
                using (var bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, 0, top, w, 500);
                using (var fg = new SolidBrush(Theme.Fg))
                using (var f = new Font("Segoe UI", 9f))
                using (var f2 = new Font("Segoe UI", 18f))
                {
                    g.DrawString("1:1, and as the app draws it", f, fg, 10, top + 8);
                    int x = 60;
                    foreach (int s in sizes)
                    {
                        using (Bitmap p = Cut(strip, s, false)) Draw(g, p, x, top + 30);
                        GamePaint.DrawPepper(g, new RectangleF(x, top + 120, s, s));

                        x += s + 10;
                    }

                    // zoomed: 14 and 27 pixels, eight times
                    int zx = 60;
                    foreach (int s in new[] { 14, 26 })

                    {
                        using (Bitmap p = Cut(strip, s, false))
                        {
                            g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.DrawImage(p, new Rectangle(zx, top + 200, s * 8, s * 8), 0, 0, s, s, GraphicsUnit.Pixel);
                            g.PixelOffsetMode = PixelOffsetMode.Default;
                        }
                        zx += s * 8 + 20;
                    }
                    // in a row of text, like the app list at 90% and at 200%
                    g.DrawString("Some game", f, fg, 600, top + 210);
                    SizeF ts = g.MeasureString("Some game", f);
                    using (Bitmap p = Cut(strip, 14, false)) Draw(g, p, 600 + (int)ts.Width, top + 210 + (int)(ts.Height - 14) / 2);
                    g.DrawString("Some game", f2, fg, 600, top + 250);
                    ts = g.MeasureString("Some game", f2);
                    using (Bitmap p = Cut(strip, 31, false)) Draw(g, p, 600 + (int)ts.Width, top + 250 + (int)(ts.Height - 31) / 2);
                    // medals: the mask in white and a darker cap
                    int mx = 600;
                    foreach (int tier in new[] { 0, 1, 2, 3, 4 })
                    {
                        GamePaint.DrawMedal(g, new RectangleF(mx, top + 320, 64, 64), "pepper", tier);
                        mx += 80;
                    }
                    GamePaint.DrawMedal(g, new RectangleF(600, top + 395, 100, 100), "pepper", 0);
                    GamePaint.DrawMedal(g, new RectangleF(720, top + 395, 100, 100), "pepper", 3);
                    GamePaint.DrawMedal(g, new RectangleF(840, top + 410, 40, 40), "pepper", 3);
                    GamePaint.DrawMedal(g, new RectangleF(900, top + 410, 40, 40), "flame", 3);

                    g.DrawImage(big, new Rectangle(1080, top + 20, 320, 320));
                    g.DrawImage(bigMask, new Rectangle(1080, top + 345, 150, 150));
                }
            }
            sheet.Save(file, ImageFormat.Png);
            // the medals and the text rows, three times as big
            using (var zoom = new Bitmap(400 * 3, 300 * 3 * 2))
            using (Graphics z = Graphics.FromImage(zoom))
            {
                z.InterpolationMode = InterpolationMode.NearestNeighbor;
                z.PixelOffsetMode = PixelOffsetMode.Half;
                z.DrawImage(sheet, new Rectangle(0, 0, 1200, 900), new Rectangle(590, 200, 400, 300), GraphicsUnit.Pixel);
                z.DrawImage(sheet, new Rectangle(0, 900, 1200, 900), new Rectangle(590, 700, 400, 300), GraphicsUnit.Pixel);
                zoom.Save(Path.Combine(Path.GetDirectoryName(file), "zoom.png"), ImageFormat.Png);
            }

        }
    }

    static void Draw(Graphics g, Bitmap p, int x, int y)
    {
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(p, new Rectangle(x, y, p.Width, p.Height), 0, 0, p.Width, p.Height, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }
}
