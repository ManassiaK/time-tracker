using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace TimeTracker
{
    /// <summary>
    /// The pepper on spicy rows and medals (CoreSpicy.cs), built into the exe from assets\pepper.png (about 25 KB).
    /// tools\pepper.cs drew it once on the developer's PC, each of <see cref="Sizes"/> on its own, side by side: the colour pepper
    /// in the top row (up to <see cref="ColourMax"/>: rows never need more), and under it a mask the medals tint (red: the body,
    /// green: the cap and the stem). A pepper is drawn at the nearest of those sizes (at most a tenth off), pixel for pixel; only
    /// past the biggest is one scaled. A size is cut out of the picture the first time it is drawn and kept (a few KB).
    /// </summary>
    public static class PepperIcon
    {
        /// <summary>The sizes drawn, each about a fifth bigger than the one before.</summary>
        public static readonly int[] Sizes = { 8, 10, 12, 14, 16, 19, 22, 26, 31, 37, 44, 52, 62, 74, 88 };
        public static int MinSize { get { return Sizes[0]; } }
        public static int MaxSize { get { return Sizes[Sizes.Length - 1]; } }
        /// <summary>The biggest colour pepper (the medals' mask goes up to <see cref="MaxSize"/>).</summary>
        public const int ColourMax = 62;
        const string Resource = "TimeTracker.pepper.png";
        static readonly object Lock = new object();
        static readonly Dictionary<int, Bitmap> Cache = new Dictionary<int, Bitmap>();   // size, or -size for the mask
        static Bitmap _strip;   // tools\pepper.cs: a picture not built in yet

        /// <summary>Where one of <see cref="Sizes"/> starts in the picture: the sizes before it, side by side.</summary>
        public static int OffsetOf(int size)
        {
            int x = 0;
            foreach (int s in Sizes)
            {
                if (s == size) return x;
                x += s;
            }
            throw new ArgumentException("not a pepper size: " + size);
        }

        /// <summary>The colour pepper's drawn size nearest to <paramref name="want"/> pixels.</summary>
        public static int Snap(int want) { return Snap(want, ColourMax); }

        static int Snap(int want, int max)
        {
            int best = Sizes[0];
            foreach (int s in Sizes)
                if (s <= max && Math.Abs(Math.Log(s / (double)Math.Max(1, want))) < Math.Abs(Math.Log(best / (double)Math.Max(1, want)))) best = s;
            return best;
        }

        /// <summary>Whether the exe has the picture.</summary>
        public static bool Built { get { return Get(MinSize, false) != null; } }

        /// <summary>tools\pepper.cs: draw from this picture instead of the built-in one.</summary>
        public static void Use(Bitmap strip)
        {
            lock (Lock)
            {
                foreach (Bitmap b in Cache.Values) if (b != null) b.Dispose();
                Cache.Clear();
                _strip = strip;
            }
        }

        /// <summary>The colour pepper, centred in r at the nearest drawn size (whole pixels, pixel for pixel).</summary>
        public static void Draw(Graphics g, RectangleF r) { Blit(g, r, false, null); }

        /// <summary>The pepper's outline filling r: the body in <paramref name="body"/>, the cap and the stem in
        /// <paramref name="stem"/> (a medal's glyph).</summary>
        public static void DrawMask(Graphics g, RectangleF r, Color body, Color stem)
        {
            var cm = new ColorMatrix(new[]
            {
                new[] { body.R / 255f, body.G / 255f, body.B / 255f, 0f, 0f },   // red: the body
                new[] { stem.R / 255f, stem.G / 255f, stem.B / 255f, 0f, 0f },   // green: the cap and the stem
                new[] { 0f, 0f, 0f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f },
            });
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                Blit(g, r, true, ia);
            }
        }

        static void Blit(Graphics g, RectangleF r, bool mask, ImageAttributes ia)
        {
            int want = (int)Math.Round(Math.Min(r.Width, r.Height));
            if (want <= 0) return;
            int max = mask ? MaxSize : ColourMax;
            int size = want < MinSize || want > max ? want : Snap(want, max);   // a drawn size when there is one near
            Bitmap b = Get(size, mask);
            if (b == null) return;
            var dest = new Rectangle((int)Math.Round(r.X + (r.Width - size) / 2f), (int)Math.Round(r.Y + (r.Height - size) / 2f), size, size);
            InterpolationMode im = g.InterpolationMode;
            PixelOffsetMode pm = g.PixelOffsetMode;
            bool exact = b.Width == size;
            g.InterpolationMode = exact ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = exact ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
            g.DrawImage(b, dest, 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
            g.InterpolationMode = im;
            g.PixelOffsetMode = pm;
        }

        static Bitmap Get(int size, bool mask)
        {
            int at = Snap(size, mask ? MaxSize : ColourMax), key = mask ? -at : at;


            lock (Lock)
            {
                Bitmap b;
                if (Cache.TryGetValue(key, out b)) return b;
                try
                {
                    var cut = new Rectangle(OffsetOf(at), mask ? MaxSize : 0, at, at);
                    if (_strip != null) b = _strip.Clone(cut, PixelFormat.Format32bppArgb);
                    else
                        using (Stream s = typeof(PepperIcon).Assembly.GetManifestResourceStream(Resource))
                            if (s != null)
                                using (var strip = new Bitmap(s))
                                    b = strip.Clone(cut, PixelFormat.Format32bppArgb);
                }
                catch (Exception ex) { Log.Error("pepper icon", ex); b = null; }
                Cache[key] = b;
                return b;
            }
        }
    }
}
