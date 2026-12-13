using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TimeTracker
{
    /// <summary>Loading and saving every data file (formats are pinned by tests\samples).</summary>
    public sealed partial class UsageStore
    {
        void Load()
        {
            Reset();
            foreach (string tmp in Directory.GetFiles(_dir, "*.tmp"))
            {
                try { File.Delete(tmp); } catch { }
            }

            string sp = Path.Combine(_dir, "settings.ini");
            if (File.Exists(sp))
            {
                foreach (string line in File.ReadAllLines(sp, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    ReadSetting(k, v);
                }
            }

            string ap = Path.Combine(_dir, "apps.tsv");
            if (File.Exists(ap))
            {
                foreach (string line in File.ReadAllLines(ap, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 5 || p[0].Length == 0) continue;
                    _apps[p[0]] = new AppInfo
                    {
                        Exe = p[0],
                        Path = p[1].Length > 0 ? p[1] : null,
                        Name = p[2].Length > 0 ? p[2] : null,
                        CustomName = p[3].Length > 0 ? p[3] : null,
                        Ignored = p[4] == "1",
                        Category = p.Length > 5 && p[5].Length > 0 ? p[5] : null
                    };
                }
            }
            foreach (string exe in DefaultIgnored)
            {
                if (!_apps.ContainsKey(exe)) { _apps[exe] = new AppInfo { Exe = exe, Ignored = true }; _dirtyApps = true; }
            }

            string lp = Path.Combine(_dir, "limits.tsv");
            if (File.Exists(lp))
            {
                foreach (string line in File.ReadAllLines(lp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    double secs;
                    if (p.Length < 2 || p[0].Length == 0) continue;
                    if (double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out secs) && secs > 0 && secs <= 86400)
                        Scoped(p.Length > 2 ? LimitScope.Clean(p[2]) : LimitScope.All)[p[0]] = secs;   // third column: weekdays / weekends
                }
            }

            foreach (string file in Directory.GetFiles(_dir, "sessions-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime d; double a, b;
                    if (p.Length < 4 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d)) continue;
                    if (!double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out a) || !double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out b)) continue;
                    if (a < 0 || b <= a || b > 31 * 3600 || p[3].Length == 0) continue;
                    List<Segment> list;
                    if (!_segments.TryGetValue(p[0], out list)) { list = new List<Segment>(); _segments[p[0]] = list; }
                    list.Add(new Segment { Exe = p[3], Start = a, End = b, Cat = p.Length > 4 && p[4].Length > 0 ? p[4] : null });
                }
            }
            foreach (var l in _segments.Values) l.Sort((x, y) => x.Start.CompareTo(y.Start));

            foreach (string file in Directory.GetFiles(_dir, "usage-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 5) continue;
                    DateTime d; int hour; double secs;
                    if (!Fmt.TryParseDay(p[0], out d) || p[0].Length != 10) continue;
                    if (!int.TryParse(p[1], NumberStyles.Integer, Fmt.Inv, out hour) || hour < 0 || hour > 23) continue;
                    if (!double.TryParse(p[4], NumberStyles.Float, Fmt.Inv, out secs)
                        || double.IsNaN(secs) || double.IsInfinity(secs) || secs <= 0 || secs > 86400) continue;
                    AddLocked(p[0], hour, p[2], p[3], p.Length > 5 ? p[5] : "", secs, false);
                }
            }

            foreach (string file in Directory.GetFiles(_dir, "stats-*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime d; double v;
                    if (p.Length < 3 || p[0].Length != 10 || !Fmt.TryParseDay(p[0], out d) || p[1].Length == 0) continue;
                    if (!double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out v) || double.IsNaN(v) || double.IsInfinity(v) || v <= 0 || v > 1e9) continue;
                    AddStatLocked(p[0], p[1], v, false);
                }
            }

            string rp = Path.Combine(_dir, "rules.tsv");
            if (File.Exists(rp))
                foreach (string line in File.ReadAllLines(rp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length >= 3 && p[0].Length > 0 && p[2].Length > 0) _rules.Add(new TitleRule { Contains = p[0], Exe = p[1], Category = p[2] });
                }

            string mp = Path.Combine(_dir, "milestones.tsv");
            if (File.Exists(mp))
                foreach (string line in File.ReadAllLines(mp, Encoding.UTF8)) if (line.Trim().Length > 0) _milestones.Add(line.Trim());

            string fp = Path.Combine(_dir, "focus.tsv");
            if (File.Exists(fp))
                foreach (string line in File.ReadAllLines(fp, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    DateTime st; int mins; double f, dd;
                    if (p.Length < 5 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", Fmt.Inv, DateTimeStyles.None, out st)) continue;
                    if (!int.TryParse(p[1], NumberStyles.Integer, Fmt.Inv, out mins) || !double.TryParse(p[2], NumberStyles.Float, Fmt.Inv, out f)
                        || !double.TryParse(p[3], NumberStyles.Float, Fmt.Inv, out dd)) continue;
                    _focus.Add(new FocusRecord { Start = st, Minutes = mins, Focused = f, Distracted = dd, Completed = p[4] == "1" });
                }

            RekeyGenericApps();
        }

        /// <summary>Builds before 2026.12.9 stored every game shipped as game.exe under that bare name, so a second such game
        /// landed on the first (its time, and its path, so the icon changed while the name stayed). Such an app moves under
        /// <see cref="AppNames.KeyFor"/>'s key, the one new samples get. When the stored name is another game's than the folder
        /// in the path (the second game was played on top), the name wins: its history keeps its name, and the path is dropped
        /// until that game runs again. Harmless to run again; older builds read the new keys as apps they don't know.</summary>
        void RekeyGenericApps()
        {
            var moves = new List<KeyValuePair<string, string>>();
            foreach (AppInfo a in _apps.Values)
            {
                if (a.Exe.IndexOf('\\') >= 0 || !AppNames.IsGeneric(Fmt.Stem(a.Exe))) continue;
                string folder = AppNames.FromFolder(a.Path);
                if (string.IsNullOrEmpty(folder)) continue;      // nothing names it: new samples stay under the bare name too
                string key;
                if (!string.IsNullOrEmpty(a.Name) && !AppNames.IsGeneric(a.Name) && !AppNames.Alike(a.Name, folder))
                {
                    key = a.Name.ToLowerInvariant() + "\\" + a.Exe;
                    a.Path = null; _dirtyApps = true;
                }
                else key = AppNames.KeyFor(a.Exe, a.Path);
                if (key != a.Exe) moves.Add(new KeyValuePair<string, string>(a.Exe, key));
            }
            foreach (var m in moves) RenameApp(m.Key, m.Value);
        }

        /// <summary>Move everything stored under one app key to another: usage, timeline, stats, limit, title rules, milestones.</summary>
        void RenameApp(string from, string to)
        {
            AppInfo a;
            if (_apps.TryGetValue(from, out a))
            {
                _apps.Remove(from);
                a.Exe = to;
                if (!_apps.ContainsKey(to)) _apps[to] = a;
                _dirtyApps = true;
            }
            foreach (var day in _days)
            {
                var moved = new List<KeyValuePair<RowKey, double>>();
                foreach (var kv in day.Value) if (kv.Key.Exe == from) moved.Add(kv);
                if (moved.Count == 0) continue;
                foreach (var kv in moved)
                {
                    day.Value.Remove(kv.Key);
                    var nk = new RowKey(kv.Key.Hour, to, kv.Key.Title, kv.Key.Cat);
                    double have;
                    day.Value.TryGetValue(nk, out have);
                    day.Value[nk] = have + kv.Value;
                }
                Changed(day.Key);
            }
            foreach (var day in _segments)
            {
                bool any = false;
                foreach (Segment s in day.Value) if (s.Exe == from) { s.Exe = to; any = true; }
                if (any) Changed(day.Key);
            }
            foreach (var day in _stats)
            {
                var moved = new List<KeyValuePair<string, double>>();
                foreach (var kv in day.Value)
                {
                    string[] parts = kv.Key.Split(Sep);
                    bool hit = false;
                    for (int i = 1; i < parts.Length; i++) if (parts[i] == from) { parts[i] = to; hit = true; }
                    if (hit) moved.Add(new KeyValuePair<string, double>(kv.Key, kv.Value));
                }
                if (moved.Count == 0) continue;
                foreach (var kv in moved)
                {
                    day.Value.Remove(kv.Key);
                    string[] parts = kv.Key.Split(Sep);
                    for (int i = 1; i < parts.Length; i++) if (parts[i] == from) parts[i] = to;
                    string nk = string.Join(Sep.ToString(), parts);
                    double have;
                    day.Value.TryGetValue(nk, out have);
                    day.Value[nk] = have + kv.Value;
                }
                Changed(day.Key);
            }
            foreach (string scope in LimitScope.Each)
            {
                Dictionary<string, double> lims = Scoped(scope);
                double limit;
                if (!lims.TryGetValue(from, out limit)) continue;
                lims.Remove(from);
                if (!lims.ContainsKey(to)) lims[to] = limit;
                _dirtyLimits = true;
            }
            foreach (TitleRule r in _rules)
                if (string.Equals(r.Exe, from, StringComparison.OrdinalIgnoreCase)) { r.Exe = to; _dirtyRules = true; }
            var ms = new List<string>(_milestones);
            foreach (string m in ms)
            {
                if (!m.StartsWith(from + "|", StringComparison.Ordinal)) continue;
                _milestones.Remove(m);
                _milestones.Add(to + m.Substring(from.Length));
                _dirtyMilestones = true;
            }
            _epoch++;
        }

        // ---------------------------------------------------------------- saving
        sealed class Job { public string Kind, Month, Path, Content; }

        static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void Save()
        {
            lock (_lock) { if (_readOnly) return; }   // newer data: never rewrite it
            lock (_saveLock)
            {
                var jobs = new List<Job>();
                lock (_lock)
                {
                    foreach (string month in _dirtyMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _days)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (var kv in day.Value)
                            {
                                sb.Append(day.Key).Append('\t').Append(kv.Key.Hour.ToString(Fmt.Inv)).Append('\t')
                                  .Append(Clean(kv.Key.Exe)).Append('\t').Append(Clean(kv.Key.Title)).Append('\t')
                                  .Append(kv.Value.ToString("0.###", Fmt.Inv));
                                if (kv.Key.Cat.Length > 0) sb.Append('\t').Append(Clean(kv.Key.Cat));
                                sb.Append('\n');
                            }
                        }
                        jobs.Add(new Job
                        {
                            Kind = "month", Month = month,
                            Path = Path.Combine(_dir, "usage-" + month + ".tsv"),
                            Content = sb.Length == 0 ? null : sb.ToString()
                        });
                    }
                    foreach (string month in _dirtySegMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _segments)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (Segment g in day.Value)
                                sb.Append(day.Key).Append('\t').Append(g.Start.ToString("0.#", Fmt.Inv)).Append('\t')
                                  .Append(g.End.ToString("0.#", Fmt.Inv)).Append('\t').Append(Clean(g.Exe))
                                  .Append(g.Cat != null ? "\t" + Clean(g.Cat) : "").Append('\n');
                        }
                        jobs.Add(new Job
                        {
                            Kind = "sessions", Month = month,
                            Path = Path.Combine(_dir, "sessions-" + month + ".tsv"),
                            Content = sb.Length == 0 ? null : sb.ToString()
                        });
                    }
                    foreach (string month in _dirtyStatMonths)
                    {
                        var sb = new StringBuilder();
                        foreach (var day in _stats)
                        {
                            if (!day.Key.StartsWith(month, StringComparison.Ordinal)) continue;
                            foreach (var kv in day.Value)
                                sb.Append(day.Key).Append('\t').Append(Clean(kv.Key)).Append('\t').Append(kv.Value.ToString("0.###", Fmt.Inv)).Append('\n');
                        }
                        jobs.Add(new Job { Kind = "stats", Month = month, Path = Path.Combine(_dir, "stats-" + month + ".tsv"), Content = sb.Length == 0 ? null : sb.ToString() });
                    }
                    if (_dirtyRules)
                    {
                        var sb = new StringBuilder();
                        foreach (TitleRule r in _rules) sb.Append(Clean(r.Contains)).Append('\t').Append(Clean(r.Exe)).Append('\t').Append(Clean(r.Category)).Append('\n');
                        jobs.Add(new Job { Kind = "rules", Path = Path.Combine(_dir, "rules.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyMilestones)
                    {
                        var sb = new StringBuilder();
                        foreach (string m in _milestones) sb.Append(Clean(m)).Append('\n');
                        jobs.Add(new Job { Kind = "milestones", Path = Path.Combine(_dir, "milestones.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyFocus)
                    {
                        var sb = new StringBuilder();
                        foreach (FocusRecord f in _focus)
                            sb.Append(f.Start.ToString("yyyy-MM-dd HH:mm:ss", Fmt.Inv)).Append('\t').Append(f.Minutes.ToString(Fmt.Inv)).Append('\t')
                              .Append(f.Focused.ToString("0", Fmt.Inv)).Append('\t').Append(f.Distracted.ToString("0", Fmt.Inv)).Append('\t')
                              .Append(f.Completed ? "1" : "0").Append('\n');
                        jobs.Add(new Job { Kind = "focus", Path = Path.Combine(_dir, "focus.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyLimits)
                    {
                        var sb = new StringBuilder();
                        foreach (string scope in LimitScope.Each)   // the every-day lines first, as every build wrote them
                            foreach (var kv in Scoped(scope))
                                sb.Append(Clean(kv.Key)).Append('\t').Append(kv.Value.ToString("0", Fmt.Inv))
                                  .Append(scope == LimitScope.All ? "" : "\t" + scope).Append('\n');
                        jobs.Add(new Job { Kind = "limits", Path = Path.Combine(_dir, "limits.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtyApps)
                    {
                        var sb = new StringBuilder();
                        foreach (var a in _apps.Values)
                            sb.Append(Clean(a.Exe)).Append('\t').Append(Clean(a.Path)).Append('\t').Append(Clean(a.Name)).Append('\t')
                              .Append(Clean(a.CustomName)).Append('\t').Append(a.Ignored ? "1" : "0").Append('\t')
                              .Append(Clean(a.Category)).Append('\n');
                        jobs.Add(new Job { Kind = "apps", Path = Path.Combine(_dir, "apps.tsv"), Content = sb.ToString() });
                    }
                    if (_dirtySettings)
                    {
                        jobs.Add(new Job
                        {
                            Kind = "settings", Path = Path.Combine(_dir, "settings.ini"),
                            Content = SettingsText(_settings, _extraSettings)
                        });
                    }
                    _dirtyMonths.Clear();
                    _dirtySegMonths.Clear();
                    _dirtyStatMonths.Clear();
                    _dirtyRules = _dirtyMilestones = _dirtyFocus = false;
                    _dirtyApps = false;
                    _dirtySettings = false;
                    _dirtyLimits = false;
                }

                foreach (var job in jobs)
                {
                    try
                    {
                        if (job.Content == null) { if (File.Exists(job.Path)) File.Delete(job.Path); }
                        else WriteAtomic(job.Path, job.Content);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("save failed: " + job.Path, ex);
                        lock (_lock)
                        {
                            if (job.Kind == "month") _dirtyMonths.Add(job.Month);
                            else if (job.Kind == "sessions") _dirtySegMonths.Add(job.Month);
                            else if (job.Kind == "stats") _dirtyStatMonths.Add(job.Month);
                            else if (job.Kind == "rules") _dirtyRules = true;
                            else if (job.Kind == "milestones") _dirtyMilestones = true;
                            else if (job.Kind == "focus") _dirtyFocus = true;
                            else if (job.Kind == "limits") _dirtyLimits = true;
                            else if (job.Kind == "apps") _dirtyApps = true;
                            else _dirtySettings = true;
                        }
                    }
                }
            }
        }

        /// <summary>A level-reward key as stored in settings.ini: short, lowercase letters and digits.</summary>
        static bool IsLookKey(string v)
        {
            if (v == null || v.Length > 24) return false;
            foreach (char c in v) if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9')) return false;
            return true;
        }

        static void WriteAtomic(string path, string content)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
