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

        /// <summary>Google's Material 3 colours. <c>Bg</c> is the surface of cards and pages; <c>Window</c> the tinted ground
        /// around them (the main window's header, side rail and the gaps between its cards). <c>Accent</c> is Material's
        /// primary, <c>AccentSoft</c>/<c>AccentSoftText</c> its secondary container (selected switches, the rail's pill,
        /// tonal buttons), <c>Outline</c> the strong edge of buttons and switches, <c>Border</c> the quiet one of boxes.</summary>
        public static Color Bg, Window, Fg, Muted, Grid, Hover, Input, Border, Outline, Button, ButtonHover, Accent, AccentText,
                            AccentSoft, AccentSoftText, Good, GoodSoft, GoodSoftText, Warn, Bad, Other;
        /// <summary>Material's tinted surface containers: <c>Surface1</c> for tiles and tracks on a card (the hero's facts,
        /// the timeline's track, the blocks of a list), <c>Surface2</c> a step stronger (text boxes, unpicked buttons of a
        /// group, grid lines), <c>Surface3</c> the strongest (a text box that lies on a block).</summary>
        public static Color Surface1, Surface2, Surface3;
        public static Color[] Series;

        // Google's chart colours: Work blue, Games orange, Browsing green, Entertainment amber, Social pink, then cyan and
        // purple for the first two categories of your own. Dark uses their light tones, as Google's dark charts do.
        static readonly Color[] SeriesLight =
        {
            ColorTranslator.FromHtml("#1a73e8"), ColorTranslator.FromHtml("#e8710a"), ColorTranslator.FromHtml("#1e8e3e"),
            ColorTranslator.FromHtml("#f9ab00"), ColorTranslator.FromHtml("#e52592"), ColorTranslator.FromHtml("#12b5cb"),
            ColorTranslator.FromHtml("#9334e6")
        };
        static readonly Color[] SeriesDark =
        {
            ColorTranslator.FromHtml("#8ab4f8"), ColorTranslator.FromHtml("#fcad70"), ColorTranslator.FromHtml("#81c995"),
            ColorTranslator.FromHtml("#fdd663"), ColorTranslator.FromHtml("#ff8bcb"), ColorTranslator.FromHtml("#78d9ec"),
            ColorTranslator.FromHtml("#c58af9")
        };

        /// <summary>Google Sans Flex (AppFonts). <c>BaseBold</c>, <c>SmallBold</c>, <c>Head</c>, <c>Mid</c> and <c>Big</c> are its
        /// medium weight, Material's choice for labels and headings; <c>Title</c> and <c>Hero</c> are regular, large.</summary>
        public static Font Base, Title, Big, Mid, Small, Head, Hero, BaseBold, SmallBold;

        /// <summary>Whether things may move (Windows' own "Animation effects" switch). Off until Program turns it on, so tests
        /// and pictures always see the finished drawing.</summary>
        public static bool Animate;

        public static int Slots { get { return SeriesLight.Length; } }
        /// <summary>Slots at or above this carry a shade: slot = colour + ShadeStep * shade (1, 2: the 2nd and 3rd app of a
        /// category in the Apps view, each a step fainter, so apps keep their category's colour and still differ).</summary>
        public const int ShadeStep = 100;
        /// <summary>The System category's slot: a blue-grey of its own, so it isn't taken for "Other".</summary>
        public static int SystemSlot { get { return Slots + 1; } }
        static Color SystemGrey;
        public static Color SlotColor(int slot)
        {
            int c = slot % ShadeStep, shade = slot / ShadeStep;
            Color col = c < Slots ? Series[c] : c == SystemSlot ? SystemGrey : Other;
            return shade == 0 ? col : Blend(col, Bg, shade == 1 ? 0.7 : 0.5);   // fainter still, a bar is muddy on a dark ground
        }
        /// <summary>Orders slots by colour, then shade, so one category's apps sit together in a stacked bar.</summary>
        public static readonly Comparison<int> SlotOrder = (a, b) => a % ShadeStep != b % ShadeStep ? (a % ShadeStep).CompareTo(b % ShadeStep) : a.CompareTo(b);

        /// <summary>A category's colour slot: Work blue, Games orange, Browsing green, Entertainment amber, Social pink,
        /// System blue-grey, Other grey (= Slots), and the first two custom categories asked about get cyan and purple, in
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
                case "system": return SystemSlot;
                case "other": return Slots;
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

        /// <summary>A surface under the mouse, Material's state layer: the text colour at 8% over it.</summary>
        public static Color Over(Color surface) { return Blend(Fg, surface, 0.08); }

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

        /// <summary>Windows' own display scaling (1.5 at 150%).</summary>
        public static float ScreenScale()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); }
            catch { return 1f; }
        }

        public static void Init(bool dark) { Init(dark, 100); }

        /// <summary>Set colours, fonts and scale. Windows created earlier keep the old ones: rebuild them after calling this.</summary>
        public static void Init(bool dark, int scalePercent)
        {
            Dark = dark;
            ScalePercent = Math.Max(50, Math.Min(300, scalePercent));
            Zoom = ScalePercent / 100f;
            S = ScreenScale() * Zoom;

            if (dark)
            {
                Bg = ColorTranslator.FromHtml("#1e1f20"); Window = ColorTranslator.FromHtml("#131314"); Fg = ColorTranslator.FromHtml("#e3e3e3");
                Surface1 = ColorTranslator.FromHtml("#282a2c"); Surface2 = ColorTranslator.FromHtml("#333537"); Surface3 = ColorTranslator.FromHtml("#444746");
                Muted = ColorTranslator.FromHtml("#c4c7c5");
                GoodSoftText = ColorTranslator.FromHtml("#c4eed0");
                Accent = ColorTranslator.FromHtml("#a8c7fa"); AccentText = ColorTranslator.FromHtml("#062e6f");
                AccentSoft = ColorTranslator.FromHtml("#004a77"); AccentSoftText = ColorTranslator.FromHtml("#c2e7ff");
                Outline = ColorTranslator.FromHtml("#8e918f"); Border = ColorTranslator.FromHtml("#444746");
                Good = ColorTranslator.FromHtml("#6dd58c"); GoodSoft = ColorTranslator.FromHtml("#0f5223");
                Warn = ColorTranslator.FromHtml("#e0a030"); Bad = ColorTranslator.FromHtml("#f2b8b5");
                Other = ColorTranslator.FromHtml("#80868b"); SystemGrey = ColorTranslator.FromHtml("#b3c3d1"); Series = SeriesDark;
            }
            else
            {
                Bg = Color.White; Window = ColorTranslator.FromHtml("#f8fafd"); Fg = ColorTranslator.FromHtml("#1f1f1f");
                Surface1 = ColorTranslator.FromHtml("#f0f4f9"); Surface2 = ColorTranslator.FromHtml("#e9eef6"); Surface3 = ColorTranslator.FromHtml("#dde3ea");
                Muted = ColorTranslator.FromHtml("#5f6368");
                GoodSoftText = ColorTranslator.FromHtml("#0f5223");
                Accent = ColorTranslator.FromHtml("#0b57d0"); AccentText = Color.White;
                AccentSoft = ColorTranslator.FromHtml("#d3e3fd"); AccentSoftText = ColorTranslator.FromHtml("#041e49");
                Outline = ColorTranslator.FromHtml("#747775"); Border = ColorTranslator.FromHtml("#c4c7c5");
                Good = ColorTranslator.FromHtml("#146c2e"); GoodSoft = ColorTranslator.FromHtml("#c4eed0");
                Warn = ColorTranslator.FromHtml("#9a5b00"); Bad = ColorTranslator.FromHtml("#b3261e");
                Other = ColorTranslator.FromHtml("#9aa0a6"); SystemGrey = ColorTranslator.FromHtml("#4f6577"); Series = SeriesLight;
            }
            Grid = Blend(Fg, Bg, 0.12);
            Hover = Blend(Fg, Bg, 0.08);   // Material's hover: the text colour at 8% over the surface
            Input = Surface2;   // Google's filled text box: a tone of its own instead of an outline
            Button = Bg;
            ButtonHover = Blend(Accent, Bg, 0.08);

            FontFamily reg = AppFonts.Regular, med = AppFonts.Medium;
            Base = new Font(reg, Pt(9.75f));
            Title = new Font(reg, Pt(16f));
            Big = new Font(med, Pt(19f));
            Mid = new Font(med, Pt(13f));
            Small = new Font(reg, Pt(9f));
            Head = new Font(med, Pt(11f));
            Hero = new Font(reg, Pt(29f));   // the big total at the top of the main window
            BaseBold = new Font(med, Pt(9.75f));
            SmallBold = new Font(med, Pt(9f));
            ToolStripManager.Renderer = new ThemedMenuRenderer();   // every menu (side rail, right-click, tray) in these colours
        }

        // ------------------------------------------------------------ small native helpers
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);

        /// <summary>Room between an editable combo box's edge and its text (Windows puts the text right against it). Call
        /// once the handle exists.</summary>
        public static void PadText(ComboBox c)
        {
            try
            {
                if (!c.IsHandleCreated) return;
                IntPtr h = GetWindow(c.Handle, 5);   // GW_CHILD: the combo's edit field
                int m = FieldPad - 3;
                if (h != IntPtr.Zero) SendMessage(h, 0xD3, (IntPtr)3, (IntPtr)(m | (m << 16)));   // EM_SETMARGINS, left and right
            }
            catch { }
        }

        /// <summary>Centres an editable combo box's text field, <paramref name="textHeight"/> high (inside the border).</summary>
        public static void CentreEdit(ComboBox c, int textHeight)
        {
            try
            {
                IntPtr h = GetWindow(c.Handle, 5);
                RECT r;
                if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return;
                int top = Math.Max(1, (c.ClientSize.Height - textHeight) / 2), left = c.PointToClient(new Point(r.Left, r.Top)).X;
                SetWindowPos(h, IntPtr.Zero, left, top, r.Right - r.Left, Math.Min(textHeight, c.ClientSize.Height - 2), 0x14);   // no z-order, no activate
            }
            catch { }
        }

        /// <summary>Where an editable combo box's text field is in its client area (empty for one without).</summary>
        public static Rectangle EditBounds(ComboBox c)
        {
            try
            {
                IntPtr h = GetWindow(c.Handle, 5);
                RECT r;
                if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return Rectangle.Empty;
                return new Rectangle(c.PointToClient(new Point(r.Left, r.Top)), new Size(r.Right - r.Left, r.Bottom - r.Top));
            }
            catch { return Rectangle.Empty; }
        }

        public static void MakeDpiAware()
        {
            try { SetProcessDpiAwareness(1); return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        /// <summary>Rounded window corners on Windows 11 (ignored elsewhere), for borderless pop-ups.</summary>
        public static bool RoundCorners(IntPtr hwnd)
        {
            try { int round = 2; return DwmSetWindowAttribute(hwnd, 33, ref round, 4) == 0; } catch { return false; }
        }

        /// <summary>The window is there for everyone but the eye (DWMWA_CLOAK), until it is painted. False: Windows can't do that.</summary>
        public static bool Cloak(IntPtr hwnd, bool on)
        {
            try { int v = on ? 1 : 0; return DwmSetWindowAttribute(hwnd, 13, ref v, 4) == 0; } catch { return false; }
        }

        /// <summary>WM_SETREDRAW: off, a control doesn't work out or paint what changes, until it is on again.</summary>
        public static void Redraw(Control c, bool on) { if (c.IsHandleCreated) SendMessage(c.Handle, 0x000B, (IntPtr)(on ? 1 : 0), IntPtr.Zero); }

        /// <summary>The colour of the hairline Windows 11 draws around a window with rounded corners.</summary>
        public static void EdgeColor(IntPtr hwnd, Color c)
        {
            try { int bgr = ColorTranslator.ToWin32(c); DwmSetWindowAttribute(hwnd, 34, ref bgr, 4); } catch { }
        }

        /// <summary>The corner radius of text boxes and drop-downs (buttons are pills).</summary>
        public static int Radius { get { return Px(12); } }

        /// <summary>The height of text boxes, drop-downs and button groups: that of the buttons beside them.</summary>
        public static int FieldHeight { get { return Px(34); } }

        /// <summary>Room between the edge of a text box or drop-down and its text.</summary>
        public static int FieldPad { get { return Px(12); } }

        /// <summary>The corner radius of cards (the main window's sections, a page).</summary>
        public static int CardRadius { get { return Px(20); } }

        /// <summary>The first solid background colour behind a control (labels and panels are often transparent).</summary>
        public static Color BackOf(Control c)
        {
            for (Control p = c == null ? null : c.Parent; p != null; p = p.Parent)
                if (p.BackColor.A == 255) return p.BackColor;
            return Bg;
        }

        /// <summary>Turns a square, already painted box into a rounded one: draws its outline, <paramref name="line"/> wide (0:
        /// none), then paints the corners in the colour behind the control. That comes last, so the edge is a smooth step
        /// from one colour to the other.</summary>
        public static void RoundFrame(Graphics g, Rectangle r, Color behind, float radius, Color outline, float line)
        {
            if (r.Width < 4 || r.Height < 4) return;
            GraphicsState before = g.Save();
            g.SetClip(r, CombineMode.Intersect);   // a picture has other controls around it
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (GraphicsPath path = HeroPanel.Rounded(r, radius))
            {
                if (line > 0) using (var pen = new Pen(outline, 2 * line)) g.DrawPath(pen, path);   // its outer half goes with the corners
                path.AddRectangle(r);   // round inside a square: what is filled now lies between the two
                using (var fill = new SolidBrush(behind)) g.FillPath(fill, path);
            }
            g.Restore(before);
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

        /// <summary>The caption bar in the theme: dark in dark mode (Windows 10 1809+ and 11), and on Windows 11 the colour
        /// of the window's own ground with its text colour, so the title runs into the header as in Google's apps.</summary>
        public static void DarkTitleBar(IntPtr hwnd) { DarkTitleBar(hwnd, Bg); }

        public static void DarkTitleBar(IntPtr hwnd, Color caption)
        {
            try
            {
                if (Dark)
                {
                    int one = 1;
                    if (DwmSetWindowAttribute(hwnd, 20, ref one, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref one, 4);
                }
                int back = caption.R | (caption.G << 8) | (caption.B << 16), text = Fg.R | (Fg.G << 8) | (Fg.B << 16);
                DwmSetWindowAttribute(hwnd, 35, ref back, 4);   // DWMWA_CAPTION_COLOR: ignored before Windows 11
                DwmSetWindowAttribute(hwnd, 36, ref text, 4);   // DWMWA_TEXT_COLOR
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
