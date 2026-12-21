using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;
using TimeTracker;

/// <summary>
/// tools.bat art [names]: the badges' pictures. Turns the drawings in assets\badges (one SVG per family, docs\BADGE-ART.md)
/// into round 128 px PNGs with a headless Edge (or Chrome: TIMETRACKER_BROWSER), no window, and writes them as one block,
/// assets\badge-art.bin, built into the exe (BadgeArt.cs). Then review sheets in tools\out\art, drawn by the app's own
/// GamePaint.DrawMedal: every family in light and dark (sheet-light.png, sheet-dark.png: a family with no picture yet shows
/// its old symbol, on a red cell), and the names given (default: the newest drawings) at every size and tier (sizes-*.png).
/// </summary>
static class Art
{
    const int Px = BadgeArt.Stored;
    static readonly string[] Extra = { "many", "question" };   // several badges at once; a secret not shown yet

    static int Main(string[] args)
    {
        string outDir = Path.GetFullPath(args[0]);
        string src = Path.GetFullPath(@"assets\badges"), pack = Path.GetFullPath(@"assets\badge-art.bin");
        var families = Game.FamilyRows;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string[] f in families) ids.Add(f[0]);

        // the drawings, each with the shared parts (_defs.svg: the shadow, common gradients) put in
        string defs = File.Exists(Path.Combine(src, "_defs.svg")) ? Inner(File.ReadAllText(Path.Combine(src, "_defs.svg")), "defs") : "";
        var svgs = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var newest = new List<KeyValuePair<DateTime, string>>();
        int bad = 0;
        foreach (string file in Directory.GetFiles(src, "*.svg"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.StartsWith("_")) continue;
            string fam = name.EndsWith(".decoy") ? name.Substring(0, name.Length - 6) : name;
            if (!ids.Contains(fam) && Array.IndexOf(Extra, name) < 0)
            {
                Console.WriteLine("Not a badge family: " + name + ".svg");
                bad++;
                continue;
            }
            string svg = File.ReadAllText(file).Trim();
            int open = svg.IndexOf('>', svg.IndexOf("<svg", StringComparison.Ordinal));
            if (!svg.StartsWith("<svg") || open < 0 || svg.IndexOf("viewBox=\"0 0 64 64\"", StringComparison.Ordinal) < 0)
            {
                Console.WriteLine(name + ".svg: must start with <svg xmlns=... viewBox=\"0 0 64 64\">");
                bad++;
                continue;
            }
            svgs[name] = svg.Substring(0, open + 1) + "<defs>" + defs + "</defs>" + svg.Substring(open + 1);
            newest.Add(new KeyValuePair<DateTime, string>(File.GetLastWriteTimeUtc(file), name));
        }
        if (bad > 0) return 1;

        var pngs = Render(svgs, outDir);
        if (pngs == null) return 1;
        WritePack(pack, pngs);
        long size = new FileInfo(pack).Length;
        Console.WriteLine(pngs.Count + " pictures, " + (size / 1024) + " KB: " + pack);

        BadgeArt.UseFile(pack);
        int missing = 0;
        foreach (string[] f in families) if (!BadgeArt.Has(f[0])) missing++;
        Console.WriteLine((families.Count - missing) + " of " + families.Count + " families have a picture");

        var show = new List<string>();
        if (args.Length > 1) show.AddRange(args[1].Split(','));
        else
        {
            newest.Sort((a, b) => b.Key.CompareTo(a.Key));
            for (int i = 0; i < newest.Count && i < 12; i++) show.Add(newest[i].Value);
            show.Sort(StringComparer.Ordinal);
        }
        foreach (bool dark in new[] { false, true })
        {
            Theme.Init(dark, 100);
            string theme = dark ? "dark" : "light";
            Sheet(families, Path.Combine(outDir, "sheet-" + theme + ".png"));
            Sizes(show, families, Path.Combine(outDir, "sizes-" + theme + ".png"));
        }
        Console.WriteLine("Sheets: " + outDir);
        return 0;
    }

    static string Inner(string xml, string tag)
    {
        int a = xml.IndexOf("<" + tag, StringComparison.Ordinal), b = xml.LastIndexOf("</" + tag + ">", StringComparison.Ordinal);
        if (a < 0 || b < 0) return "";
        a = xml.IndexOf('>', a) + 1;
        return xml.Substring(a, b - a);
    }

    /// <summary>Every drawing as a 128 px PNG, see-through outside the round face, from a headless browser: a page that draws
    /// each one on a canvas and writes the PNGs out as text, read back with --dump-dom. The page also shows them when opened.</summary>
    static Dictionary<string, byte[]> Render(SortedDictionary<string, string> svgs, string outDir)
    {
        string browser = Browser();
        if (browser == null) { Console.WriteLine("No Edge or Chrome found: set TIMETRACKER_BROWSER to msedge.exe or chrome.exe."); return null; }
        var js = new StringBuilder("var svgs = {\n");
        foreach (var kv in svgs) js.Append("  \"" + kv.Key + "\": \"" + Esc(kv.Value) + "\",\n");
        js.Append("};\n");
        string page = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Badge art</title><style>" +
            "body{font:12px 'Segoe UI';background:#eee;margin:12px} .c{display:inline-block;width:140px;text-align:center;margin:4px}" +
            " img{width:128px;height:128px;border-radius:50%;background:#f6efe2}</style></head><body><pre id=\"out\" hidden></pre>" +
            "<div id=\"grid\"></div><script>\n" + js +
            "var out = [], left = 0, grid = document.getElementById('grid');\n" +
            "Object.keys(svgs).forEach(function (k) {\n" +
            "  left++;\n" +
            "  var img = new Image();\n" +
            "  img.onload = function () {\n" +
            "    var c = document.createElement('canvas'); c.width = c.height = " + Px + ";\n" +
            "    var g = c.getContext('2d');\n" +
            "    g.beginPath(); g.arc(" + Px / 2 + ", " + Px / 2 + ", " + Px / 2 + ", 0, Math.PI * 2); g.clip();\n" +
            "    g.drawImage(img, 0, 0, " + Px + ", " + Px + ");\n" +
            "    var url = c.toDataURL('image/png');\n" +
            "    out.push(k + ' ' + url.split(',')[1]);\n" +
            "    var d = document.createElement('div'); d.className = 'c'; d.innerHTML = '<img src=\"' + url + '\"><br>' + k; grid.appendChild(d);\n" +
            "    if (--left == 0) document.getElementById('out').textContent = 'BEGIN\\n' + out.join('\\n') + '\\nEND';\n" +
            "  };\n" +
            "  img.onerror = function () { out.push(k + ' ERROR'); if (--left == 0) document.getElementById('out').textContent = 'BEGIN\\n' + out.join('\\n') + '\\nEND'; };\n" +
            "  img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svgs[k]);\n" +
            "});\n</script></body></html>";
        string html = Path.Combine(outDir, "render.html");
        File.WriteAllText(html, page, new UTF8Encoding(false));

        var psi = new ProcessStartInfo(browser, "--headless --disable-gpu --no-first-run --no-default-browser-check --hide-scrollbars" +
            " --user-data-dir=\"" + Path.Combine(outDir, "browser") + "\" --virtual-time-budget=20000 --dump-dom \"" + new Uri(html).AbsoluteUri + "\"")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        string dom;
        using (Process p = Process.Start(psi))
        {
            p.ErrorDataReceived += delegate { };
            p.BeginErrorReadLine();
            dom = p.StandardOutput.ReadToEnd().Replace("\r\n", "\n");
            if (!p.WaitForExit(60000)) { p.Kill(); Console.WriteLine("The browser took too long."); return null; }
        }
        int a = dom.IndexOf("BEGIN\n", StringComparison.Ordinal), b = dom.IndexOf("\nEND", StringComparison.Ordinal);
        if (a < 0 || b < a) { Console.WriteLine("The browser gave no pictures (see " + html + "): " + (dom.Length > 300 ? dom.Substring(0, 300) : dom)); return null; }
        var pngs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        bool ok = true;
        foreach (string line in dom.Substring(a + 6, b - a - 6).Split('\n'))
        {
            int sp = line.IndexOf(' ');
            if (sp < 0) continue;
            string name = line.Substring(0, sp), data = line.Substring(sp + 1).Trim();
            if (data == "ERROR") { Console.WriteLine(name + ".svg: the browser could not draw it (a mistake in the SVG?)"); ok = false; continue; }
            pngs[name] = Indexed(Convert.FromBase64String(data));
        }
        if (pngs.Count != svgs.Count) ok = false;
        return ok ? pngs : null;
    }

    // ---- smaller PNGs: the browser's are full colour (about 14 KB each); the best 256 colours (alpha included) look the same
    // at these sizes and take about a third

    /// <summary>The picture with at most 256 colours, see-through ones included, as an indexed PNG.</summary>
    static byte[] Indexed(byte[] png)
    {
        int w, h;
        int[] px;
        using (var ms = new MemoryStream(png))
        using (var src = new Bitmap(ms))
        {
            w = src.Width; h = src.Height;
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); g.DrawImage(src, 0, 0, w, h); }
                BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                px = new int[w * h];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length);
                b.UnlockBits(bd);
            }
        }
        // the colours and how often each comes; nearly clear pixels are all one clear colour
        var count = new Dictionary<int, int>();
        for (int i = 0; i < px.Length; i++)
        {
            if (((px[i] >> 24) & 255) < 3) px[i] = 0;
            int n;
            count.TryGetValue(px[i], out n);
            count[px[i]] = n + 1;
        }
        var colours = new List<int>(count.Keys);
        colours.Remove(0);
        int[] pal = Palette(colours, count, 255);
        var index = new Dictionary<int, byte>();
        index[0] = 0;
        foreach (int c in colours) index[c] = (byte)(Nearest(c, pal) + 1);
        var data = new byte[h * (w + 1)];   // each row: filter 0, then the indexes
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) data[y * (w + 1) + 1 + x] = index[px[y * w + x]];
        var full = new int[pal.Length + 1];
        Array.Copy(pal, 0, full, 1, pal.Length);
        return WritePng(w, h, full, data);
    }

    /// <summary>Median cut on the colours (weighted by how often they come), then a few rounds of k-means.</summary>
    static int[] Palette(List<int> colours, Dictionary<int, int> count, int max)
    {
        if (colours.Count <= max) return colours.ToArray();
        var boxes = new List<List<int>> { new List<int>(colours) };
        while (boxes.Count < max)
        {
            int best = -1, dim = 0;
            double score = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Count < 2) continue;
                for (int d = 0; d < 4; d++)
                {
                    int lo = 255, hi = 0;
                    long weight = 0;
                    foreach (int c in boxes[i]) { int v = Chan(c, d); lo = Math.Min(lo, v); hi = Math.Max(hi, v); weight += count[c]; }
                    double s = (hi - lo) * Math.Sqrt(weight);
                    if (s > score) { score = s; best = i; dim = d; }
                }
            }
            if (best < 0) break;
            List<int> box = boxes[best];
            int dd = dim;
            box.Sort((a, b) => Chan(a, dd).CompareTo(Chan(b, dd)));
            long total = 0, half = 0;
            foreach (int c in box) total += count[c];
            int cut = 1;
            for (int i = 0; i < box.Count - 1; i++) { half += count[box[i]]; if (half * 2 >= total) { cut = i + 1; break; } }
            boxes[best] = box.GetRange(0, cut);
            boxes.Add(box.GetRange(cut, box.Count - cut));
        }
        var pal = new int[boxes.Count];
        for (int i = 0; i < boxes.Count; i++) pal[i] = Mean(boxes[i], count);
        for (int round = 0; round < 4; round++)
        {
            var groups = new List<int>[pal.Length];
            for (int i = 0; i < pal.Length; i++) groups[i] = new List<int>();
            foreach (int c in colours) groups[Nearest(c, pal)].Add(c);
            for (int i = 0; i < pal.Length; i++) if (groups[i].Count > 0) pal[i] = Mean(groups[i], count);
        }
        return pal;
    }

    static int Chan(int c, int d) { return (c >> (d == 0 ? 24 : d == 1 ? 16 : d == 2 ? 8 : 0)) & 255; }

    static int Mean(List<int> cs, Dictionary<int, int> count)
    {
        double a = 0, r = 0, g = 0, b = 0, n = 0;
        foreach (int c in cs)
        {
            double k = count[c], al = Chan(c, 0);
            n += k; a += al * k;
            r += Chan(c, 1) * al * k; g += Chan(c, 2) * al * k; b += Chan(c, 3) * al * k;   // weighted by alpha: faint pixels count less
        }
        if (a <= 0) return 0;
        return ((int)Math.Round(a / n) << 24) | ((int)Math.Round(r / a) << 16) | ((int)Math.Round(g / a) << 8) | (int)Math.Round(b / a);
    }

    /// <summary>The palette entry closest to a colour as it shows (premultiplied), its alpha counted on its own as well.</summary>
    static int Nearest(int c, int[] pal)
    {
        double ca = Chan(c, 0) / 255.0;
        double cr = Chan(c, 1) * ca, cg = Chan(c, 2) * ca, cb = Chan(c, 3) * ca;
        int best = 0;
        double bd = double.MaxValue;
        for (int i = 0; i < pal.Length; i++)
        {
            int p = pal[i];
            double pa = Chan(p, 0) / 255.0;
            double dr = Chan(p, 1) * pa - cr, dg = Chan(p, 2) * pa - cg, db = Chan(p, 3) * pa - cb, da = (pa - ca) * 255;
            double d = dr * dr * 0.9 + dg * dg * 1.2 + db * db * 0.7 + da * da * 1.4;
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    /// <summary>An 8-bit indexed PNG: the palette, the alpha of each entry (tRNS), and the rows deflated.</summary>
    static byte[] WritePng(int w, int h, int[] pal, byte[] rows)
    {
        using (var ms = new MemoryStream())
        {
            ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ihdr = new MemoryStream();
            Be(ihdr, w); Be(ihdr, h); ihdr.Write(new byte[] { 8, 3, 0, 0, 0 }, 0, 5);
            Chunk(ms, "IHDR", ihdr.ToArray());
            var plte = new byte[pal.Length * 3];
            int lastClear = 0;
            var trns = new byte[pal.Length];
            for (int i = 0; i < pal.Length; i++)
            {
                plte[i * 3] = (byte)Chan(pal[i], 1); plte[i * 3 + 1] = (byte)Chan(pal[i], 2); plte[i * 3 + 2] = (byte)Chan(pal[i], 3);
                trns[i] = (byte)Chan(pal[i], 0);
                if (trns[i] < 255) lastClear = i + 1;
            }
            Chunk(ms, "PLTE", plte);
            var t = new byte[lastClear];
            Array.Copy(trns, t, lastClear);
            Chunk(ms, "tRNS", t);
            var z = new MemoryStream();
            z.WriteByte(0x78); z.WriteByte(0xDA);
            using (var d = new System.IO.Compression.DeflateStream(z, System.IO.Compression.CompressionLevel.Optimal, true)) d.Write(rows, 0, rows.Length);
            uint s1 = 1, s2 = 0;
            foreach (byte b in rows) { s1 = (s1 + b) % 65521; s2 = (s2 + s1) % 65521; }
            Be(z, (int)((s2 << 16) | s1));
            Chunk(ms, "IDAT", z.ToArray());
            Chunk(ms, "IEND", new byte[0]);
            return ms.ToArray();
        }
    }

    static void Be(Stream s, int v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }

    static void Chunk(Stream s, string type, byte[] data)
    {
        Be(s, data.Length);
        byte[] t = Encoding.ASCII.GetBytes(type);
        s.Write(t, 0, 4);
        s.Write(data, 0, data.Length);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in t) crc = Crc(crc, b);
        foreach (byte b in data) crc = Crc(crc, b);
        Be(s, (int)(crc ^ 0xFFFFFFFF));
    }

    static uint Crc(uint crc, byte b)
    {
        crc ^= b;
        for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        return crc;
    }

    static string Esc(string s)
    {
        var b = new StringBuilder();
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c == '\n') b.Append("\\n");
            else if (c == '\r') { }
            else if (c == '<') b.Append("\\u003c");   // no "</script>" inside the script
            else b.Append(c);
        }
        return b.ToString();
    }

    static string Browser()
    {
        string env = Environment.GetEnvironmentVariable("TIMETRACKER_BROWSER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        foreach (string root in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"),
                                        Environment.GetEnvironmentVariable("LOCALAPPDATA") })
        {
            if (string.IsNullOrEmpty(root)) continue;
            foreach (string rel in new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" })
                if (File.Exists(Path.Combine(root, rel))) return Path.Combine(root, rel);
        }
        return null;
    }

    /// <summary>"TTBA", 1, the count, then each picture's name, length and PNG, sorted by name (BadgeArt.Index reads it).</summary>
    static void WritePack(string path, Dictionary<string, byte[]> pngs)
    {
        var names = new List<string>(pngs.Keys);
        names.Sort(StringComparer.Ordinal);
        using (var ms = new MemoryStream())
        {
            using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
            {
                w.Write("TTBA".ToCharArray());
                w.Write(1);
                w.Write(names.Count);
                foreach (string n in names) { w.Write(n); w.Write(pngs[n].Length); w.Write(pngs[n]); }
            }
            byte[] bytes = ms.ToArray();
            if (!File.Exists(path) || !Same(File.ReadAllBytes(path), bytes)) File.WriteAllBytes(path, bytes);
        }
    }

    static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>Every family at its top tier, by section, as the badge grid's big medal (46 px): a red cell for one with no picture.</summary>
    static void Sheet(List<string[]> families, string path)
    {
        int cell = 92, cols = 16, ms = 46;
        var rows = new List<object>();   // a section name, or a family
        string section = null;
        int col = 0;
        foreach (string[] f in families)
        {
            if (f[2] != section) { section = f[2]; rows.Add(section); col = 0; }
            if (col == 0) rows.Add(new List<string[]>());
            ((List<string[]>)rows[rows.Count - 1]).Add(f);
            col = (col + 1) % cols;
        }
        int height = 0;
        foreach (object r in rows) height += r is string ? 26 : cell;
        using (var bmp = new Bitmap(cols * cell + 16, height + 16))
        using (Graphics g = Graphics.FromImage(bmp))
        using (var name = new Font("Segoe UI", 9, GraphicsUnit.Pixel))
        using (var head = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel))
        using (var fg = new SolidBrush(Theme.Fg))
        using (var missing = new SolidBrush(Color.FromArgb(Theme.Dark ? 70 : 40, 230, 40, 40)))
        using (var center = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        {
            g.Clear(Theme.Bg);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int y = 8;
            foreach (object r in rows)
            {
                if (r is string) { g.DrawString((string)r, head, fg, 8, y + 6); y += 26; continue; }
                int x = 8;
                foreach (string[] f in (List<string[]>)r)
                {
                    if (!BadgeArt.Has(f[0])) g.FillRectangle(missing, x + 2, y + 2, cell - 4, cell - 4);
                    GamePaint.DrawMedal(g, new RectangleF(x + (cell - ms) / 2, y + 8, ms, ms), f[3], int.Parse(f[5]), false, f[0]);
                    g.DrawString(f[1], name, fg, new RectangleF(x + 2, y + 8 + ms + 4, cell - 4, 26), center);
                    x += cell;
                }
                y += cell;
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }

    /// <summary>The given pictures at the sizes the app draws them (the small Progress medal at 90% up to the news's big one at
    /// 200% on a 4K screen), then at every tier and locked.</summary>
    static void Sizes(List<string> show, List<string[]> families, string path)
    {
        int[] sizes = { 25, 32, 46, 64, 92, 128 };
        int[] tiers = { 0, 1, 2, 3, 4, 5, 6, 7, Game.SpecialTier };
        int rowH = 150, labelW = 130, w = labelW + 460 + tiers.Length * 56 + 16;
        using (var bmp = new Bitmap(w, show.Count * rowH + 16))
        using (Graphics g = Graphics.FromImage(bmp))
        using (var font = new Font("Segoe UI", 12, GraphicsUnit.Pixel))
        using (var fg = new SolidBrush(Theme.Fg))
        {
            g.Clear(Theme.Bg);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int y = 8;
            foreach (string n in show)
            {
                string glyph = "star";
                foreach (string[] f in families) if (f[0] == n || n == f[0] + ".decoy") glyph = f[3];
                g.DrawString(n, font, fg, 8, y + 60);
                int x = labelW;
                foreach (int s in sizes)
                {
                    GamePaint.DrawMedal(g, new RectangleF(x, y + (128 - s) / 2 + 4, s, s), glyph, 3, false, n);
                    x += s + 10;
                }
                x = labelW + 460;
                foreach (int t in tiers)
                {
                    GamePaint.DrawMedal(g, new RectangleF(x, y + 50, 46, 46), glyph, t, t == 7, n);
                    x += 56;
                }
                y += rowH;
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
