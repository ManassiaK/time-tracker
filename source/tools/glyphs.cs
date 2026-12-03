using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using TimeTracker;

/// <summary>A sheet of Segoe MDL2 Assets icons, for picking a badge glyph (GamePaint.Glyphs).
/// Usage: glyphs.exe outDir [used | E700-E7FF | E715,E736]   "used" (the default) shows every icon the badges use, by name.</summary>
static class Glyphs
{
    static int Main(string[] args)
    {
        string outDir = args[0], what = args.Length > 1 ? args[1] : "used";
        var cells = new List<KeyValuePair<string, string>>();   // label, character
        if (what.Equals("used", StringComparison.OrdinalIgnoreCase))
        {
            string dir = Path.Combine(Path.GetTempPath(), "tt-glyphs-" + Guid.NewGuid().ToString("N"));
            try
            {
                var st = new UsageStore(dir);
                var svc = new Service(st, new Tracker(st, () => null, null, 1.0), () => DateTime.Today);
                var seen = new HashSet<string>();
                foreach (Badge b in svc.GetGame().Badges)
                    if (seen.Add(b.Glyph)) cells.Add(new KeyValuePair<string, string>(b.Glyph, GamePaint.GlyphChar(b.Glyph)));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            cells.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        }
        else if (what.Contains("-"))
        {
            string[] r = what.Split('-');
            int from = Convert.ToInt32(r[0], 16), to = Convert.ToInt32(r[1], 16);
            if (to - from > 2048) { Console.WriteLine("A range of at most 2048 icons, please."); return 1; }
            for (int c = from; c <= to; c++) cells.Add(new KeyValuePair<string, string>(c.ToString("X4"), ((char)c).ToString()));
        }
        else
            foreach (string c in what.Split(','))
                cells.Add(new KeyValuePair<string, string>(c.ToUpperInvariant(), ((char)Convert.ToInt32(c, 16)).ToString()));

        int cell = 96, cols = 12, rows = Math.Max(1, (cells.Count + cols - 1) / cols);
        string path = Path.Combine(outDir, "glyphs-" + what.Replace(",", "_") + ".png");
        using (var bmp = new Bitmap(cols * cell, rows * cell))
        using (var g = Graphics.FromImage(bmp))
        using (var icon = new Font("Segoe MDL2 Assets", 40, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", 11, GraphicsUnit.Pixel))
        using (var center = new StringFormat { Alignment = StringAlignment.Center })
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            for (int i = 0; i < cells.Count; i++)
            {
                int x = i % cols * cell, y = i / cols * cell;
                g.DrawRectangle(Pens.LightGray, x, y, cell - 1, cell - 1);
                g.DrawString(cells[i].Value, icon, Brushes.Black, new RectangleF(x, y + 12, cell, 50), center);
                g.DrawString(cells[i].Key, small, Brushes.Firebrick, new RectangleF(x + 2, y + cell - 18, cell - 4, 16), center);
            }
            bmp.Save(path, ImageFormat.Png);
        }
        Console.WriteLine(cells.Count + " icons: " + path);
        return 0;
    }
}
