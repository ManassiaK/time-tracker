using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace TimeTracker
{
    /// <summary>The network side of updates (the rules are in CoreUpdate.cs): read version.txt, download the setup
    /// file, check it is the file the release named, and start it. Call from a worker thread, never the UI thread.</summary>
    public static class Updater
    {
        const int MaxSetupBytes = 50 * 1024 * 1024;

        internal static HttpWebRequest Request(string url)   // the phone view's requests (Phone.cs) start from it too
        {
            // .NET 4.x may default to TLS 1.0, which GitHub refuses: allow 1.2 (3072) as well
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "TimeTracker";
            r.Timeout = 15000;
            r.ReadWriteTimeout = 30000;
            return r;
        }

        /// <summary>The text of version.txt. Throws when offline or the page is missing.</summary>
        public static string FetchManifest() { return FetchText(Updates.ManifestUrl); }

        /// <summary>The text of version.sig, the release key's signature of version.txt. Throws like FetchManifest.</summary>
        public static string FetchSignature() { return FetchText(Updates.SignatureUrl); }

        /// <summary>Asks the downloads page which version is the newest and tells the service. Throws like FetchManifest.</summary>
        public static void Check(Service svc) { svc.TakeManifest(FetchManifest(), FetchSignature()); }

        static string FetchText(string url)
        {
            using (var resp = (HttpWebResponse)Request(url).GetResponse())
            using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var buf = new char[1000];
                int n = rd.ReadBlock(buf, 0, buf.Length);
                return new string(buf, 0, n);
            }
        }

        /// <summary>Downloads the setup file for <paramref name="u"/> to the temp folder and returns its path.
        /// A file that isn't exactly the one the release named is deleted and refused.</summary>
        public static string Download(UpdateInfo u)
        {
            string path = Path.Combine(Path.GetTempPath(), SetupName + u.Version + ".exe");
            try
            {
                using (var resp = (HttpWebResponse)Request(Updates.SetupUrl).GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (var dst = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buf = new byte[81920];
                    long total = 0;
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        total += n;
                        if (total > MaxSetupBytes) throw new UserException("The download is far bigger than it should be, so it was stopped.");
                        dst.Write(buf, 0, n);
                    }
                }
                if (!string.Equals(Sha256(path), u.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new UserException("The downloaded file is not the one the release describes, so it was not opened. Try again later.");
                return path;
            }
            catch (UserException) { TryDelete(path); throw; }
            catch (Exception ex)
            {
                TryDelete(path);
                throw new UserException("The update could not be downloaded: " + ex.Message);
            }
        }

        public static string Sha256(string file)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(file))
            {
                var sb = new StringBuilder();
                foreach (byte b in sha.ComputeHash(fs)) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Opens the downloaded setup: it asks this running copy to quit, replaces it and starts the new one.</summary>
        public static void RunSetup(string path)
        {
            Process.Start(path, Installer.UpdateCall(System.Windows.Forms.Application.ExecutablePath, SetupPaths.ForThisPc())).Dispose();
        }

        /// <summary>Deletes the setup files of earlier updates from the temp folder. One that is still open stays until next time.</summary>
        public static void CleanUp(string folder)
        {
            try { foreach (string f in Directory.GetFiles(folder, SetupName + "*.exe")) TryDelete(f); }
            catch (Exception ex) { Log.Error("cleaning up old setup files failed", ex); }
        }
        const string SetupName = "TimeTrackerSetup-";

        static void TryDelete(string path) { try { File.Delete(path); } catch { } }
    }
}
