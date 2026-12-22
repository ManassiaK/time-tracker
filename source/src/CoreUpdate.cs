using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace TimeTracker
{
    /// <summary>A newer release: its version and the SHA-256 its setup file must have.</summary>
    public sealed class UpdateInfo
    {
        public string Version, Sha256;
    }

    /// <summary>Where updates come from and how a release describes itself. Each release on the public downloads page
    /// carries TimeTrackerSetup.exe and version.txt (the version on line 1, the setup file's SHA-256 on line 2), both
    /// written by build.bat, and version.sig, the release key's signature of version.txt (tools.bat sign). The check
    /// reads those two small text files only: nothing about the user or the PC is sent.</summary>
    public static class Updates
    {
        public const string Latest = "https://github.com/ManassiaK/time-tracker/releases/latest/download/";
        public const string ManifestUrl = Latest + "version.txt", SetupUrl = Latest + "TimeTrackerSetup.exe";
        public const string SignatureUrl = Latest + "version.sig";

        /// <summary>The public half of the release key. Its private half never leaves the developer's PC (it is not in
        /// the repository or on GitHub), and it signs version.txt as version.sig. An update is only offered when that
        /// signature fits, so someone who could publish a release without the key still can't get it installed.
        /// Changing this key cuts every installed copy off from updates. The tests swap in a key of their own.</summary>
        public static string PublicKey =
            "<RSAKeyValue><Modulus>1A13EUaKm+Vh9CoB+CRWapdlaLZgh5EHDtN+TtI8pCRkPFz3Tzcno/+ZNcHKYR58MQ//3yebrOplFt61n8Rv88cv" +
            "ErYrlovgCG/dnENj0c+HkLNv/YYPEK99suWeXtf7eiiTYwcjwIM6n/HDs6ZPvM/UFJ/awonqeIR9EFav2KVYxbShj7IQO7KwXSLc5vHWAvl1DI" +
            "dXXL+fNl2NU4SrOpblq/ICKQuOYNOMWHRxsjH0LeOCNUtgmNQZCiwX1uIR3SrYgMTKF5JzRClC3pv0eHynuJB3xNAUl78lZ4/CJMNuVG8fnbPs" +
            "XeetaY//j7dZfqPkEErRkpV9wPzj9/ufnw0ZrFZQ2La/hV0JVaBbaRVohrxgyu2MLMQrI88JSKP9wkYo4Un4vPtBk09nMcnhUkKRwXLVQtE4v+" +
            "dJJMp/cqgTxRhyUpECdQMBEHG0QE9/X0/d5ipGFtldgWFXPkBf89SBWZE0p61wIqw/5JhwS9g1sMH1C+4Y4fuoDv8yyYYh</Modulus><Expon" +
            "ent>AQAB</Exponent></RSAKeyValue>";

        /// <summary>True when <paramref name="signature"/> (the text of version.sig) is the release key's signature of
        /// this version and fingerprint. Anything odd (no signature, not base64, a weak or unreadable key) is false.</summary>
        public static bool Verify(UpdateInfo u, string signature)
        {
            if (u == null || string.IsNullOrEmpty(signature) || signature.Length > 1000) return false;
            try
            {
                byte[] sig = Convert.FromBase64String(signature.Trim());
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(PublicKey);
                    return rsa.KeySize >= 2048 && rsa.VerifyHash(SignedHash(u), CryptoConfig.MapNameToOID("SHA256"), sig);
                }
            }
            catch { return false; }
        }

        /// <summary>What the release key signs: the SHA-256 of version.txt as <see cref="Manifest"/> writes it.</summary>
        public static byte[] SignedHash(UpdateInfo u)
        {
            using (SHA256 sha = SHA256.Create()) return sha.ComputeHash(Encoding.UTF8.GetBytes(Manifest(u.Version, u.Sha256)));
        }

        /// <summary>Reads version.txt; null when it isn't one (an error page, a cut-off download).</summary>
        public static UpdateInfo Parse(string text)
        {
            if (text == null || text.Length > 400) return null;
            string[] lines = text.Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return null;
            string v = lines[0].Trim(), h = lines[1].Trim().ToLowerInvariant();
            if (Parts(v) == null || h.Length != 64) return null;
            foreach (char c in h) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            return new UpdateInfo { Version = v, Sha256 = h };
        }

        public static string Manifest(string version, string sha256) { return version + "\n" + sha256.ToLowerInvariant() + "\n"; }

        /// <summary>Above 0 when version a is newer than b ("2026.12.4.10" is newer than "2026.12.4.9"; a missing part is 0).
        /// A version that isn't numbers and dots counts as the oldest.</summary>
        public static int Compare(string a, string b)
        {
            int[] x = Parts(a) ?? new int[0], y = Parts(b) ?? new int[0];
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q) return p.CompareTo(q);
            }
            return 0;
        }

        static int[] Parts(string v)
        {
            if (string.IsNullOrEmpty(v) || v.Length > 40) return null;
            string[] s = v.Split('.');
            if (s.Length < 2 || s.Length > 4) return null;
            var r = new int[s.Length];
            for (int i = 0; i < s.Length; i++)
                if (s[i].Length == 0 || s[i].Length > 6 || !int.TryParse(s[i], System.Globalization.NumberStyles.None, Fmt.Inv, out r[i])) return null;
            return r;
        }
    }

    public sealed partial class Service
    {
        /// <summary>Whether the first-run welcome is still owed. Call once at start-up, before the tracker records
        /// anything: data that is already there means someone who used the app before the welcome existed.</summary>
        public bool WelcomeDueAtStart()
        {
            int w = _store.GetSettings().Welcome;
            if (w == 0)
            {
                w = _store.FirstDay() != null ? 2 : 1;
                _store.EditSettings(s => s.Welcome = w);
                _store.Save();
            }
            return w == 1;
        }

        string _hintsDay; bool _hints;
        /// <summary>The main window's how-to lines ("Double-click an app to edit it") show during the first 7 days
        /// with tracked time, then go: by then they are only clutter.</summary>
        public bool HintsWanted
        {
            get
            {
                string today = Fmt.Iso(Today);
                if (_hintsDay != today)
                {
                    string first = _store.FirstDay();
                    _hints = first == null || (Today - Fmt.ParseDay(first)).TotalDays < 7;
                    _hintsDay = today;
                }
                return _hints;
            }
        }

        public void SetWelcomeShown()
        {
            _store.EditSettings(s => s.Welcome = 2);
            _store.Save();
        }

        public const double UpdateCheckEvery = 24 * 3600;
        /// <summary>This build's version; the tests set it.</summary>
        public string CurrentVersion = Release.Version;
        readonly object _updateGate = new object();
        UpdateInfo _update;
        DateTime _lastUpdateCheck = DateTime.MinValue;

        public bool UpdateCheck { get { return _store.GetSettings().UpdateCheck; } }

        public void SetUpdateCheck(bool on)
        {
            _store.EditSettings(s => s.UpdateCheck = on);
            _store.Save();
            lock (_updateGate) { _lastUpdateCheck = DateTime.MinValue; if (!on) _update = null; }
        }

        /// <summary>True when the caller should fetch version.txt now (on a worker thread) and hand it to
        /// <see cref="TakeManifest"/>: the setting is on and the last look was a day ago or more.</summary>
        public bool UpdateCheckDue(DateTime now)
        {
            if (!UpdateCheck) return false;
            lock (_updateGate)
            {
                if (_lastUpdateCheck != DateTime.MinValue && Math.Abs((now - _lastUpdateCheck).TotalSeconds) < UpdateCheckEvery) return false;
                _lastUpdateCheck = now;
                return true;
            }
        }

        const double UpdateRetryAfter = 3600;   // seconds

        /// <summary>The check couldn't be made (no internet yet, right after the PC started): look again in an hour, not tomorrow.</summary>
        public void UpdateCheckFailed(DateTime now)
        {
            lock (_updateGate) _lastUpdateCheck = now.AddSeconds(UpdateRetryAfter - UpdateCheckEvery);
        }

        /// <summary>Takes what the check downloaded (version.txt and version.sig). Returns the update when it is a newer
        /// version signed with the release key, else null.</summary>
        public UpdateInfo TakeManifest(string text, string signature)
        {
            UpdateInfo u = Updates.Parse(text);
            if (u != null && Updates.Compare(u.Version, CurrentVersion) <= 0) u = null;
            if (u != null && !Updates.Verify(u, signature))
            {
                Log.Info("update " + u.Version + " ignored: it is not signed with Time Tracker's release key");
                u = null;
            }
            lock (_updateGate) _update = u;
            return u;
        }

        /// <summary>The newer version the last check found, or null.</summary>
        public UpdateInfo AvailableUpdate { get { lock (_updateGate) return UpdateCheck ? _update : null; } }

        /// <summary>One notification per new version; after that it waits in Settings.</summary>
        Notice UpdateNotice(DateTime now)
        {
            UpdateInfo u = AvailableUpdate;
            if (u == null || _store.GetSettings().UpdateNotified == u.Version) return null;
            _store.EditSettings(s => s.UpdateNotified = u.Version);
            _store.Save();
            return new Notice
            {
                Kind = "update", Title = "Time Tracker " + u.Version + " is available",
                Text = "Click to open Settings, where one click installs it. Your tracked time is kept."
            };
        }
    }
}
