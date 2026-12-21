using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace TimeTracker
{
    /// <summary>
    /// Google Sans Flex (SIL Open Font License 1.1, assets\fonts\OFL.txt), built into the exe as three static weights:
    /// Regular and Bold (family "Google Sans Flex") and Medium (its own family, "Google Sans Flex Medium"). Each is
    /// loaded twice from memory, never installed: into a GDI+ collection for the Font objects and painting, and into GDI
    /// (AddFontMemResourceEx) so TextRenderer and the native controls find the same faces by name. Without the
    /// resources (or if loading fails) everything falls back to Segoe UI.
    /// </summary>
    public static class AppFonts
    {
        static readonly object Lock = new object();
        static PrivateFontCollection _fonts;
        static FontFamily _regular, _medium;
        static bool _loaded;

        /// <summary>Regular and Bold: body text, titles and numbers.</summary>
        public static FontFamily Regular { get { Load(); return _regular; } }

        /// <summary>Medium (500), regular style only: headings, labels on buttons and chips (Material's "label" type).</summary>
        public static FontFamily Medium { get { Load(); return _medium; } }

        /// <summary>True when Google Sans Flex is in use (false: the Segoe UI fallback).</summary>
        public static bool Bundled { get { Load(); return _fonts != null; } }

        [DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr font, uint size, IntPtr pdv, ref uint fonts);

        static void Load()
        {
            if (_loaded) return;
            lock (Lock)
            {
                if (_loaded) return;
                try
                {
                    var pfc = new PrivateFontCollection();
                    int n = 0;
                    foreach (string name in new[] { "regular", "medium", "bold" })
                        if (Add(pfc, "TimeTracker.font-" + name + ".ttf")) n++;
                    FontFamily reg = null, med = null;
                    foreach (FontFamily f in pfc.Families)
                    {
                        if (f.Name == "Google Sans Flex") reg = f;
                        else if (f.Name == "Google Sans Flex Medium") med = f;
                    }
                    if (n == 3 && reg != null && med != null && reg.IsStyleAvailable(FontStyle.Bold))
                    {
                        _fonts = pfc; _regular = reg; _medium = med;
                    }
                    else pfc.Dispose();
                }
                catch (Exception ex) { Log.Error("the app's font did not load", ex); }
                if (_fonts == null)
                {
                    _regular = new FontFamily("Segoe UI");
                    try { _medium = new FontFamily("Segoe UI Semibold"); } catch { _medium = _regular; }
                }
                _loaded = true;
            }
        }

        /// <summary>One font file from the exe's resources into both GDI+ and GDI. Its memory stays allocated for the
        /// life of the process, as both require.</summary>
        static bool Add(PrivateFontCollection pfc, string resource)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) return false;
                var bytes = new byte[s.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int r = s.Read(bytes, read, bytes.Length - read);
                    if (r <= 0) return false;
                    read += r;
                }
                IntPtr mem = Marshal.AllocCoTaskMem(bytes.Length);
                Marshal.Copy(bytes, 0, mem, bytes.Length);
                pfc.AddMemoryFont(mem, bytes.Length);
                uint count = 0;
                AddFontMemResourceEx(mem, (uint)bytes.Length, IntPtr.Zero, ref count);
                return true;
            }
        }
    }
}
