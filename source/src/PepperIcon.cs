using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace TimeTracker
{
    /// <summary>
    /// The pepper on spicy rows and medals (CoreSpicy.cs), built into the exe from assets\pepper.png. tools\pepper.cs drew it
    /// once on the developer's PC, every size from <see cref="MinSize"/> to <see cref="MaxSize"/> on its own, side by side: the
    /// colour pepper in the top row, and under it a mask the medals tint (red: the body, green: the cap and the stem). A size is
    /// cut out of the picture the first time it is drawn and kept (a few KB); other sizes are scaled from the nearest.
    /// </summary>
    public static class PepperIcon
    {
        public const int MinSize = 8, MaxSize = 96;
        const string Resource = "TimeTracker.pepper.png";
        static readonly object Lock = new object();
        static readonly Dictionary<int, Bitmap> Cache = new Dictionary<int, Bitmap>();   // size, or -size for the mask
        static Bitmap _strip;   // tools\pepper.cs: a picture not built in yet

        /// <summary>Where a size starts in the picture: the sizes below it, side by side.</summary>
        public static int OffsetOf(int size)
        {
            int x = 0;
            for (int s = MinSize; s < size; s++) x += s;
            return x;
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

        /// <summary>The colour pepper, filling r (square, whole pixels: drawn pixel for pixel when its size was drawn).</summary>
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
            int size = (int)Math.Round(Math.Min(r.Width, r.Height));
            if (size <= 0) return;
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
            int at = Math.Max(MinSize, Math.Min(MaxSize, size)), key = mask ? -at : at;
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
