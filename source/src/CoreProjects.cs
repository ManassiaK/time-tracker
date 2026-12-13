using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>One row of the Projects list on Insights > Sites &amp; docs: a workspace or folder, across apps.</summary>
    public sealed class ProjectTime
    {
        public string Name;
        public double Seconds;
        public readonly List<string> Apps = new List<string>();   // display names, most time first
    }

    public sealed partial class Service
    {
        /// <summary>Time per project in a period, most first: the workspace an editor shows in its title, or the folder of
        /// a file whose path is in the title (<see cref="Extract.ProjectOf"/>), added up across apps. Stored as stats
        /// keys prj|exe|name (<see cref="StatKeys.Project"/>) from the ProjectCollector, so it counts from the version that
        /// added it on; older builds keep the keys as they are. Kept apart from every total.</summary>
        public List<ProjectTime> GetProjects(string start, string end)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var byName = new Dictionary<string, ProjectTime>(StringComparer.OrdinalIgnoreCase);
            var appSecs = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _store.StatSums(start, end, StatKeys.Prefix(StatKeys.Project)))
            {
                string[] p = kv.Key.Split(Sep);
                if (p.Length < 3) continue;
                string exe = p[1], name = p[2];
                ProjectTime t;
                if (!byName.TryGetValue(name, out t)) { t = new ProjectTime { Name = name }; byName[name] = t; appSecs[name] = new Dictionary<string, double>(StringComparer.Ordinal); }
                t.Seconds += kv.Value;
                double cur;
                appSecs[name].TryGetValue(exe, out cur);
                appSecs[name][exe] = cur + kv.Value;
            }
            var list = new List<ProjectTime>(byName.Values);
            foreach (ProjectTime t in list)
            {
                var apps = new List<KeyValuePair<string, double>>(appSecs[t.Name]);
                apps.Sort((a, b) => b.Value.CompareTo(a.Value));
                foreach (var a in apps) t.Apps.Add(AppName(meta, a.Key));
            }
            list.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            return list;
        }
    }
}
