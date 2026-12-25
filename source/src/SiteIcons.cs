using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>
    /// The icons of the well-known sites (<see cref="Sites.Known"/>), built into the exe from assets\site-icons.bin
    /// (tools\icons.cs fetched them once on the developer's PC: the app never goes online for them). Only the list of
    /// what is where is read at first; each icon is read from the exe when it is drawn. The caller owns what it gets.
    /// </summary>
    public static class SiteIcons
    {
        const string Resource = "TimeTracker.site-icons.bin";
        static readonly object Lock = new object();
        static Dictionary<string, long[]> _index;   // well-known name -> offset, length in the resource

        /// <summary>How many icons the exe has (0 when it was built without them).</summary>
        public static int Count { get { lock (Lock) return Index().Count; } }

        /// <summary>The icon of a website in the data (a well-known name, address or spelling of one: <see cref="Sites.KnownName"/>),
        /// or null.</summary>
        public static Bitmap Load(string site)
        {
            Bitmap b = Raw(site);
            return b != null ? Backed(b, Theme.Dark) : null;
        }

        /// <summary>The same as it is, without a tile.</summary>
        public static Bitmap Raw(string site)
        {
            string known = Sites.KnownName(site);
            if (known == null) return null;
            long[] at;
            lock (Lock) if (!Index().TryGetValue(known, out at)) return null;
            try
            {
                using (Stream s = Open())
                {
                    if (s == null) return null;
                    s.Position = at[0];
                    var data = new byte[at[1]];
                    for (int got = 0, n; got < data.Length; got += n)
                        if ((n = s.Read(data, got, data.Length - got)) <= 0) return null;
                    using (var ms = new MemoryStream(data))
                    using (var img = Image.FromStream(ms))
                        return new Bitmap(img);   // a copy: GDI+ would keep reading the stream
                }
            }
            catch (Exception ex) { Log.Error("site icon " + known, ex); return null; }
        }

        /// <summary>A dark logo on a see-through ground (X, many newspapers) gets a pale tile behind it in the dark theme, and a
        /// pale one a dark tile in the light theme, as it would vanish otherwise. Takes <paramref name="b"/> over.</summary>
        public static Bitmap Backed(Bitmap b, bool dark)
        {
            if (Plate(b) != (dark ? 1 : 2)) return b;
            int w = b.Width, h = b.Height;
            var t = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(t))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                using (System.Drawing.Drawing2D.GraphicsPath path = HeroPanel.Rounded(new RectangleF(0, 0, w - 1, h - 1), w * 0.22f))
                using (var br = new SolidBrush(dark ? Color.FromArgb(236, 236, 240) : Color.FromArgb(56, 56, 62)))
                    g.FillPath(br, path);
                float inset = w * 0.14f;
                g.DrawImage(b, new RectangleF(inset, inset, w - 2 * inset, h - 2 * inset));
            }
            b.Dispose();
            return t;
        }

        /// <summary>0: it shows on any ground; 1: it is dark and needs a pale tile in the dark theme; 2: it is pale and needs a dark
        /// one in the light theme.</summary>
        public static int Plate(Bitmap b)
        {
            int w = b.Width, h = b.Height;
            var px = new int[w * h];
            System.Drawing.Imaging.BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try { System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length); }
            finally { b.UnlockBits(bd); }
            double bright = 0, pale = 0, weight = 0;
            bool clear = false;
            foreach (int p in px)
            {
                double a = ((p >> 24) & 255) / 255.0;
                if (a < 0.1) { clear = true; continue; }
                int r = (p >> 16) & 255, g = (p >> 8) & 255, bl = p & 255;
                bright += a * Math.Max(r, Math.Max(g, bl)) / 255.0;   // how much light: red and blue are bright enough
                pale += a * Math.Min(r, Math.Min(g, bl)) / 255.0;     // how near white
                weight += a;
            }
            if (!clear || weight == 0) return 0;   // a filled square shows on anything
            return bright / weight < 0.3 ? 1 : pale / weight > 0.86 ? 2 : 0;
        }

        static Stream Open() { return typeof(SiteIcons).Assembly.GetManifestResourceStream(Resource); }

        /// <summary>"TTSI", 1, the count, then each icon's name, length and PNG (tools\icons.cs writes it).</summary>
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
                            if (new string(r.ReadChars(4)) == "TTSI" && r.ReadInt32() == 1)
                                for (int i = 0, n = r.ReadInt32(); i < n; i++)
                                {
                                    string name = r.ReadString();
                                    int len = r.ReadInt32();
                                    d[name] = new[] { s.Position, len };
                                    s.Seek(len, SeekOrigin.Current);
                                }
                        }
            }
            catch (Exception ex) { Log.Error("site icons", ex); }
            _index = d;
            return d;
        }
    }
}
