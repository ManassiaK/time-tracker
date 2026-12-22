using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TimeTracker
{
    public sealed partial class Service
    {
        /// <summary>Total per day in a range (days with no use are left out).</summary>
        public SortedDictionary<string, double> DayTotals(string start, string end)
        {
            _tracker.Commit();
            var d = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (UsageRow r in _store.Rows(start, end)) { double c; d.TryGetValue(r.Day, out c); d[r.Day] = c + r.Seconds; }
            return d;
        }

        /// <summary>Total per clock hour (0-23) in a range.</summary>
        public double[] HourTotals(string start, string end)
        {
            var h = new double[24];
            foreach (UsageRow r in _store.Rows(start, end)) h[r.Hour] += r.Seconds;
            return h;
        }

        public Segment LongestSession(string start, string end, out string day, out string name)
        {
            Segment s = _store.LongestSegment(start, end, out day);
            name = s == null ? null : AppName(_store.GetApps(), s.Exe);
            return s;
        }
    }

    /// <summary>Printable HTML reports: a period report and a "year in review". Self-contained, no internet needed.</summary>
    public static class Report
    {
        const string Ink = "#1c1c1c", Muted = "#6b6b70", Line = "#e6e6e9", Accent = "#257de0";

        static string H(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        static string N(double v) { return Math.Round(v).ToString("#,0", CultureInfo.CurrentCulture); }

        static string Page(string title, string body)
        {
            return "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>" + H(title) + "</title><style>" +
                "body{font-family:'Segoe UI',system-ui,sans-serif;color:" + Ink + ";background:#fff;margin:0;padding:40px;}" +
                ".wrap{max-width:820px;margin:0 auto;}h1{font-size:26px;margin:0 0 4px}h2{font-size:17px;margin:34px 0 10px}" +
                ".sub{color:" + Muted + ";margin:0 0 24px}.stats{display:flex;gap:28px;flex-wrap:wrap;margin:8px 0 6px}" +
                ".stat .k{color:" + Muted + ";font-size:13px}.stat .v{font-size:24px;font-weight:700;margin-top:2px}.stat .s{color:" + Muted + ";font-size:12px}" +
                "table{width:100%;border-collapse:collapse;font-size:14px}td,th{padding:7px 6px;border-bottom:1px solid " + Line + ";text-align:left}" +
                "th{color:" + Muted + ";font-weight:600;font-size:12px}td.r,th.r{text-align:right;white-space:nowrap}" +
                ".bar{height:7px;border-radius:4px;background:" + Accent + "}.track{background:" + Line + ";border-radius:4px;width:90px}" +
                ".muted{color:" + Muted + "}.foot{color:" + Muted + ";font-size:12px;margin-top:40px}" +
                "svg text{font-family:'Segoe UI',system-ui,sans-serif;font-size:11px;fill:" + Muted + "}" +
                ".grid{display:grid;grid-template-columns:1fr 1fr;gap:28px}@media(max-width:700px){.grid{grid-template-columns:1fr}}" +
                "@media print{body{padding:0}h2{break-after:avoid}table,svg{break-inside:avoid}}" +
                "</style></head><body><div class=\"wrap\">" + body +
                "<p class=\"foot\">Made by Time Tracker on " + H(DateTime.Now.ToString("f", CultureInfo.CurrentCulture)) +
                ". Use your browser's Print to save it as a PDF.</p></div></body></html>";
        }

        static string Stat(string k, string v, string sub)
        {
            return "<div class=\"stat\"><div class=\"k\">" + H(k) + "</div><div class=\"v\">" + H(v) + "</div>" +
                   (string.IsNullOrEmpty(sub) ? "" : "<div class=\"s\">" + H(sub) + "</div>") + "</div>";
        }

        /// <summary>Simple bar chart (one series, so no legend; the heading names it). Values in seconds.</summary>
        static string Bars(List<KeyValuePair<string, double>> data, int labelEvery)
        {
            if (data.Count == 0) return "<p class=\"muted\">No data.</p>";
            double max = 0;
            foreach (var kv in data) max = Math.Max(max, kv.Value);
            double unit; List<double> ticks; double top; bool hours;
            Fmt.NiceTicks(max, out unit, out ticks, out top, out hours);
            int W = 820, H0 = 200, ml = 40, mb = 22, mt = 6;
            double pw = W - ml - 4, ph = H0 - mb - mt, band = pw / data.Count, bw = Math.Max(2, Math.Min(band * 0.7, 36));
            var sb = new StringBuilder("<svg viewBox=\"0 0 " + W + " " + H0 + "\" width=\"100%\" role=\"img\">");
            foreach (double t in ticks)
            {
                double y = mt + ph - t / top * ph;
                sb.AppendFormat(CultureInfo.InvariantCulture, "<line x1=\"{0}\" x2=\"{1}\" y1=\"{2:0.#}\" y2=\"{2:0.#}\" stroke=\"{3}\"/>", ml, W - 4, y, Line);
                sb.AppendFormat(CultureInfo.InvariantCulture, "<text x=\"{0}\" y=\"{1:0.#}\" text-anchor=\"end\">{2}</text>", ml - 6, y + 4, Fmt.TickLabel(t, hours));
            }
            for (int i = 0; i < data.Count; i++)
            {
                double v = data[i].Value / unit, x = ml + band * i + (band - bw) / 2, h = v / top * ph;
                if (h > 0.4)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "<rect x=\"{0:0.#}\" y=\"{1:0.#}\" width=\"{2:0.#}\" height=\"{3:0.#}\" rx=\"2\" fill=\"{4}\"><title>{5}: {6}</title></rect>",
                        x, mt + ph - h, bw, h, Accent, H(data[i].Key), Fmt.Dur(data[i].Value));
                if (i % labelEvery == 0)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "<text x=\"{0:0.#}\" y=\"{1}\" text-anchor=\"middle\">{2}</text>", ml + band * i + band / 2, H0 - 6, H(data[i].Key));
            }
            return sb.Append("</svg>").ToString();
        }

        static string Table(string col1, string col2, List<NameTime> rows, int max, bool countsNotTime, string detailHeader)
        {
            if (rows.Count == 0) return "<p class=\"muted\">Nothing recorded.</p>";
            double top = rows[0].Seconds > 0 ? rows[0].Seconds : 1;
            var sb = new StringBuilder("<table><tr><th>" + H(col1) + "</th>" + (detailHeader != null ? "<th>" + H(detailHeader) + "</th>" : "") +
                                       "<th></th><th class=\"r\">" + H(col2) + "</th></tr>");
            for (int i = 0; i < rows.Count && i < max; i++)
            {
                NameTime r = rows[i];
                sb.Append("<tr><td>" + H(r.Name) + "</td>" + (detailHeader != null ? "<td class=\"muted\">" + H(r.Detail) + "</td>" : ""));
                sb.AppendFormat(CultureInfo.InvariantCulture, "<td><div class=\"track\"><div class=\"bar\" style=\"width:{0:0}%\"></div></div></td>", Math.Max(3, 100 * r.Seconds / top));
                sb.Append("<td class=\"r\">" + (countsNotTime ? N(r.Seconds) : Fmt.Dur(r.Seconds)) + "</td></tr>");
            }
            return sb.Append("</table>").ToString();
        }

        static List<NameTime> AppsAsRows(Summary s)
        {
            var l = new List<NameTime>();
            foreach (AppTotal a in s.Apps) l.Add(new NameTime { Name = a.Name, Seconds = a.Seconds });
            return l;
        }

        static string Distance(double mm)
        {
            if (RegionInfo.CurrentRegion.IsMetric) return mm >= 1e6 ? (mm / 1e6).ToString("0.0", CultureInfo.CurrentCulture) + " km" : N(mm / 1000) + " m";
            double ft = mm / 304.8;
            return ft >= 5280 ? (ft / 5280).ToString("0.0", CultureInfo.CurrentCulture) + " miles" : N(ft) + " ft";
        }

        static string InputSection(InputSummary inp)
        {
            if (inp.Keys + inp.Clicks + inp.DistanceMm <= 0) return "";
            return "<h2>Keyboard &amp; mouse</h2><div class=\"stats\">" + Stat("Keys pressed", N(inp.Keys), null) + Stat("Clicks", N(inp.Clicks), null) +
                   Stat("Scrolls", N(inp.Scrolls), null) + Stat("Mouse travelled", Distance(inp.DistanceMm), null) + "</div>";
        }

        // ------------------------------------------------------------------ period report
        /// <summary>The printable report. <paramref name="recap"/> is what the Reports page shows: the comparison is then the
        /// page's, so the two never disagree; without one it is the same number of days just before.</summary>
        public static string Period(Service svc, string start, string end, string title, Recap recap = null)
        {
            DateTime s = Fmt.ParseDay(start), e = Fmt.ParseDay(end);
            Summary sum = svc.GetSummary(start, end);
            Summary cats = svc.GetSummary(start, end, true);
            Comparison cmp = recap != null ? null : svc.GetComparison(start, end, DateTime.Now);
            var body = new StringBuilder();
            body.Append("<h1>" + H(title) + "</h1><p class=\"sub\">" + H(Fmt.DayLabel(s, true) + " – " + Fmt.DayLabel(e, true)) + "</p>");
            string cmpText = recap != null ? Fmt.Delta(recap.Total, recap.PrevTotal, recap.PrevLabel) : cmp != null ? Fmt.Delta(cmp.Current, cmp.Previous, cmp.Label) : null;
            if (string.IsNullOrEmpty(cmpText)) cmpText = null;
            body.Append("<div class=\"stats\">" + Stat("Total", Fmt.Dur(sum.Total), cmpText) + Stat("Daily average", Fmt.Dur(recap != null ? recap.DailyAvg : sum.DailyAvg), null) +
                        Stat("Most used", sum.Apps.Count > 0 ? sum.Apps[0].Name : "—", null) + Stat("Apps", sum.Apps.Count.ToString(CultureInfo.CurrentCulture), null) + "</div>");

            var days = svc.DayTotals(start, end);
            var series = new List<KeyValuePair<string, double>>();
            for (DateTime d = s; d <= e; d = d.AddDays(1)) { double v; days.TryGetValue(Fmt.Iso(d), out v); series.Add(new KeyValuePair<string, double>(Fmt.ShortDay(d), v)); }
            body.Append("<h2>Time per day</h2>" + Bars(series, Math.Max(1, series.Count / 10)));

            body.Append("<div class=\"grid\"><div><h2>Top apps</h2>" + Table("App", "Time", AppsAsRows(sum), 15, false, null) + "</div>");
            body.Append("<div><h2>Categories</h2>" + Table("Category", "Time", AppsAsRows(cats), 10, false, null) + "</div></div>");
            List<NameTime> sites = svc.GetSites(start, end), docs = svc.GetDocuments(start, end);
            if (sites.Count + docs.Count > 0)
                body.Append("<div class=\"grid\"><div><h2>Top websites</h2>" + Table("Site", "Time", sites, 10, false, null) + "</div><div><h2>Top documents</h2>" +
                            Table("Document", "Time", docs, 10, false, null) + "</div></div>");
            var limits = svc.GetLimitStatuses(e);
            if (limits.Count > 0 && e == svc.Today)
            {
                body.Append("<h2>Today's limits</h2><table><tr><th>Limit for</th><th class=\"r\">Used</th><th class=\"r\">Limit</th></tr>");
                foreach (LimitStatus l in limits)
                    body.Append("<tr><td>" + H(l.Name) + "</td><td class=\"r\">" + Fmt.Dur(l.UsedSeconds) + (l.Over ? " (reached)" : "") + "</td><td class=\"r\">" + Fmt.Dur(l.LimitSeconds) + "</td></tr>");
                body.Append("</table>");
            }
            body.Append(InputSection(svc.GetInput(start, end)));
            return Page(title, body.ToString());
        }

        // ------------------------------------------------------------------ year in review
        public static string Year(Service svc, int year)
        {
            string start = year.ToString("0000", CultureInfo.InvariantCulture) + "-01-01", end = year.ToString("0000", CultureInfo.InvariantCulture) + "-12-31";
            if (string.CompareOrdinal(end, Fmt.Iso(svc.Today)) > 0) end = Fmt.Iso(svc.Today);
            Summary sum = svc.GetSummary(start, end);
            var body = new StringBuilder("<h1>Your " + year + " in review</h1>");
            if (sum.Total < 60) return Page("Your " + year + " in review", body + "<p class=\"sub\">Nothing was recorded in " + year + ".</p>");
            Summary cats = svc.GetSummary(start, end, true);
            var days = svc.DayTotals(start, end);
            body.Append("<p class=\"sub\">" + H(Fmt.DayLabel(Fmt.ParseDay(sum.Start), false) + " – " + Fmt.DayLabel(Fmt.ParseDay(end), false)) + "</p>");

            string busiest = null; double bv = 0;
            foreach (var kv in days) if (kv.Value > bv) { bv = kv.Value; busiest = kv.Key; }
            body.Append("<div class=\"stats\">" + Stat("Time on your PC", Fmt.Dur(sum.Total), N(sum.Total / 3600) + " hours") +
                        Stat("Days used", days.Count.ToString(CultureInfo.CurrentCulture), "avg " + Fmt.Dur(sum.Total / Math.Max(1, days.Count)) + " a day") +
                        Stat("Top app", sum.Apps.Count > 0 ? sum.Apps[0].Name : "—", sum.Apps.Count > 0 ? Fmt.Dur(sum.Apps[0].Seconds) : null) +
                        Stat("Top category", cats.Apps.Count > 0 ? cats.Apps[0].Name : "—", cats.Apps.Count > 0 ? Fmt.Dur(cats.Apps[0].Seconds) : null) + "</div>");

            // months
            var months = new List<KeyValuePair<string, double>>();
            for (int m = 1; m <= 12; m++)
            {
                double v = 0;
                string pre = year.ToString("0000", CultureInfo.InvariantCulture) + "-" + m.ToString("00", CultureInfo.InvariantCulture);
                foreach (var kv in days) if (kv.Key.StartsWith(pre, StringComparison.Ordinal)) v += kv.Value;
                months.Add(new KeyValuePair<string, double>(CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(m), v));
            }
            body.Append("<h2>Time per month</h2>" + Bars(months, 1));

            body.Append("<div class=\"grid\"><div><h2>Top 5 apps</h2>" + Table("App", "Time", AppsAsRows(sum), 5, false, null) + "</div>");
            var games = new List<NameTime>();
            var meta = svc.Store.GetApps();
            foreach (AppTotal a in sum.Apps)
                if (Service.CategoryOf(meta, a.Exe) == "Games" && !a.Exe.StartsWith("steam", StringComparison.OrdinalIgnoreCase)) games.Add(new NameTime { Name = a.Name, Seconds = a.Seconds });
            body.Append("<div><h2>Top 5 games</h2>" + Table("Game", "Time", games, 5, false, null) + "</div></div>");
            body.Append("<div class=\"grid\"><div><h2>Top 5 websites</h2>" + Table("Site", "Time", svc.GetSites(start, end), 5, false, null) + "</div>");
            body.Append("<div><h2>Categories</h2>" + Table("Category", "Time", AppsAsRows(cats), 7, false, null) + "</div></div>");

            // highlights
            body.Append("<h2>Highlights</h2><table>");
            if (busiest != null) body.Append("<tr><td>Busiest day</td><td class=\"r\">" + H(Fmt.DayLabel(Fmt.ParseDay(busiest), false)) + " · " + Fmt.Dur(bv) + "</td></tr>");
            string ld, ln;
            Segment longest = svc.LongestSession(start, end, out ld, out ln);
            if (longest != null) body.Append("<tr><td>Longest session</td><td class=\"r\">" + H(ln) + " · " + Fmt.Dur(longest.Length) + " on " + H(Fmt.ShortDay(Fmt.ParseDay(ld))) + "</td></tr>");
            double[] hours = svc.HourTotals(start, end);
            int peak = 0;
            for (int h = 1; h < 24; h++) if (hours[h] > hours[peak]) peak = h;
            body.Append("<tr><td>Favourite hour</td><td class=\"r\">" + Fmt.HourLabel(peak, false) + "</td></tr>");
            double night = hours[0] + hours[1] + hours[2] + hours[3];
            body.Append("<tr><td>Night owl time (midnight – 4 AM)</td><td class=\"r\">" + Fmt.Dur(night) + "</td></tr>");
            var weekday = new double[7];
            foreach (var kv in days) weekday[(int)Fmt.ParseDay(kv.Key).DayOfWeek] += kv.Value;
            int wd = 0;
            for (int i = 1; i < 7; i++) if (weekday[i] > weekday[wd]) wd = i;
            body.Append("<tr><td>Busiest weekday</td><td class=\"r\">" + H(CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)wd)) + "</td></tr>");
            body.Append("</table>");

            var hourly = new List<KeyValuePair<string, double>>();
            for (int h = 0; h < 24; h++) hourly.Add(new KeyValuePair<string, double>(Fmt.HourLabel(h, true), hours[h]));
            body.Append("<h2>When you use your PC (all year, by hour)</h2>" + Bars(hourly, 2));
            body.Append(InputSection(svc.GetInput(start, end)));
            return Page("Your " + year + " in review", body.ToString());
        }
    }
}
