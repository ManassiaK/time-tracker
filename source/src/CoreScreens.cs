using System;
using System.Collections.Generic;

namespace TimeTracker
{
    public sealed partial class Service
    {
        /// <summary>Insights > Other screens: apps that showed on a screen other than the one with the window in front,
        /// while you were using the PC, most first (Name = display name, Detail = exe). Kept apart from every total.
        /// Stored as stats keys "scr", Sep, exe (<see cref="Tracker.ScreenKey"/>), which older builds keep as they are.</summary>
        public List<NameTime> GetOtherScreens(string start, string end)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            string prefix = Tracker.ScreenKey + Sep;
            var list = new List<NameTime>();
            foreach (var kv in _store.StatSums(start, end, prefix))
            {
                string exe = kv.Key.Substring(prefix.Length);
                list.Add(new NameTime { Name = AppName(meta, exe), Detail = exe, Seconds = kv.Value });
            }
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            return list;
        }
    }
}
