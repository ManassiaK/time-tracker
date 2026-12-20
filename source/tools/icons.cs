using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TimeTracker;

// Fetches the icon of every well-known site (Sites.Known() in src\CoreSites.cs) once, on this PC, and packs them into
// assets\site-icons.bin, which the build puts into the exe: the app itself never goes online for them.
//   tools.bat icons                 fetch the sites missing from the pack, write the pack and a sheet to look at
//   tools.bat icons all             fetch every site again
//   tools.bat icons small           fetch again those under 48 px (and the missing ones)
//   tools.bat icons YouTube,Reddit  fetch these again
//   tools.bat icons drop A,B        take these out of the pack (they show their first letter)
//   tools.bat icons sheet           only the sheet: tools\out\icons\sheet-*.png, each icon on light and dark at two sizes
// Each site's own icons come first (the <link rel=icon> in its page, then /favicon.ico), the largest one up to 256 px;
// Google's favicon service is asked when a site gives none of 48 px or more. An icon with no transparent pixel (a filled
// square) gets rounded corners, so it sits like an app's tile. Stored at 64 px or less, as PNG.
static class Icons
{
    const string PackPath = "assets\\site-icons.bin";
    const int Size = 64;
    const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    // sites whose page gives a wrong or no icon: the address of the right one
    static readonly Dictionary<string, string> Overrides = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Google's apps share docs.google.com: their own icons, as the browser's tab shows them
        { "Google Docs", "https://ssl.gstatic.com/docs/documents/images/kix-favicon-2023q4.ico" },
        { "Google Sheets", "https://ssl.gstatic.com/docs/spreadsheets/spreadsheets_2023q4.ico" },
        { "Google Slides", "https://ssl.gstatic.com/docs/presentations/images/favicon-2023q4.ico" },
        { "Google Forms", "https://www.gstatic.com/images/branding/product/2x/forms_2020q4_48dp.png" },
        { "Google Classroom", "https://www.gstatic.com/images/branding/product/2x/classroom_48dp.png" },
        // whatsapp.com turns tools away; the web app's own icon
        { "WhatsApp", "https://web.whatsapp.com/favicon.ico" },
        { "Stack Overflow", "https://cdn.sstatic.net/Sites/stackoverflow/Img/apple-touch-icon.png" },
    };

    static int Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;   // TLS 1.2 and 1.3
        ServicePointManager.DefaultConnectionLimit = 32;
        string outDir = args.Length > 0 ? args[0] : "tools\\out\\icons";
        Directory.CreateDirectory(outDir);
        string what = args.Length > 1 ? args[1] : "";
        string list = args.Length > 2 ? args[2] : "";

        SortedDictionary<string, string> known = Sites.Known();
        SortedDictionary<string, byte[]> pack = ReadPack();
        if (what == "drop")
        {
            foreach (string n in Split(list)) Console.WriteLine((pack.Remove(n) ? "dropped " : "not in the pack: ") + n);
            WritePack(pack, known);
        }
        else if (what != "sheet")
        {
            var todo = new List<string>();
            var asked = new HashSet<string>(Split(what), StringComparer.Ordinal);
            foreach (string n in known.Keys)
                if (what == "all" || asked.Contains(n) || (asked.Count == 0 && !pack.ContainsKey(n))
                    || (what == "small" && (!pack.ContainsKey(n) || PngSide(pack[n]) < 48))) todo.Add(n);
            foreach (string n in asked) if (n != "all" && n != "small" && !known.ContainsKey(n)) Console.WriteLine("not a well-known site: " + n);
            Console.WriteLine("fetching " + todo.Count + " of " + known.Count + " sites");
            var report = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var got = new Dictionary<string, byte[]>();
            Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = 12 }, name =>
            {
                string how;
                byte[] png = null;
                try { png = Fetch(name, known[name], out how); }
                catch (Exception ex) { how = "failed: " + ex.Message; }
                lock (got) { if (png != null) got[name] = png; report[name] = how; }
            });
            foreach (var kv in got) pack[kv.Key] = kv.Value;
            foreach (var kv in report) Console.WriteLine((got.ContainsKey(kv.Key) ? "  " : "! ") + kv.Key + ": " + kv.Value);
            WritePack(pack, known);
        }
        Sheet(pack, known, outDir);
        return 0;
    }

    /// <summary>A PNG's width, from its header.</summary>
    static int PngSide(byte[] png) { return png.Length < 24 ? 0 : (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19]; }

    static string[] Split(string s) { return s.Length == 0 ? new string[0] : s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); }

    // ------------------------------------------------------------ fetching
    sealed class Found { public Bitmap Image; public string From; public int Px; public bool Opaque; }

    static byte[] Fetch(string name, string home, out string how)
    {
        var found = new List<Found>();
        string over;
        if (Overrides.TryGetValue(name, out over)) Try(found, over, "override");
        else
        {
            string page = "https://" + home;
            string final = page, html = null;
            try { html = GetText(page, out final); } catch (Exception) { }
            if (html != null)
                foreach (string href in IconLinks(html, final)) Try(found, href, "page");
            Uri u = new Uri(final);
            Try(found, u.Scheme + "://" + u.Host + "/favicon.ico", "favicon.ico");
            if (Best(found) == null || Best(found).Px < 48) Try(found, u.Scheme + "://" + u.Host + "/apple-touch-icon.png", "apple-touch-icon");
            string host = home.Split('/')[0];
            foreach (string h in new[] { host, "www." + host })
                if (Best(found) == null || Best(found).Px < 48)
                    Try(found, "https://t1.gstatic.com/faviconV2?client=SOCIAL&type=FAVICON&fallback_opts=TYPE,SIZE,URL&url=https://" +
                        Uri.EscapeDataString(h) + "&size=64", "google");
        }
        Found best = Best(found);
        if (best == null) { how = "no icon found"; return null; }
        how = best.From + ", " + best.Px + " px" + (best.Opaque ? ", rounded" : "");
        using (Bitmap b = Normalize(best.Image, best.Opaque))
        {
            foreach (Found f in found) f.Image.Dispose();
            using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    /// <summary>A see-through icon as the tab shows it (48 px or more, then 32), else a filled tile of 48 px or more, else
    /// the largest of any; one under 16 px is none.</summary>
    static Found Best(List<Found> found)
    {
        Found best = null;
        foreach (Found f in found)
        {
            if (f.Px < 16) continue;
            if (best == null) { best = f; continue; }
            int a = Tier(f), b = Tier(best);
            if (a != b ? a > b : Math.Min(f.Px, 256) > Math.Min(best.Px, 256)) best = f;
        }
        return best;
    }

    static int Tier(Found f) { return !f.Opaque && f.Px >= 48 ? 4 : !f.Opaque && f.Px >= 32 ? 3 : f.Px >= 48 ? 2 : 1; }

    static void Try(List<Found> found, string url, string from)
    {
        byte[] data;
        try { data = GetBytes(url); } catch (Exception) { return; }
        if (data == null || data.Length < 40) return;
        Bitmap bmp = Decode(data);
        if (bmp == null) return;
        found.Add(new Found { Image = bmp, From = from, Px = Math.Min(bmp.Width, bmp.Height), Opaque = IsOpaque(bmp) });
    }

    /// <summary>The icons a page names: &lt;link rel="icon" / "shortcut icon" / "apple-touch-icon" href=...&gt;, no SVG.</summary>
    static List<string> IconLinks(string html, string baseUrl)
    {
        var list = new List<string>();
        foreach (Match m in Regex.Matches(html, "<link\\b[^>]*>", RegexOptions.IgnoreCase))
        {
            string tag = m.Value;
            string rel = Attr(tag, "rel"), href = Attr(tag, "href"), type = Attr(tag, "type");
            if (rel == null || href == null) continue;
            rel = rel.ToLowerInvariant();
            if (!(rel.Contains("icon")) || rel.Contains("mask-icon")) continue;
            if (href.ToLowerInvariant().Contains(".svg") || (type != null && type.Contains("svg"))) continue;
            if (href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            try { list.Add(new Uri(new Uri(baseUrl), WebUtility.HtmlDecode(href)).AbsoluteUri); } catch (Exception) { }
        }
        return list;
    }

    static string Attr(string tag, string name)
    {
        Match m = Regex.Match(tag, "\\b" + name + "\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
    }

    static HttpWebRequest Request(string url)
    {
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = Agent;
        r.Accept = "text/html,image/avif,image/webp,image/png,image/*,*/*;q=0.8";
        r.Headers["Accept-Language"] = "en-US,en;q=0.9";
        r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        r.Timeout = 15000; r.ReadWriteTimeout = 15000;
        r.AllowAutoRedirect = true; r.MaximumAutomaticRedirections = 8;
        r.CookieContainer = new CookieContainer();
        return r;
    }

    static string GetText(string url, out string final)
    {
        using (var resp = (HttpWebResponse)Request(url).GetResponse())
        using (var s = resp.GetResponseStream())
        {
            final = resp.ResponseUri.AbsoluteUri;
            byte[] b = ReadAll(s, 3 << 20);
            return Encoding.UTF8.GetString(b);
        }
    }

    static byte[] GetBytes(string url)
    {
        using (var resp = (HttpWebResponse)Request(url).GetResponse())
        using (var s = resp.GetResponseStream())
        {
            if ((int)resp.StatusCode != 200) return null;
            return ReadAll(s, 2 << 20);
        }
    }

    static byte[] ReadAll(Stream s, int max)
    {
        var ms = new MemoryStream();
        var buf = new byte[65536];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > max) break; }
        return ms.ToArray();
    }

    // ------------------------------------------------------------ pictures
    /// <summary>PNG, JPEG, GIF, BMP or the largest picture in an ICO; null for anything else (SVG, HTML).</summary>
    static Bitmap Decode(byte[] d)
    {
        try
        {
            if (d.Length > 6 && d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0) return FromIco(d);
            using (var ms = new MemoryStream(d))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }
        catch (Exception) { return null; }
    }

    static Bitmap FromIco(byte[] d)
    {
        int count = BitConverter.ToUInt16(d, 4), best = -1, bestPx = 0, bestBits = 0;
        for (int i = 0; i < count; i++)
        {
            int e = 6 + i * 16;
            if (e + 16 > d.Length) break;
            int w = d[e] == 0 ? 256 : d[e], bits = BitConverter.ToUInt16(d, e + 6);
            if (w > bestPx || (w == bestPx && bits > bestBits)) { best = i; bestPx = w; bestBits = bits; }
        }
        if (best < 0) return null;
        int at = 6 + best * 16, size = BitConverter.ToInt32(d, at + 8), off = BitConverter.ToInt32(d, at + 12);
        if (off < 0 || size <= 0 || off + size > d.Length) return null;
        if (size > 8 && d[off] == 0x89 && d[off + 1] == (byte)'P')
            using (var ms = new MemoryStream(d, off, size)) using (var img = Image.FromStream(ms)) return new Bitmap(img);
        // a BMP picture: an ICO with only that one, read by Windows
        var one = new MemoryStream();
        var w2 = new BinaryWriter(one);
        w2.Write((ushort)0); w2.Write((ushort)1); w2.Write((ushort)1);
        w2.Write(d, at, 12); w2.Write(22); w2.Write(d, off, size);
        one.Position = 0;
        using (var ico = new Icon(one, bestPx, bestPx))
        {
            var b = new Bitmap(bestPx, bestPx, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); g.DrawIcon(ico, new Rectangle(0, 0, bestPx, bestPx)); }
            return b;
        }
    }

    static bool IsOpaque(Bitmap b)
    {
        for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 32))
            for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 32))
                if (b.GetPixel(x, y).A < 250) return false;
        return b.GetPixel(0, 0).A >= 250 && b.GetPixel(b.Width - 1, b.Height - 1).A >= 250;
    }

    /// <summary>Square, at most 64 px, centred; a filled square gets rounded corners.</summary>
    static Bitmap Normalize(Bitmap src, bool opaque)
    {
        int side = Math.Min(Size, Math.Max(src.Width, src.Height));
        var b = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = (float)side / Math.Max(src.Width, src.Height);
            float w = src.Width * k, h = src.Height * k;
            var dest = new RectangleF((side - w) / 2, (side - h) / 2, w, h);
            if (opaque)
            {
                using (var tex = new TextureBrush(src, WrapMode.Clamp))
                using (var path = Round(dest, side * 0.2f))
                {
                    tex.TranslateTransform(dest.X, dest.Y);
                    tex.ScaleTransform(k, k);
                    g.FillPath(tex, path);
                }
            }
            else g.DrawImage(src, dest);
        }
        return b;
    }

    static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ------------------------------------------------------------ the pack: "TTSI", 1, count, then name, length, PNG
    static SortedDictionary<string, byte[]> ReadPack()
    {
        var d = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        if (!File.Exists(PackPath)) return d;
        using (var r = new BinaryReader(File.OpenRead(PackPath), Encoding.UTF8))
        {
            if (new string(r.ReadChars(4)) != "TTSI" || r.ReadInt32() != 1) throw new InvalidDataException(PackPath + " is no icon pack");
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) { string name = r.ReadString(); d[name] = r.ReadBytes(r.ReadInt32()); }
        }
        return d;
    }

    static void WritePack(SortedDictionary<string, byte[]> pack, SortedDictionary<string, string> known)
    {
        foreach (string n in new List<string>(pack.Keys)) if (!known.ContainsKey(n)) { pack.Remove(n); Console.WriteLine("no longer on the list: " + n); }
        using (var w = new BinaryWriter(File.Create(PackPath), Encoding.UTF8))
        {
            w.Write("TTSI".ToCharArray()); w.Write(1); w.Write(pack.Count);
            foreach (var kv in pack) { w.Write(kv.Key); w.Write(kv.Value.Length); w.Write(kv.Value); }
        }
        long size = new FileInfo(PackPath).Length;
        var missing = new List<string>();
        foreach (string n in known.Keys) if (!pack.ContainsKey(n)) missing.Add(n);
        Console.WriteLine(PackPath + ": " + pack.Count + " icons, " + (size / 1024) + " KB; without one: " + (missing.Count == 0 ? "none" : string.Join(", ", missing.ToArray())));
    }

    // ------------------------------------------------------------ a sheet to look at
    static void Sheet(SortedDictionary<string, byte[]> pack, SortedDictionary<string, string> known, string outDir)
    {
        foreach (string f in Directory.GetFiles(outDir, "sheet-*.png")) File.Delete(f);
        var names = new List<string>(known.Keys);
        const int cols = 6, cellW = 250, cellH = 40, perSheet = cols * 40;
        for (int s = 0; s * perSheet < names.Count; s++)
        {
            int count = Math.Min(perSheet, names.Count - s * perSheet), rows = (count + cols - 1) / cols;
            using (var b = new Bitmap(cols * cellW, rows * cellH))
            using (Graphics g = Graphics.FromImage(b))
            using (var font = new Font("Segoe UI", 9f))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                for (int i = 0; i < count; i++)
                {
                    string n = names[s * perSheet + i];
                    int x = (i % cols) * cellW, y = (i / cols) * cellH;
                    using (var dark = new SolidBrush(Color.FromArgb(32, 32, 36))) g.FillRectangle(dark, x + 40, y, 40, cellH);
                    byte[] png;
                    if (pack.TryGetValue(n, out png))
                        using (var ms = new MemoryStream(png)) using (var img = Image.FromStream(ms))
                        {
                            g.DrawImage(img, new Rectangle(x + 4, y + 4, 32, 32));
                            g.DrawImage(img, new Rectangle(x + 51, y + 11, 18, 18));
                            g.DrawString(img.Width + "px", font, Brushes.Gray, x + 84, y + 21);
                        }
                    else g.DrawString("none", font, Brushes.Red, x + 4, y + 12);
                    g.DrawString(n, font, Brushes.Black, x + 84, y + 4);
                }
                b.Save(Path.Combine(outDir, "sheet-" + (s + 1) + ".png"), ImageFormat.Png);
            }
        }
        Console.WriteLine("sheets: " + outDir + "\\sheet-*.png");
    }
}
