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
                    int n;
                    if (k == "idle_minutes" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 240)
                        _settings.IdleMinutes = n;
                    else if (k == "track_titles")
                        _settings.TrackTitles = v == "1";
                    else if (k == "recap_week" && Fmt.TryParseDay(v, out _ignoredDay))
                        _settings.RecapWeek = v;
                    else if (k == "last_backup" && Fmt.TryParseDay(v, out _ignoredDay))
                        _settings.LastBackup = v;
                    else if (k == "backup_copy" && v.Length < 400) _settings.BackupCopy = v;
                    else if (k == "day_start_hour" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 6)
                        _settings.DayStartHour = n;
                    else if (k == "media_active") _settings.MediaActive = v == "1";
                    else if (k == "track_sites") _settings.TrackSites = v == "1";
                    else if (k == "track_docs") _settings.TrackDocs = v == "1";
                    else if (k == "input_stats") _settings.InputStats = v == "1";
                    else if (k == "summary_hour" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= -1 && n <= 23)
                        _settings.SummaryHour = n;
                    else if (k == "last_summary" && Fmt.TryParseDay(v, out _ignoredDay)) _settings.LastSummaryDay = v;
                    else if (k == "milestones_seeded") _settings.MilestonesSeeded = v == "1";
                    else if (k == "year_review_shown" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n)) _settings.YearReviewShown = n;
                    else if (k == "ui_scale" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 50 && n <= 300) _settings.UiScale = n;
                    else if (k == "night_start" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= -1 && n <= 23) _settings.NightStart = n;
                    else if (k == "night_end" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0 && n <= 23) _settings.NightEnd = n;
                    else if (k == "chart_folded") _settings.ChartFolded = v == "1";
                    else if (k == "window" && v.Length < 80) _settings.WindowPlacement = v;
                    else if (k == "view" && v.Length < 40) _settings.LastView = v;
                    else if (k == "progress_size" && v.Length < 24) _settings.ProgressSize = v;
                    else if (k == "game_level" && int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n >= 0) _settings.GameLevel = n;
                    else if (k == "celebrate") _settings.Celebrate = v == "1";
                    else if (k == "game_color" && IsLookKey(v)) _settings.GameColor = v;
                    else if (k == "game_confetti" && IsLookKey(v)) _settings.GameConfetti = v;
                    else if (k == "game_frame" && IsLookKey(v)) _settings.GameFrame = v;
                    else if (k == "game_title" && IsLookKey(v)) _settings.GameTitle = v;
                    else if (k == "data_version") { if (int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n > DataVersion) _readOnly = true; }
                    else if (!KnownSettings.Contains(k) && _extraSettings.Count < 500) _extraSettings.Add(Clean(k) + "=" + Clean(v));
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
                    if (double.TryParse(p[1], NumberStyles.Float, Fmt.Inv, out secs) && secs > 0 && secs <= 86400) _limits[p[0]] = secs;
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
                        foreach (var kv in _limits) sb.Append(Clean(kv.Key)).Append('\t').Append(kv.Value.ToString("0", Fmt.Inv)).Append('\n');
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

        static string SettingsText(Settings s, List<string> extra)
        {
            Func<bool, string> b = v => v ? "1" : "0";
            var sb = new StringBuilder();
            sb.Append("data_version=").Append(DataVersion.ToString(Fmt.Inv)).Append('\n');
            sb.Append("idle_minutes=").Append(s.IdleMinutes.ToString(Fmt.Inv)).Append('\n');
            sb.Append("track_titles=").Append(b(s.TrackTitles)).Append('\n');
            if (s.RecapWeek != null) sb.Append("recap_week=").Append(s.RecapWeek).Append('\n');
            if (s.LastBackup != null) sb.Append("last_backup=").Append(s.LastBackup).Append('\n');
            if (!string.IsNullOrEmpty(s.BackupCopy)) sb.Append("backup_copy=").Append(Clean(s.BackupCopy)).Append('\n');
            sb.Append("day_start_hour=").Append(s.DayStartHour.ToString(Fmt.Inv)).Append('\n');
            sb.Append("media_active=").Append(b(s.MediaActive)).Append('\n');
            sb.Append("track_sites=").Append(b(s.TrackSites)).Append('\n');
            sb.Append("track_docs=").Append(b(s.TrackDocs)).Append('\n');
            sb.Append("input_stats=").Append(b(s.InputStats)).Append('\n');
            sb.Append("summary_hour=").Append(s.SummaryHour.ToString(Fmt.Inv)).Append('\n');
            if (s.LastSummaryDay != null) sb.Append("last_summary=").Append(s.LastSummaryDay).Append('\n');
            sb.Append("milestones_seeded=").Append(b(s.MilestonesSeeded)).Append('\n');
            if (s.YearReviewShown > 0) sb.Append("year_review_shown=").Append(s.YearReviewShown.ToString(Fmt.Inv)).Append('\n');
            sb.Append("ui_scale=").Append(s.UiScale.ToString(Fmt.Inv)).Append('\n');
            sb.Append("night_start=").Append(s.NightStart.ToString(Fmt.Inv)).Append('\n');
            sb.Append("night_end=").Append(s.NightEnd.ToString(Fmt.Inv)).Append('\n');
            sb.Append("chart_folded=").Append(s.ChartFolded ? "1" : "0").Append('\n');
            if (!string.IsNullOrEmpty(s.WindowPlacement)) sb.Append("window=").Append(Clean(s.WindowPlacement)).Append('\n');
            if (!string.IsNullOrEmpty(s.LastView)) sb.Append("view=").Append(Clean(s.LastView)).Append('\n');
            if (!string.IsNullOrEmpty(s.ProgressSize)) sb.Append("progress_size=").Append(Clean(s.ProgressSize)).Append('\n');
            if (s.GameLevel > 0) sb.Append("game_level=").Append(s.GameLevel.ToString(Fmt.Inv)).Append('\n');
            sb.Append("celebrate=").Append(b(s.Celebrate)).Append('\n');
            if (IsLookKey(s.GameColor) && s.GameColor.Length > 0) sb.Append("game_color=").Append(s.GameColor).Append('\n');
            if (IsLookKey(s.GameConfetti) && s.GameConfetti.Length > 0) sb.Append("game_confetti=").Append(s.GameConfetti).Append('\n');
            if (IsLookKey(s.GameFrame) && s.GameFrame.Length > 0) sb.Append("game_frame=").Append(s.GameFrame).Append('\n');
            if (IsLookKey(s.GameTitle) && s.GameTitle.Length > 0) sb.Append("game_title=").Append(s.GameTitle).Append('\n');
            foreach (string line in extra) sb.Append(line).Append('\n');   // from a newer build: kept, not understood
            return sb.ToString();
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
