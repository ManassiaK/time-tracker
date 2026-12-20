using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TimeTracker
{
    // The summary for other apps (Settings > Data): summary.tsv in the data folder, the time per day of every game, app,
    // project and website, rewritten about three times a day while the setting is on. A program of your own reads it
    // (the Side Quests hobby log adds your games and projects from it); nothing is sent anywhere. Off by default.
    //
    // The file, UTF-8 and tab-separated, one row per day and thing, days oldest first:
    //   # TimeTracker summary	v1	written=2026-12-19T16:00:00	today=2026-12-19	day_start=4
    //   day	kind	key	name	category	seconds
    //   2026-12-18	game	eldenring.exe	ELDEN RING	Games	5400
    //   2026-12-18	app	code.exe	Visual Studio Code	Work	7200
    //   2026-12-18	project	code.exe	TimeTracker	Work	3600
    //   2026-12-18	site	chrome.exe	YouTube	Browsing	1200
    // kind: game (the Games page's games: the Games category, launchers left out), app (any other app), project (an
    // editor's workspace or a file's folder, StatKeys.Project), site (a website, StatKeys.Site). key: the app's key (the
    // browser or editor for a site or project), name: what the app shows for it, category: the time's category (a title
    // rule's, or the app's). Days are logical days (day_start). Less than a minute in a day is left out; ignored apps too.
    public sealed partial class Service
    {
        public const string ShareFileName = "summary.tsv";
        public static readonly TimeSpan ShareEvery = TimeSpan.FromHours(8);   // three times a day
        const double ShareMinSeconds = 60;

        readonly object _shareGate = new object();
        DateTime _shareWritten = DateTime.MinValue;   // when this run last wrote the file (MinValue: not yet)

        public bool ShareSummary { get { return _store.GetSettings().ShareSummary; } }
        public string ShareFilePath { get { return Path.Combine(_store.Dir, ShareFileName); } }

        /// <summary>Turns the summary file on (written at the next chores tick) or off (the file is removed).</summary>
        public void SetShareSummary(bool on)
        {
            _store.EditSettings(s => s.ShareSummary = on);
            _store.Save();
            lock (_shareGate) _shareWritten = DateTime.MinValue;
            if (!on)
            {
                try { if (File.Exists(ShareFilePath)) File.Delete(ShareFilePath); }
                catch (Exception ex) { Log.Error("summary file not removed", ex); }
            }
        }

        /// <summary>Whether the summary file should be written now: the setting is on, and the file is missing or is at
        /// least <see cref="ShareEvery"/> old (a restart doesn't write it again sooner).</summary>
        public bool ShareDue(DateTime now)
        {
            if (!ShareSummary) return false;
            DateTime last;
            lock (_shareGate) last = _shareWritten;
            if (last == DateTime.MinValue)
            {
                try { if (File.Exists(ShareFilePath)) last = File.GetLastWriteTime(ShareFilePath); }
                catch (Exception) { last = DateTime.MinValue; }
            }
            return last == DateTime.MinValue || now - last >= ShareEvery || now < last;
        }

        /// <summary>Writes the summary file (atomically) and notes the time. Safe on a worker thread.</summary>
        public void WriteShareFile(DateTime now)
        {
            try
            {
                string text = ShareText(now);
                lock (_shareGate)
                {
                    if (!ShareSummary) return;   // switched off while the text was being made
                    UsageStore.WriteAtomic(ShareFilePath, text);
                    _shareWritten = now;
                }
            }
            catch
            {
                // the reading app may have the file open: try again in ten minutes, not at every chores tick
                lock (_shareGate) _shareWritten = now - ShareEvery + TimeSpan.FromMinutes(10);
                throw;
            }
        }

        sealed class ShareRow { public string Day, Kind, Key, Name, Category; public double Seconds; }

        /// <summary>The summary file's text (see the top of this file).</summary>
        public string ShareText(DateTime now)
        {
            _tracker.Commit();
            var meta = _store.GetApps();
            var rows = new Dictionary<string, ShareRow>(StringComparer.Ordinal);
            var cats = new Dictionary<string, string>(StringComparer.Ordinal);   // exe + Sep + rule category -> category
            Action<string, string, string, string, double> add = (day, kind, key, cat, secs) =>
            {
                string id = day + Sep + kind + Sep + key + Sep + cat;
                ShareRow r;
                if (!rows.TryGetValue(id, out r)) { r = new ShareRow { Day = day, Kind = kind, Key = key, Category = cat }; rows[id] = r; }
                r.Seconds += secs;
            };
            Func<string, bool> ignored = exe => { AppInfo a; return meta.TryGetValue(exe, out a) && a.Ignored; };

            foreach (UsageRow u in _store.Rows(null, null, false))   // in the background: nothing kept
            {
                if (ignored(u.Exe)) continue;
                string ck = u.Cat == null ? u.Exe : u.Exe + Sep + u.Cat, cat;
                if (!cats.TryGetValue(ck, out cat)) { cat = RowCategory(meta, u); cats[ck] = cat; }
                string kind = cat == "Games" && !Launchers.Contains(u.Exe) ? "game" : "app";
                add(u.Day, kind, u.Exe, cat, u.Seconds);
            }
            foreach (string kind in new[] { StatKeys.Project, StatKeys.Site })
                foreach (var e in _store.StatsByDay(null, null, StatKeys.Prefix(kind)))
                {
                    string[] p = e.Value.Key.Split(Sep);
                    if (p.Length < 3 || p[2].Length == 0 || ignored(p[1])) continue;
                    // the name goes into the key so two sites in one browser stay two rows
                    add(e.Key, kind == StatKeys.Project ? "project" : "site", p[1] + Sep + p[2], CategoryOf(meta, p[1]), e.Value.Value);
                }

            var list = new List<ShareRow>();
            foreach (ShareRow r in rows.Values)
            {
                if (r.Seconds < ShareMinSeconds) continue;
                int cut = r.Key.IndexOf(Sep);
                if (cut >= 0) { r.Name = r.Key.Substring(cut + 1); r.Key = r.Key.Substring(0, cut); }
                else r.Name = AppName(meta, r.Key);
                list.Add(r);
            }
            string[] kinds = { "game", "app", "project", "site" };
            list.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(a.Day, b.Day);
                if (c == 0) c = Array.IndexOf(kinds, a.Kind).CompareTo(Array.IndexOf(kinds, b.Kind));
                if (c == 0) c = b.Seconds.CompareTo(a.Seconds);
                if (c == 0) c = string.CompareOrdinal(a.Key + Sep + a.Name, b.Key + Sep + b.Name);
                return c;
            });

            var sb = new StringBuilder();
            sb.Append("# TimeTracker summary\tv1\twritten=").Append(now.ToString("yyyy-MM-ddTHH:mm:ss", Fmt.Inv))
              .Append("\ttoday=").Append(Fmt.Iso(_today().Date)).Append("\tday_start=").Append(DayStartHour.ToString(Fmt.Inv)).Append('\n');
            sb.Append("day\tkind\tkey\tname\tcategory\tseconds\n");
            foreach (ShareRow r in list)
                sb.Append(r.Day).Append('\t').Append(r.Kind).Append('\t').Append(ShareCell(r.Key)).Append('\t').Append(ShareCell(r.Name)).Append('\t')
                  .Append(ShareCell(r.Category)).Append('\t').Append(Math.Round(r.Seconds).ToString("0", Fmt.Inv)).Append('\n');
            return sb.ToString();
        }

        static string ShareCell(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }
    }
}
