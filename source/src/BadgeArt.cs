using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>
    /// The badges' own pictures (a family's id: <see cref="Badge.Art"/>), built into the exe from assets\badge-art.bin. They are
    /// drawn by hand as SVGs in assets\badges (docs\BADGE-ART.md) and turned into round 128 px PNGs by tools\art.cs, once, on the
    /// developer's PC. Only the list of what is where is read at first; a picture is read when it is drawn, scaled to the size
    /// asked for and kept (a few KB each) until <see cref="Clear"/>, which <see cref="Program.FreeWindow"/> calls. The medal
    /// around it is <see cref="GamePaint.DrawMedal"/>. Kept pictures are the cache's: never dispose one.
    /// </summary>
    public static class BadgeArt
    {
        /// <summary>The size each picture is stored at: sharp up to the biggest medal on a 4K screen at the biggest window size.</summary>
        public const int Stored = 128;
        const string Resource = "TimeTracker.badge-art.bin";
        const int CacheMax = 1200;
        static readonly object Lock = new object();
        static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);   // "id|px|g"
        static Dictionary<string, long[]> _index;   // name -> offset, length
        static byte[] _file;                        // tools: a pack fresh from tools\art.cs, not built in yet

        /// <summary>How many pictures there are (0 when the exe was built without them).</summary>
        public static int Count { get { lock (Lock) return Index().Count; } }

        public static bool Has(string name) { if (name == null) return false; lock (Lock) return Index().ContainsKey(name); }

        /// <summary>The names of every picture, sorted.</summary>
        public static List<string> Names { get { lock (Lock) { var l = new List<string>(Index().Keys); l.Sort(StringComparer.Ordinal); return l; } } }

        /// <summary>Tools: read the pictures from this pack instead of the built-in one.</summary>
        public static void UseFile(string path)
        {
            lock (Lock) { _file = File.ReadAllBytes(path); _index = null; DropAll(); }
        }

        /// <summary>A picture <paramref name="px"/> pixels square, round (see-through outside its circle), or null when there is
        /// none. <paramref name="locked"/>: grey and faded, for a badge not earned yet. The cache's: never dispose it.</summary>
        public static Bitmap Get(string name, int px, bool locked)
        {
            if (name == null || px < 4) return null;
            px = Math.Min(px, 512);
            string key = name + "|" + px + (locked ? "|g" : "");
            lock (Lock)
            {
                Bitmap b;
                if (Cache.TryGetValue(key, out b)) return b;
                byte[] png = Bytes(name);
                if (png == null) return null;
                try
                {
                    using (var ms = new MemoryStream(png))
                    using (var img = Image.FromStream(ms))
                        b = Scaled(img, px, locked);
                }
                catch (Exception ex) { Log.Error("badge art " + name, ex); return null; }
                if (Cache.Count >= CacheMax) DropAll();
                Cache[key] = b;
                return b;
            }
        }

        /// <summary>Lets go of every picture drawn so far (the window was freed).</summary>
        public static void Clear() { lock (Lock) DropAll(); }

        static void DropAll()
        {
            foreach (Bitmap b in Cache.Values) b.Dispose();
            Cache.Clear();
        }

        /// <summary>The picture at the size it is drawn, smoothed once here rather than on every paint; a locked badge's in grey,
        /// about half as strong.</summary>
        static Bitmap Scaled(Image img, int px, bool locked)
        {
            var b = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            using (var ia = new ImageAttributes())
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                ia.SetWrapMode(WrapMode.TileFlipXY);   // no grey seam at the edges
                if (locked)
                {
                    float r = 0.30f, gr = 0.59f, bl = 0.11f;
                    ia.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new[] { r, r, r, 0, 0 }, new[] { gr, gr, gr, 0, 0 }, new[] { bl, bl, bl, 0, 0 },
                        new[] { 0f, 0, 0, 0.42f, 0 }, new[] { 0.06f, 0.06f, 0.06f, 0, 1 }
                    }));
                }
                g.DrawImage(img, new Rectangle(0, 0, px, px), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        static byte[] Bytes(string name)
        {
            long[] at;
            if (!Index().TryGetValue(name, out at)) return null;
            try
            {
                using (Stream s = Open())
                {
                    if (s == null) return null;
                    s.Position = at[0];
                    var data = new byte[at[1]];
                    for (int got = 0, n; got < data.Length; got += n)
                        if ((n = s.Read(data, got, data.Length - got)) <= 0) return null;
                    return data;
                }
            }
            catch (Exception ex) { Log.Error("badge art " + name, ex); return null; }
        }

        static Stream Open()
        {
            if (_file != null) return new MemoryStream(_file, false);
            return typeof(BadgeArt).Assembly.GetManifestResourceStream(Resource);
        }

        /// <summary>"TTBA", 1, the count, then each picture's name, length and PNG (tools\art.cs writes it).</summary>
        static Dictionary<string, long[]> Index()
        {
            if (_index != null) return _index;
            var d = new Dictionary<string, long[]>(StringComparer.Ordinal);
            try
            {
                using (Stream s = Open())
                    if (s != null)
                        using (var r = new BinaryReader(s, Encoding.UTF8))
                        {
                            if (new string(r.ReadChars(4)) == "TTBA" && r.ReadInt32() == 1)
                                for (int i = 0, n = r.ReadInt32(); i < n; i++)
                                {
                                    string name = r.ReadString();
                                    int len = r.ReadInt32();
                                    d[name] = new[] { s.Position, len };
                                    s.Seek(len, SeekOrigin.Current);
                                }
                        }
            }
            catch (Exception ex) { Log.Error("badge art", ex); }
            _index = d;
            return d;
        }
    }
}
