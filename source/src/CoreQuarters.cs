using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>
    /// Quarter-hour bars for a single day's chart. The usage is kept per hour; the timeline's segments say where in the
    /// hour an app was in front, so each hour's time is spread over its four quarters in the segments' proportions.
    /// The quarters add up to the hour buckets exactly (an edit that gave a day time without segments spreads evenly).
    /// </summary>
    public sealed partial class Service
    {
        public const int QuarterSeconds = 900;

        /// <summary>96 quarter buckets (keys "13:15", clock time, from the day-start hour) for a day with a timeline, else
        /// null: the chart keeps the hours. Ids and filters as in the hour buckets (apps, or categories, or one category).</summary>
        List<Bucket> QuarterBuckets(Summary sum, string day, bool byCategory, string onlyCategory, Dictionary<string, AppInfo> meta)
        {
            List<Segment> segs = _store.Segments(day);
            if (segs.Count == 0 || sum.Buckets.Count != 24) return null;
            int shift = DayStartHour;
            // seconds of each id in each quarter after the day start, from the segments (seconds since midnight)
            var inFront = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (Segment g in segs)
            {
                string id = g.Exe;
                if (byCategory || onlyCategory != null)
                {
                    string cat = Categories.KeyOf(string.IsNullOrEmpty(g.Cat) ? CategoryOf(meta, g.Exe) : g.Cat);
                    if (onlyCategory != null && !string.Equals(cat, onlyCategory, StringComparison.OrdinalIgnoreCase)) continue;
                    if (byCategory) id = cat;
                }
                double a = Math.Max(0, g.Start - shift * 3600.0), b = Math.Min(86400, g.End - shift * 3600.0);
                if (b <= a) continue;
                double[] q;
                if (!inFront.TryGetValue(id, out q)) { q = new double[96]; inFront[id] = q; }
                for (int i = (int)(a / QuarterSeconds); i < 96 && i * QuarterSeconds < b; i++)
                {
                    double s = Math.Max(a, i * QuarterSeconds), e = Math.Min(b, (i + 1) * QuarterSeconds);
                    if (e > s) q[i] += e - s;
                }
            }
            var quarters = new List<Bucket>(96);
            for (int h = 0; h < 24; h++)
            {
                Bucket hour = sum.Buckets[h];
                int clock = int.Parse(hour.Key, Fmt.Inv);
                var four = new Bucket[4];
                for (int k = 0; k < 4; k++) { four[k] = new Bucket { Key = clock.ToString(Fmt.Inv) + ":" + (k * 15).ToString("00", Fmt.Inv) }; quarters.Add(four[k]); }
                foreach (var kv in hour.Apps)
                {
                    double[] q;
                    double known = 0;
                    if (inFront.TryGetValue(kv.Key, out q)) for (int k = 0; k < 4; k++) known += q[h * 4 + k];
                    for (int k = 0; k < 4; k++)
                    {
                        double part = kv.Value * (known > 0 ? q[h * 4 + k] / known : 0.25);
                        if (part <= 0) continue;
                        double cur;
                        four[k].Apps.TryGetValue(kv.Key, out cur);
                        four[k].Apps[kv.Key] = cur + part;
                        four[k].Total += part;
                    }
                }
            }
            return quarters;
        }
    }
}
