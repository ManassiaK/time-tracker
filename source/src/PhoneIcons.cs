using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace TimeTracker
{
    /// <summary>The icons for the phone view (who gets one: CorePhoneIcons.cs), as the window has them, small enough to send. On a
    /// worker thread, without a window.</summary>
    public static class PhoneIcons
    {
        /// <summary>The icon of an app (its key) or a well-known website, or null.</summary>
        public static PhoneIcon For(Service svc, string name, bool site)
        {
            try
            {
                using (Bitmap b = site ? SiteIcons.Raw(name) : OfApp(svc, name)) return b != null ? Small(b) : null;
            }
            catch (Exception ex) { Log.Error("phone: an icon is left out", ex); return null; }   // no name: a site's never goes into the log
        }

        /// <summary>The kept copy first: a small file, where the exe can be a big one on a slow disk.</summary>
        static Bitmap OfApp(Service svc, string exe)
        {
            AppInfo a;
            string path = svc.Store.GetApps().TryGetValue(exe, out a) ? a.Path : null;
            return path == null ? null : MainForm.KeptIcon(svc.Store.Dir, exe, null) ?? WinPlatform.LoadIcon(path);
        }

        /// <summary>At 64 px, or at 48 when that is too many bytes for the relay; null when that is, too.</summary>
        public static PhoneIcon Small(Bitmap b)
        {
            int plate = SiteIcons.Plate(b);
            foreach (int size in new[] { 64, 48 })
                using (var to = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                using (var png = new MemoryStream())
                {
                    using (Graphics g = Graphics.FromImage(to))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(b, new Rectangle(0, 0, size, size));
                    }
                    to.Save(png, ImageFormat.Png);
                    if (png.Length <= Service.PhoneIconBytes) return new PhoneIcon { Png = png.ToArray(), Plate = plate };
                }
            return null;
        }
    }
}
