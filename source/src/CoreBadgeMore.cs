using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // The round 3 and 4 badge counters (TrackMore, called at the end of Track in CoreBadgeCount.cs). Fields shared with
    // Track are declared in CoreBadgeCount.cs.
    internal sealed partial class GameRun
    {
        static readonly int[] NightHours = { 22, 23, 0, 1, 2, 3, 4, 5 }, EveningHours = { 19, 20, 21, 22, 23, 0, 1, 2, 3 };
        static readonly HashSet<string> SmashNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "asdf", "asdfg", "asdfgh", "asdfghjkl", "qwerty", "qwer", "test", "test1", "test2", "test3", "testing", "new", "new 1", "new 2",
            "new document", "new text document", "aaa", "aaaa", "jkl", "jkl;", "foo", "bar", "foobar", "temp", "tmp", "fdsa", "sdf", "sdfsdf", "hjkl", "xxx", "zzz"
        };

        /// <summary>The round 3 and 4 badges' counters (see docs/BADGE-IDEAS.md for where they came from).</summary>
        void TrackMore(DayFacts f, bool today, int dow)
        {
            DateTime d = f.Date;
            int wd = (dow + 6) % 7, ds = f.DayStartHour, md = d.Month * 100 + d.Day;
            bool used = f.Total >= 60, seen = f.Total >= 900;
            double other = f.Total - f.Work;

            // ---- rhythm and the calendar, over all time
            if (used)
            {
                int di = (d.Month - 1) * 31 + d.Day - 1;
                if (!_dates[di]) { _dates[di] = true; _dateCount++; }
                C["dates"] = _dateCount;
            }
            for (int h = 0; h < 24; h++)
            {
                if (f.Hours[h] < 60) continue;
                int cell = ((h < ds ? dow + 1 : dow) % 7) * 24 + h;   // hours before the day start fall on the next date
                if (!_weekGrid[cell]) { _weekGrid[cell] = true; _gridCount++; }
            }
            C["weekgrid"] = _gridCount;
            for (int m = 0; m < 1440; m++) if (f.Minutes[m] && !_minutes[m]) { _minutes[m] = true; _minuteCount++; }
            C["minutes"] = _minuteCount;
            double night = 0;
            foreach (int h in NightHours) night += f.Hours[h];
            If(night >= 6 * 3600, "nightshift");
            if (f.Night >= 900 && ++_weekNights == 5) Inc("dracula");
            If(f.Siesta, "siesta");
            If(f.PowerNap, "powernap");
            if (dow >= 1 && dow <= 5)   // weekdays only: weekends neither count nor break the run
            {
                if (f.FirstStart >= 0 && f.Total >= 1800)
                {
                    _habitRun = _prevStart >= 0 && Math.Abs(f.FirstStart - _prevStart) <= 900 ? _habitRun + 1 : 1;
                    Hi("habit", _habitRun);
                    _prevStart = f.FirstStart;
                }
                else if (!today) { _habitRun = 0; _prevStart = -1; }
            }
            double morningWork = 0, eveningWork = 0;
            for (int h = ds; h < 12; h++) morningWork += f.WorkHours[h];
            for (int h = 17; h < 24; h++) eveningWork += f.WorkHours[h];
            If(morningWork >= 1800 && eveningWork >= 1800 && f.WorkGapMax >= 3 * 3600, "splitshift");
            If(!today && f.Total >= 3 * 3600 && f.FirstStart >= 0 && f.Gaps5 == 0, "oneanddone");
            If(f.Breaks10 >= 9, "hitandrun");
            if (!today && dow >= 1 && dow <= 5 && f.Total >= 3600)
            {
                _bedRun = f.LastEnd >= 0 && f.LastEnd <= 22 * 3600 ? _bedRun + 1 : 0;
                Hi("earlybed", _bedRun);
            }
            If(!today && used && f.Total < 600, "speedrun");

            // this week (Monday to Sunday) and this year
            _weekTotals[wd] = f.Total; _weekWorks[wd] = f.Work;
            if (!today && dow == 5)
            {
                double lo = double.MaxValue, hi = 0;
                for (int i = 0; i < 5; i++) { lo = Math.Min(lo, _weekTotals[i]); hi = Math.Max(hi, _weekTotals[i]); }
                If(lo >= 3600 && hi - lo <= 1800, "metronome");
                If(_weekWorks[0] + _weekWorks[1] + _weekWorks[2] + _weekWorks[3] >= 32 * 3600 && f.Work < 300, "fourday");
            }
            if (!today && dow == 0)
            {
                int weekdays = 0;
                double week = 0;
                for (int i = 0; i < 7; i++) { week += _weekTotals[i]; if (i < 5 && _weekTotals[i] >= 3600) weekdays++; }
                If(weekdays >= 3 && _weekTotals[5] < 3600 && f.Total < 3600, "unplugged");
                DateTime mon = d.AddDays(-6);
                If((mon.Month == 7 || mon.Month == 8) && (d.Month == 7 || d.Month == 8) && week < 5 * 3600 && SinceFirst >= 30, "summerbreak");
            }
            if (d.Month == 10 && used)
            {
                if (d.Year != _octYear) { _octYear = d.Year; _octDays = 0; }
                if (++_octDays == 25) Inc("spooky");
            }
            if (d.Year != _hibYear) { _hibYear = d.Year; Array.Clear(_monthTotals, 0, 12); }
            _monthTotals[d.Month - 1] += f.Total;
            if (!today && md == 1231)
            {
                int top = 0, months = 0;
                for (int i = 0; i < 12; i++) { if (_monthTotals[i] > _monthTotals[top]) top = i; if (_monthTotals[i] >= 3600) months++; }
                If(months >= 6 && (top == 0 || top == 11), "hibernation");
            }

            // ---- balance
            if (!today)
            {
                if (f.Total >= 6 * 3600) _bigRun++;
                else { If(f.Total < 60 && _bigRun >= 5, "touchgrass"); _bigRun = 0; }
            }
            if (seen)
            {
                If(_lastUsed >= 0 && _dayIndex - _lastUsed >= 8, "welcomeback");
                _lastUsed = _dayIndex;
            }
            If(!today && f.Work >= 6 * 3600 && f.Kind("chat") < 60, "dnd");
            If(!today && f.Total >= 7200 && f.AppsUsed == 1, "onlychild");
            If(!today && used && f.HasLimits && f.HalfLimits, "underbudget");
            If(!today && f.CloseShave, "closeshave");
            If(!today && f.Work >= 3600 && f.Games >= 3600 && Math.Abs(f.Work - f.Games) <= 120, "thanos");
            If(!today && f.Work >= 3600 && other >= 1800 && Math.Abs(f.Work / other - 1.618) <= 0.01618, "golden");
            if (!today)
            {
                if (f.Total >= 3600)
                {
                    If(_gh1 >= 3600 && _gh2 >= 3600 && Math.Max(f.Total, Math.Max(_gh1, _gh2)) - Math.Min(f.Total, Math.Min(_gh1, _gh2)) <= 300, "groundhog");
                    _gh2 = _gh1; _gh1 = f.Total;
                }
                else _gh1 = _gh2 = -1;
                If(f.Total >= 3600 && Math.Abs(f.Total - Math.Round(f.Total / 3600) * 3600) <= 30, "bullseye");
            }

            // ---- apps and the web
            foreach (var kv in f.Apps)
            {
                if (kv.Value <= 0) continue;
                if (!_appFirst.ContainsKey(kv.Key)) { _appFirst[kv.Key] = _dayIndex; _newApps.Add(new KeyValuePair<int, string>(_dayIndex, kv.Key)); }
                int n; _appSeen.TryGetValue(kv.Key, out n); _appSeen[kv.Key] = n + 1;
                if (kv.Value >= 300 && kv.Key.Length > 0)
                {
                    char c = char.ToUpperInvariant(kv.Key[0]);
                    if (c >= 'A' && c <= 'Z') _apphabet |= 1 << (c - 'A');
                }
            }
            C["apphabet"] = Bits(_apphabet);
            while (_newAppsPos < _newApps.Count && _newApps[_newAppsPos].Key <= _dayIndex - 30)   // a month on: used that one day only?
            {
                string exe = _newApps[_newAppsPos++].Value;
                double secs; AppSecs.TryGetValue(exe, out secs);
                int n; _appSeen.TryGetValue(exe, out n);
                If(n == 1 && secs < 60, "onehit");
            }
            int firstDay;
            If(f.Total >= 7200 && f.TopApp != null && _dayIndex > 14 && _appFirst.TryGetValue(f.TopApp, out firstDay) && _dayIndex - firstDay <= 6, "instant");
            If(f.Kind("code") >= 3600 && f.Kind("terminal") >= 3600 && f.Kind("browser") >= 3600, "fullstack");
            If(f.App("winword.exe") >= 60 && f.App("excel.exe") >= 60 && f.App("powerpnt.exe") >= 60, "office");
            If(f.Kind("meet") >= 3 * 3600, "email");
            If(f.App("explorer.exe") >= 3600, "folder");
            If(f.TaskMgrOpens >= 3, "taskmgr");
            If(f.Kind("calc") > 0, "calckid");
            double so; f.SiteTime.TryGetValue("Stack Overflow", out so);
            If(so > 0, "so");
            If(f.Kind("shop") >= 3600, "shopper");
            If(f.Kind("weather") > 0, "weather");
            If(f.Kind("news") >= 60, "news");
            double evening = 0;
            foreach (int h in EveningHours) evening += f.EntHours[h];
            If(evening >= 7200, "movienight");
            foreach (string b in f.Browsers) _weekBrowsers.Add(b);
            if (!_weekWars && _weekBrowsers.Count >= 3) { _weekWars = true; Inc("browserwars"); }
            If(f.App("timetracker.exe") >= 30, "obsessed");
            If(f.App("timetracker.exe") >= 600, "watcher");
            If(f.Kind("settings") >= 1800, "settings");
            If(f.Lurk, "lurker");
            If(f.Editors >= 2, "editorwars");
            If(f.MaxSwitchHour >= 100, "squirrel");
            // window titles (Extract.TitleFlags) and document names
            If(f.Flag("404") > 0, "404");
            If(f.Flag("untitled") >= 3600, "untitled");
            Add("f.cat", f.Flag("cat")); Add("f.localhost", f.Flag("localhost")); Add("f.hung", f.Flag("hung"));
            If(f.Flag("error") > 0, "errors");
            If(f.Flag("conflict") > 0, "conflict");
            If(f.Flag("newtab") >= 600, "void");
            If(f.Flag("99plus") > 0, "avalanche");
            If(f.Flag("rick") > 0, "rick");
            bool finalDoc = false, copyDoc = false, smashDoc = false;
            foreach (string doc in f.DocTime.Keys)
            {
                string low = doc.ToLowerInvariant();
                int dot = low.LastIndexOf('.');
                string stem = dot > 0 ? low.Substring(0, dot) : low;
                int finals = 0;
                for (int i = stem.IndexOf("final", StringComparison.Ordinal); i >= 0; i = stem.IndexOf("final", i + 5, StringComparison.Ordinal)) finals++;
                if (finals >= 2 || finals == 1 && HasVersion(stem)) finalDoc = true;
                if (low.Contains("copy of copy of")) copyDoc = true;
                if (SmashNames.Contains(stem.Trim())) smashDoc = true;
            }
            If(finalDoc, "finalfinal"); If(copyDoc, "copyof"); If(smashDoc, "smash");

            // ---- games (playing is never bad news)
            double breakfastGames = 0;
            for (int h = ds; h < 8; h++) breakfastGames += f.GameHours[h];
            If(breakfastGames >= 600, "champions");
            If(f.LanParty, "lanparty");
            If(f.ShortGames >= 5, "quickmatch");
            if (!today)
            {
                if (f.Work >= 4 * 3600 && f.Work > f.Games) _workRun++;
                else { If(_workRun >= 5 && f.Games > f.Work && f.Games >= 3600, "plottwist"); _workRun = 0; }
            }

            // ---- keyboard and mouse
            Add("ctrl", f.Ctrl); Add("alt", f.Alt); Add("win", f.Win); Add("numpad", f.Numpad); Add("prtsc", f.PrintScreen);
            Add("oddkeys", f.OddKeys); Add("insert", f.Insert); Add("corner", f.CornerClicks);
            If(f.FKeys == 12, "fkeys");
            Hi("keykinds", f.KeyKinds);
            Hi("arrowsday", f.Arrows);
            Hi("clicksday", f.Clicks);
            Hi("commute", f.MouseMm / 1000);
            If(f.Keys > 9000, "over9000");
            bool perKey = f.KeyKinds >= 10;   // per-key counts were kept that day
            If(f.Clicks >= 200 && f.RightClicks >= f.Clicks * 0.25, "rightclick");
            if (!today)
            {
                If(f.Total >= 7200 && f.Keys < 100 && f.MouseMm > 0, "leanback");
                If(f.Total >= 7200 && f.Keys >= 1000 && f.MouseMm < 1000, "purist");
                If(perKey && f.Keys >= 2000 && f.Backspace > f.Keys * 0.1, "perfectionist");
                If(perKey && f.Keys >= 2000 && f.Backspace < f.Keys * 0.01, "noregrets");
                If(perKey && f.Keys >= 3000 && f.Enter < f.Keys / 500, "runon");
                If(f.Keys >= 1000 && f.Clicks >= 1000 && Math.Abs(f.Keys - f.Clicks) <= Math.Max(f.Keys, f.Clicks) * 0.01, "perfectbalance");
            }

            // ---- focus
            If(f.FocusEarly, "beforecoffee");
            If(f.FocusFlow, "flow");
            If(f.FocusMidnight, "midnightmonk");
            if (f.FocusDone > 0) { _focusRun++; Hi("focusstreak", _focusRun); }
            else if (!today && dow >= 1 && dow <= 5) _focusRun = 0;   // a weekend day without one doesn't break it
            if (dow == 6) _satFocus = f.FocusDone > 0;
            If(dow == 0 && _satFocus && f.FocusDone > 0, "weekendmonk");

            // ---- progress
            foreach (Quest q in Quests)
            {
                if (!q.Done) continue;
                _questKinds.Add(q.Id);
                if (q.Bonus) Inc("bonusq");
            }
            C["questkinds"] = _questKinds.Count;
            Hi("dayxp", Xp - _dayXpStart);

            // ---- special days
            If(md == 1022 && f.CapsLock > 0, "d.caps");
            If(md == 1111 && (f.At(11, 11) || f.At(23, 11)), "d.wish");
            If(md == 628 && f.At(18, 28), "d.tau");
            If(md == 1023 && (f.At(6, 2) || f.At(18, 2)), "d.mole");
            If(seen && md == 1021, "d.bttf");
            If(seen && md == 919, "d.pirate");
            If(seen && md == 1221, "d.shortest");
            If(seen && md == 401, "d.april");
            If(!today && (md == 320 || md == 922 || md == 923) && f.Work >= 1800 && other >= 1800 && Math.Abs(f.Work - other) <= 900, "d.equinox");
            If(seen && d.Month == 7 && dow == 5 && d.Day + 7 > 31, "d.sysadmin");
            If(dow == 2 && d.Day >= 8 && d.Day <= 14 && f.Kind("settings") > 0, "d.patch");
            If(dow == 2 && d.Month == 10 && d.Day >= 8 && d.Day <= 14 && f.Work >= 3600, "d.ada");
            If(seen && d == Game.LunarNewYear(d.Year), "d.lunar");
            If(seen && d == Game.Easter(d.Year), "d.easter");
            If(seen && Game.ClocksChange(d), "d.dst");
            if (d.Year == Game.EpochUtc.Year && d.Month == 1)
            {
                DateTime eday; int emin;
                Game.EpochMoment(ds, out eday, out emin);
                If(d == eday && f.Minutes[emin], "d.epoch");
            }
            TrackSpicy(f);   // CoreSpicy.cs
        }

        /// <summary>"v2", "v3.1", "(2)", "_3": a version number in a document name.</summary>
        static bool HasVersion(string s)
        {
            for (int i = 0; i + 1 < s.Length; i++)
            {
                if (s[i] == 'v' && char.IsDigit(s[i + 1]) && (i == 0 || !char.IsLetter(s[i - 1]))) return true;
                if ((s[i] == '(' || s[i] == '_' || s[i] == ' ' || s[i] == '-') && char.IsDigit(s[i + 1])) return true;
            }
            return false;
        }
    }
}
