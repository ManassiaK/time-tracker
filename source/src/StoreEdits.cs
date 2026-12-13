using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>
    /// What an edit took away (or added), so <see cref="UsageStore.Undo"/> can put it back. Undo adds amounts back and
    /// re-inserts timeline pieces instead of restoring a copy of the day, so time tracked after the edit is kept.
    /// </summary>
    public sealed class UndoRecord
    {
        public string Text;   // what the Undo button says: "Undo: removed 10:05 AM - 10:40 AM"

        internal sealed class Amount { public string Day; public RowKey Key; public string Stat; public double Removed; }   // Stat null: a usage row
        internal readonly List<Amount> Amounts = new List<Amount>();
        internal readonly List<KeyValuePair<string, Segment>> Pieces = new List<KeyValuePair<string, Segment>>();   // timeline pieces removed

        public bool IsEmpty { get { return Amounts.Count == 0 && Pieces.Count == 0; } }

        internal void Usage(string day, RowKey key, double removed)
        {
            if (Math.Abs(removed) > 1e-9) Amounts.Add(new Amount { Day = day, Key = key, Removed = removed });
        }

        internal void StatAmount(string day, string key, double removed)
        {
            if (Math.Abs(removed) > 1e-9) Amounts.Add(new Amount { Day = day, Stat = key, Removed = removed });
        }

        internal void Piece(string day, Segment s)
        {
            Pieces.Add(new KeyValuePair<string, Segment>(day, new Segment { Exe = s.Exe, Cat = s.Cat, Start = s.Start, End = s.End }));
        }
    }

    /// <summary>Editing a day's data in place: cutting a stretch out of the timeline, shrinking usage and stats, and undo.</summary>
    public sealed partial class UsageStore
    {
        /// <summary>A day's timeline, stats or usage changed. A month whose titles are only in its file (StoreTitles.cs)
        /// isn't marked for its usage: whoever changes usage there calls WarmDay first, and then it no longer is one.</summary>
        void Changed(string day)
        {
            _merged.Remove(day);
            string m = day.Substring(0, 7);
            if (!_titlesOnDisk.ContainsKey(m)) _dirtyMonths.Add(m);
            _dirtySegMonths.Add(m); _dirtyStatMonths.Add(m);
        }

        /// <summary>Cut [from, to) (timeline seconds) out of a day's timeline. Returns the pieces cut out, also kept in rec.</summary>
        public List<Segment> CutTimeline(string day, double from, double to, UndoRecord rec)
        {
            var cut = new List<Segment>();
            if (to <= from) return cut;
            lock (_lock)
            {
                List<Segment> list;
                if (!_segments.TryGetValue(day, out list)) return cut;
                var kept = new List<Segment>();
                foreach (Segment s in list)
                {
                    double a = Math.Max(s.Start, from), b = Math.Min(s.End, to);
                    if (b <= a) { kept.Add(s); continue; }
                    var piece = new Segment { Exe = s.Exe, Cat = s.Cat, Start = a, End = b };
                    cut.Add(piece);
                    if (rec != null) rec.Piece(day, piece);
                    if (s.Start < a) kept.Add(new Segment { Exe = s.Exe, Cat = s.Cat, Start = s.Start, End = a });
                    if (b < s.End) kept.Add(new Segment { Exe = s.Exe, Cat = s.Cat, Start = b, End = s.End });
                }
                if (cut.Count == 0) return cut;
                _segments[day] = kept;
                Changed(day);
                BumpFrom(day);
            }
            return cut;
        }

        /// <summary>Take up to <paramref name="seconds"/> off an app's usage in one hour of a day (titles shrink in proportion).
        /// Returns what was taken.</summary>
        public double ShrinkUsage(string day, int hour, string exe, string cat, double seconds, UndoRecord rec)
        {
            if (seconds <= 0) return 0;
            cat = cat ?? "";
            lock (_lock)
            {
                Dictionary<RowKey, double> d;
                WarmDay(day);
                if (!_days.TryGetValue(day, out d)) return 0;
                var keys = new List<RowKey>();
                double total = 0;
                foreach (var kv in d) if (kv.Key.Hour == hour && kv.Key.Exe == exe && kv.Key.Cat == cat) { keys.Add(kv.Key); total += kv.Value; }
                if (total <= 0) return 0;
                double take = Math.Min(seconds, total), keep = (total - take) / total;
                foreach (RowKey k in keys)
                {
                    double old = d[k], now = old * keep;
                    if (rec != null) rec.Usage(day, k, old - now);
                    if (now < 0.001) d.Remove(k); else d[k] = now;
                }
                if (d.Count == 0) _days.Remove(day);
                Changed(day);
                BumpFrom(day);
                return take;
            }
        }

        /// <summary>Multiply each of a day's stats by keep(key) (0..1; 1 leaves it).</summary>
        public void ScaleStats(string day, Func<string, double> keep, UndoRecord rec)
        {
            lock (_lock)
            {
                Dictionary<string, double> d;
                if (!_stats.TryGetValue(day, out d)) return;
                bool any = false;
                foreach (string k in new List<string>(d.Keys))
                {
                    double f = Math.Max(0, Math.Min(1, keep(k)));
                    if (f >= 1) continue;
                    double old = d[k], now = old * f;
                    if (rec != null) rec.StatAmount(day, k, old - now);
                    if (now < 0.001) d.Remove(k); else d[k] = now;
                    any = true;
                }
                if (!any) return;
                Changed(day);
                BumpFrom(day);
            }
        }

        /// <summary>Put back what an edit took away (and take away what it added).</summary>
        public void Undo(UndoRecord rec)
        {
            if (rec == null || rec.IsEmpty) return;
            lock (_lock)
            {
                string first = null;
                foreach (UndoRecord.Amount a in rec.Amounts) if (a.Stat == null) WarmDay(a.Day);   // before anything changes
                foreach (UndoRecord.Amount a in rec.Amounts)
                {
                    if (a.Stat != null)
                    {
                        Dictionary<string, double> s;
                        if (!_stats.TryGetValue(a.Day, out s)) { s = new Dictionary<string, double>(StringComparer.Ordinal); _stats[a.Day] = s; }
                        double cur; s.TryGetValue(a.Stat, out cur);
                        if (cur + a.Removed < 0.001) s.Remove(a.Stat); else s[a.Stat] = cur + a.Removed;
                    }
                    else
                    {
                        Dictionary<RowKey, double> d;
                        if (!_days.TryGetValue(a.Day, out d)) { d = new Dictionary<RowKey, double>(); _days[a.Day] = d; }
                        double cur; d.TryGetValue(a.Key, out cur);
                        if (cur + a.Removed < 0.001) d.Remove(a.Key); else d[a.Key] = cur + a.Removed;
                        if (d.Count == 0) _days.Remove(a.Day);
                    }
                    Changed(a.Day);
                    if (first == null || string.CompareOrdinal(a.Day, first) < 0) first = a.Day;
                }
                var days = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in rec.Pieces)
                {
                    List<Segment> list;
                    if (!_segments.TryGetValue(p.Key, out list)) { list = new List<Segment>(); _segments[p.Key] = list; }
                    list.Add(new Segment { Exe = p.Value.Exe, Cat = p.Value.Cat, Start = p.Value.Start, End = p.Value.End });
                    days.Add(p.Key);
                }
                foreach (string day in days)
                {
                    _segments[day] = MergeSegments(_segments[day]);
                    Changed(day);
                    if (first == null || string.CompareOrdinal(day, first) < 0) first = day;
                }
                BumpFrom(first ?? "");
            }
        }

        /// <summary>Sorted by start, with touching pieces of the same app joined again (as the tracker would have written them).</summary>
        static List<Segment> MergeSegments(List<Segment> list)
        {
            list.Sort((a, b) => a.Start.CompareTo(b.Start));
            var result = new List<Segment>();
            foreach (Segment s in list)
            {
                Segment last = result.Count > 0 ? result[result.Count - 1] : null;
                if (last != null && last.Exe == s.Exe && last.Cat == s.Cat && s.Start - last.End <= 0.01) last.End = Math.Max(last.End, s.End);
                else result.Add(s);
            }
            return result;
        }
    }
}
