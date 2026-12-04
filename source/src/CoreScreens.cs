using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>One row of Insights > Calls &amp; sound.</summary>
    public sealed class AppCallsSound { public string Exe, Name; public double Calls, Sound; }

    public sealed partial class Service
    {
        /// <summary>Insights > Other screens: apps that showed on a screen other than the one with the window in front,
        /// while you were using the PC, most first (Name = display name, Detail = exe). Kept apart from every total.
        /// Stored as stats keys scr|exe (<see cref="StatKeys.Screen"/>), which older builds keep as they are.</summary>
        public List<NameTime> GetOtherScreens(string start, string end)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            string prefix = StatKeys.Prefix(StatKeys.Screen);
            var list = new List<NameTime>();
            foreach (var kv in _store.StatSums(start, end, prefix))
            {
                string exe = kv.Key.Substring(prefix.Length);
                list.Add(new NameTime { Name = AppName(meta, exe), Detail = exe, Seconds = kv.Value });
            }
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            return list;
        }

        /// <summary>Insights > Calls &amp; sound: per app, the time it had the microphone or camera (<see cref="StatKeys.Call"/>) and the
        /// time it played sound while another app was in front (<see cref="StatKeys.Sound"/>), while you were using the PC.
        /// Most first. Kept apart from every total.</summary>
        public List<AppCallsSound> GetCallsAndSound(string start, string end)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var byExe = new Dictionary<string, AppCallsSound>(StringComparer.Ordinal);
            foreach (string kind in new[] { StatKeys.Call, StatKeys.Sound })
            {
                string prefix = StatKeys.Prefix(kind);
                foreach (var kv in _store.StatSums(start, end, prefix))
                {
                    string exe = kv.Key.Substring(prefix.Length);
                    AppCallsSound a;
                    if (!byExe.TryGetValue(exe, out a)) { a = new AppCallsSound { Exe = exe, Name = AppName(meta, exe) }; byExe[exe] = a; }
                    if (kind == StatKeys.Call) a.Calls += kv.Value; else a.Sound += kv.Value;
                }
            }
            var list = new List<AppCallsSound>(byExe.Values);
            list.Sort((a, b) => (b.Calls + b.Sound).CompareTo(a.Calls + a.Sound));
            return list;
        }
    }
}
