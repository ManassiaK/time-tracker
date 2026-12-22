using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>
    /// Removing a stretch of time from a day, and undoing the last edit (a removed stretch, a deleted app, a changed total).
    /// The undo is kept in memory only, for the rest of the session; a new edit replaces it.
    /// </summary>
    public sealed partial class Service
    {
        UndoRecord _undo;
        // or, for a change to how apps are counted (a category, stop / resume tracking): what puts it back, and its text
        Action _undoPut;
        string _undoPutText;

        /// <summary>What the Undo button says ("Undo: removed 10:05 AM - 10:40 AM"), or null when there's nothing to undo.</summary>
        public string UndoText { get { return _undoPut != null ? _undoPutText : _undo == null ? null : _undo.Text; } }

        /// <summary>Goes up with each edit that can be undone (the window shows the offer for a while after it changes).</summary>
        public int UndoSerial { get; private set; }

        /// <summary>Put back what the last edit took away. Time tracked since then is kept.</summary>
        public void Undo()
        {
            Action put = _undoPut;
            UndoRecord rec = _undo;
            _undoPut = null; _undoPutText = null;
            _undo = null;
            if (put != null) { put(); return; }
            if (rec == null) return;
            _tracker.Commit();
            _store.Undo(rec);
            _store.Save();
        }

        /// <summary>All the data was replaced or deleted: an undo from before it would add to data it doesn't belong to.</summary>
        void DropUndo() { _undo = null; _undoPut = null; _undoPutText = null; }

        void Keep(UndoRecord rec, string text)
        {
            rec.Text = text;
            if (rec.IsEmpty) return;   // an edit that changed nothing keeps the last undo
            _undo = rec;
            _undoPut = null; _undoPutText = null;
            UndoSerial++;
        }

        /// <summary>Offer to undo a change to how apps are counted: <paramref name="put"/> restores what was there.</summary>
        void KeepPut(string text, Action put)
        {
            _undoPut = put;
            _undoPutText = text;
            _undo = null;
            UndoSerial++;
        }

        /// <summary>"Chrome" for one app, "3 apps" for several.</summary>
        string AppsText(List<string> exes)
        {
            return exes.Count == 1 ? NameOf(exes[0]) : exes.Count + " apps";
        }

        void NotReadOnly()
        {
            if (_store.ReadOnly) throw new UserException("This data was written by a newer version, so it can't be changed here.");
        }

        /// <summary>
        /// Remove [from, to) (timeline seconds: since midnight at the start of the logical day, past 24h after midnight) from a
        /// day: the timeline, the app times of those hours, and the stats that went with them (sites, documents, projects, title flags in
        /// proportion to each app's time; other screens, calls and sound in proportion to the day's). PC-on time and input are
        /// kept. Returns the seconds removed.
        /// </summary>
        public double RemoveTime(string day, double from, double to)
        {
            NotReadOnly();
            day = Fmt.Iso(Fmt.ParseDay(day));
            if (to - from < 1) return 0;
            _tracker.Commit();

            var exeTotals = new Dictionary<string, double>(StringComparer.Ordinal);
            double dayTotal = 0;
            foreach (UsageRow r in _store.Rows(day, day))
            {
                double cur; exeTotals.TryGetValue(r.Exe, out cur);
                exeTotals[r.Exe] = cur + r.Seconds;
                dayTotal += r.Seconds;
            }

            var rec = new UndoRecord();
            List<Segment> cut = _store.CutTimeline(day, from, to, rec);

            // what each piece is worth per clock hour, app and category, as the tracker credited it
            var byHour = new Dictionary<string, double>(StringComparer.Ordinal);
            var keys = new Dictionary<string, object[]>(StringComparer.Ordinal);
            foreach (Segment s in cut)
                for (double t = s.Start; t < s.End; )
                {
                    double next = Math.Min(s.End, (Math.Floor(t / 3600) + 1) * 3600);
                    int hour = (int)Math.Floor(t / 3600) % 24;
                    string k = hour.ToString(Fmt.Inv) + UsageStore.Sep + s.Exe + UsageStore.Sep + (s.Cat ?? "");
                    double cur; byHour.TryGetValue(k, out cur);
                    byHour[k] = cur + (next - t);
                    keys[k] = new object[] { hour, s.Exe, s.Cat ?? "" };
                    t = next;
                }

            var removedByExe = new Dictionary<string, double>(StringComparer.Ordinal);
            double removed = 0;
            foreach (var kv in byHour)
            {
                object[] p = keys[kv.Key];
                double took = _store.ShrinkUsage(day, (int)p[0], (string)p[1], (string)p[2], kv.Value, rec);
                double cur; removedByExe.TryGetValue((string)p[1], out cur);
                removedByExe[(string)p[1]] = cur + took;
                removed += took;
            }

            double dayKeep = dayTotal > 0 ? 1 - removed / dayTotal : 1;
            string site = StatKeys.Prefix(StatKeys.Site), doc = StatKeys.Prefix(StatKeys.Doc), flag = StatKeys.Prefix(StatKeys.TitleFlag), prj = StatKeys.Prefix(StatKeys.Project);
            string scr = StatKeys.Prefix(StatKeys.Screen), call = StatKeys.Prefix(StatKeys.Call), aud = StatKeys.Prefix(StatKeys.Sound);
            _store.ScaleStats(day, delegate(string key)
            {
                if (key.StartsWith(site, StringComparison.Ordinal) || key.StartsWith(doc, StringComparison.Ordinal) || key.StartsWith(flag, StringComparison.Ordinal) || key.StartsWith(prj, StringComparison.Ordinal))
                {
                    string[] parts = key.Split(UsageStore.Sep);
                    double gone, total;
                    if (parts.Length < 2 || !removedByExe.TryGetValue(parts[1], out gone) || !exeTotals.TryGetValue(parts[1], out total) || total <= 0) return 1;
                    return 1 - gone / total;
                }
                if (key.StartsWith(scr, StringComparison.Ordinal) || key.StartsWith(call, StringComparison.Ordinal) || key.StartsWith(aud, StringComparison.Ordinal))
                    return dayKeep;
                return 1;
            }, rec);

            CultureInfo cul = CultureInfo.CurrentCulture;
            DateTime d = Fmt.ParseDay(day);
            Keep(rec, "Removed " + d.AddSeconds(from).ToString("h:mm tt", cul) + " \u2013 " + d.AddSeconds(to).ToString("h:mm tt", cul));
            _store.Save();
            return removed;
        }
    }
}
