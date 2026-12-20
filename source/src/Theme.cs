using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimeTracker
{
    /// <summary>Colours, fonts and DPI scale shared by every window. Light or dark, following Windows.</summary>
    public static class Theme
    {
        public static bool Dark;
        /// <summary>Pixels per 96-DPI pixel: Windows' display scaling times the user's size setting. Use Px() for sizes.</summary>
        public static float S = 1f;
        /// <summary>The user's size setting alone (1.2 = 120%). Fonts are in points, which Windows already scales by DPI,
        /// so fonts multiply by this (use Pt()), never by S.</summary>
        public static float Zoom = 1f;
        public static int ScalePercent = 100;

        public static Color Bg, Fg, Muted, Grid, Hover, Input, Border, Button, ButtonHover, Accent, AccentText, Good, Warn, Bad, Other;
        public static Color[] Series;

        static readonly Color[] SeriesLight =
        {
            ColorTranslator.FromHtml("#257de0"), ColorTranslator.FromHtml("#f47230"), ColorTranslator.FromHtml("#00b894"),
            ColorTranslator.FromHtml("#f2a600"), ColorTranslator.FromHtml("#ee7fac"), ColorTranslator.FromHtml("#008a17"),
            ColorTranslator.FromHtml("#6a4ce2")
        };
        static readonly Color[] SeriesDark =
        {
            ColorTranslator.FromHtml("#338ced"), ColorTranslator.FromHtml("#e76624"), ColorTranslator.FromHtml("#00a888"),
            ColorTranslator.FromHtml("#d28e05"), ColorTranslator.FromHtml("#e24d8b"), ColorTranslator.FromHtml("#0aac23"),
            ColorTranslator.FromHtml("#9887ef")
        };

        public static Font Base, Title, Big, Mid, Small, Head, Hero, BaseBold;

        /// <summary>Whether things may move (Windows' own "Animation effects" switch). Off until Program turns it on, so tests
        /// and pictures always see the finished drawing.</summary>
        public static bool Animate;

        public static int Slots { get { return SeriesLight.Length; } }
        /// <summary>Slots at or above this carry a shade: slot = colour + ShadeStep * shade (1, 2: the 2nd and 3rd app of a
        /// category in the Apps view, each a step fainter, so apps keep their category's colour and still differ).</summary>
        public const int ShadeStep = 100;
        public static Color SlotColor(int slot)
        {
            int c = slot % ShadeStep, shade = slot / ShadeStep;
            Color col = c < Slots ? Series[c] : Other;
            return shade == 0 ? col : Blend(col, Bg, 1 - 0.3 * Math.Min(2, shade));
        }
        /// <summary>Orders slots by colour, then shade, so one category's apps sit together in a stacked bar.</summary>
        public static readonly Comparison<int> SlotOrder = (a, b) => a % ShadeStep != b % ShadeStep ? (a % ShadeStep).CompareTo(b % ShadeStep) : a.CompareTo(b);

        /// <summary>A category's colour slot: Work blue, Games orange, Browsing green, Entertainment amber, Social pink,
        /// System and Other grey (= Slots), and the first two custom categories asked about get green and purple, in
        /// the order asked (<paramref name="custom"/> keeps that order: one per window or pop-up).</summary>
        public static int CategorySlot(string name, System.Collections.Generic.Dictionary<string, int> custom)
        {
            switch ((name ?? "").ToLowerInvariant())
            {
                case "work": return 0;
                case "games": return 1;
                case "browsing": return 2;
                case "entertainment": return 3;
                case "social": return 4;
                case "system": case "other": return Slots;
            }
            int s;
            name = name ?? "";
            if (custom.TryGetValue(name, out s)) return s;
            s = custom.Count == 0 ? 5 : custom.Count == 1 ? 6 : Slots;
            custom[name] = s;
            return s;
        }
        public static int Px(double v) { return (int)Math.Round(v * S); }
        /// <summary>A font size in points, scaled by the user's size setting.</summary>
        public static float Pt(float points) { return points * Zoom; }

        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)Math.Round(b.R + (a.R - b.R) * t),
                (int)Math.Round(b.G + (a.G - b.G) * t),
                (int)Math.Round(b.B + (a.B - b.B) * t));
        }

        public static bool WindowsDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static void Init(bool dark) { Init(dark, 100); }

        /// <summary>Set colours, fonts and scale. Windows created earlier keep the old ones: rebuild them after calling this.</summary>
        public static void Init(bool dark, int scalePercent)
        {
            Dark = dark;
            ScalePercent = Math.Max(50, Math.Min(300, scalePercent));
            Zoom = ScalePercent / 100f;
            float dpi;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = Math.Max(1f, g.DpiX / 96f);
            }
            catch { dpi = 1f; }
            S = dpi * Zoom;

            if (dark)
            {
                Bg = ColorTranslator.FromHtml("#1c1c1c"); Fg = ColorTranslator.FromHtml("#fafafa");
                Accent = ColorTranslator.FromHtml("#4cc2ff"); AccentText = Color.Black;
                Good = ColorTranslator.FromHtml("#3ccf5a"); Warn = ColorTranslator.FromHtml("#e0a030"); Bad = ColorTranslator.FromHtml("#ff8a8a");
                Other = ColorTranslator.FromHtml("#6b6b70"); Series = SeriesDark;
            }
            else
            {
                Bg = ColorTranslator.FromHtml("#fafafa"); Fg = ColorTranslator.FromHtml("#1c1c1c");
                Accent = ColorTranslator.FromHtml("#0067c0"); AccentText = Color.White;
                Good = ColorTranslator.FromHtml("#0f7b0f"); Warn = ColorTranslator.FromHtml("#b36b00"); Bad = ColorTranslator.FromHtml("#c42b1c");
                Other = ColorTranslator.FromHtml("#a8a8ad"); Series = SeriesLight;
            }
            Muted = Blend(Fg, Bg, 0.55);
            Grid = Blend(Fg, Bg, 0.12);
            Hover = Blend(Fg, Bg, 0.07);
            Border = Blend(Fg, Bg, 0.20);
            Input = dark ? Blend(Fg, Bg, 0.06) : Color.White;
            Button = dark ? Blend(Fg, Bg, 0.10) : Color.White;
            ButtonHover = dark ? Blend(Fg, Bg, 0.18) : Blend(Fg, Bg, 0.06);

            string fam = "Segoe UI";
            Base = new Font(fam, Pt(9.75f));
            Title = new Font(fam, Pt(15f), FontStyle.Bold);
            Big = new Font(fam, Pt(19f), FontStyle.Bold);
            Mid = new Font(fam, Pt(13f), FontStyle.Bold);
            Small = new Font(fam, Pt(9f));
            Head = new Font(fam, Pt(11f), FontStyle.Bold);
            Hero = new Font("Segoe UI Semibold", Pt(28f));   // the big total at the top of the main window
            BaseBold = new Font(fam, Pt(9.75f), FontStyle.Bold);
            ToolStripManager.Renderer = new ThemedMenuRenderer();   // every menu (footer, right-click, tray) in these colours
        }

        // ------------------------------------------------------------ small native helpers
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int cmd);

        /// <summary>Room between a text box's border and its text (Windows puts the text right against it). For an
        /// editable combo box this pads the text field inside it. Call once the handle exists.</summary>
        public static void PadText(Control c)
        {
            try
            {
                if (!c.IsHandleCreated) return;
                IntPtr h = c is ComboBox ? GetWindow(c.Handle, 5) : c.Handle;   // GW_CHILD: the combo's edit field
                int m = Px(4);
                if (h != IntPtr.Zero) SendMessage(h, 0xD3, (IntPtr)3, (IntPtr)(m | (m << 16)));   // EM_SETMARGINS, left and right
            }
            catch { }
        }

        public static void MakeDpiAware()
        {
            try { SetProcessDpiAwareness(1); return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        /// <summary>Dark caption bar on Windows 10 (1809+) and 11.</summary>
        /// <summary>Rounded window corners on Windows 11 (ignored elsewhere), for borderless pop-ups.</summary>
        public static bool RoundCorners(IntPtr hwnd)
        {
            try { int round = 2; return DwmSetWindowAttribute(hwnd, 33, ref round, 4) == 0; } catch { return false; }
        }

        /// <summary>The corner radius of buttons, text boxes and drop-downs.</summary>
        public static int Radius { get { return Px(6); } }

        /// <summary>The first solid background colour behind a control (labels and panels are often transparent).</summary>
        public static Color BackOf(Control c)
        {
            for (Control p = c == null ? null : c.Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return Bg;
        }

        /// <summary>Turns a square, already painted box into a rounded one: paints what lies outside the rounded outline
        /// in the colour behind the control, then draws the outline.</summary>
        public static void RoundFrame(Graphics g, Rectangle r, Color behind, Color border)
        {
            if (r.Width < 4 || r.Height < 4) return;
            var box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (GraphicsPath path = HeroPanel.Rounded(box, Radius))
            using (var outside = new Region(r))
            using (var fill = new SolidBrush(behind))
            using (var pen = new Pen(border))
            {
                outside.Exclude(path);
                g.FillRegion(fill, outside);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawPath(pen, path);
                g.SmoothingMode = old;
            }
        }

        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        /// <summary>Paints over a whole native control, its border included (a text box's border isn't in its client area).</summary>
        public static void PaintWindow(Control c, Action<Graphics> paint)
        {
            if (!c.IsHandleCreated) return;
            IntPtr dc = IntPtr.Zero;
            try
            {
                dc = GetWindowDC(c.Handle);
                if (dc == IntPtr.Zero) return;
                using (Graphics g = Graphics.FromHdc(dc)) paint(g);
            }
            catch { }
            finally { if (dc != IntPtr.Zero) ReleaseDC(c.Handle, dc); }
        }

        public static void DarkTitleBar(IntPtr hwnd)
        {
            if (!Dark) return;
            try
            {
                int one = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref one, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref one, 4);
            }
            catch { }
        }

        /// <summary>Dark scrollbars / list chrome for a native control.</summary>
        public static void DarkControl(Control c)
        {
            if (!Dark || !c.IsHandleCreated) return;
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
    }
}
