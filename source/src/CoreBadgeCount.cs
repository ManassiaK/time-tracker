using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>The badge half of GameRun: counters updated once per replayed day (rounds 1 and 2; rounds 3 and 4 are in
    /// CoreBadgeMore.cs). The other half, with Apply and the XP, is in CoreGame.cs; the badge table in CoreBadges.cs.</summary>
    internal sealed partial class GameRun
    {
        public Dictionary<string, double> C = new Dictionary<string, double>(StringComparer.Ordinal);   // counters by id
        public int AppsMinute, AppsHour, GamesPlayed;
        public HashSet<string> SiteSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> DocDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> _appDays = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, double> _gameSecs = new Dictionary<string, double>(StringComparer.Ordinal);
        Dictionary<string, int> _gameLast = new Dictionary<string, int>(StringComparer.Ordinal);   // game -> day index last played
        double[] _workWindow = new double[28];
        int _workPos, _dayIndex, _hourMask, _seasonMask, _yearMonths, _year;
        public GameEnv Env;            // set on today's run only
        public DateTime FirstDay;      // first replayed day (DateTime.MinValue = none)
        public double SinceFirst;      // days since the first tracked day

        // weeks run Monday to Sunday; months are calendar months
        string _week, _month;
        double _weekWork, _monthWork, _satWork, _prevWeekWork = -1;
        int _weekDays, _weekQuests, _weekdayQuests, _monthQuests, _trendRun, _ffRun;
        bool _weekFroze, _week40, _month80;
        long _weekXpStart;

        // yesterday, for the day-to-day badges
        double _prevWork = -1, _prevLastEnd = -1; long _prevMinutes = -1; string _prevTop;
        int _betterRun, _legendRun; bool _lostBig;
        double _bestWork, _bestTotal, _bestStretch, _bestFocus;

        // round 3 and 4: the calendar over all time, runs of days, apps' first days, this week and this year
        public DateTime LastDate;      // the day applied last
        public int SectionsTouched, SectionsDone, GoldPlus, SecretsFound;   // for the badges about badges
        int[] _secEarned = new int[Game.Sections.Length];
        bool[] _dates = new bool[12 * 31], _weekGrid = new bool[7 * 24], _minutes = new bool[1440];
        int _dateCount, _gridCount, _minuteCount, _apphabet;
        double _prevStart = -1, _gh1 = -1, _gh2 = -1;
        int _habitRun, _bedRun, _bigRun, _workRun, _focusRun, _lastUsed = -1, _lastOn = -1;
        Dictionary<string, int> _appFirst = new Dictionary<string, int>(StringComparer.Ordinal), _appSeen = new Dictionary<string, int>(StringComparer.Ordinal);
        List<KeyValuePair<int, string>> _newApps = new List<KeyValuePair<int, string>>();   // (first day index, exe), oldest first
        int _newAppsPos;
        HashSet<string> _questKinds = new HashSet<string>(StringComparer.Ordinal), _weekBrowsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double[] _weekTotals = new double[7], _weekWorks = new double[7], _monthTotals = new double[12];   // Monday first
        DateTime _weekStart;
        int _weekNights, _octYear, _octDays, _hibYear, _nyYear;
        bool _satFocus, _weekWars, _nyJan;
        double _nyBest;
        long _dayXpStart;

        public double Get(string id) { double v; C.TryGetValue(id, out v); return v; }
        void Inc(string id) { C[id] = Get(id) + 1; }
        void Add(string id, double v) { if (v != 0) C[id] = Get(id) + v; }
        void Hi(string id, double v) { if (v > Get(id)) C[id] = v; }
        void If(bool cond, string id) { if (cond) Inc(id); }

        void CloneBadgeState(GameRun c)
        {
            c.C = new Dictionary<string, double>(C, StringComparer.Ordinal);
            c.SiteSet = new HashSet<string>(SiteSet, StringComparer.OrdinalIgnoreCase);
            c.SpicySet = new HashSet<string>(SpicySet, StringComparer.OrdinalIgnoreCase);
            c.DocDays = new Dictionary<string, int>(DocDays, StringComparer.OrdinalIgnoreCase);
            c._appDays = new Dictionary<string, int>(_appDays, StringComparer.Ordinal);
            c._gameSecs = new Dictionary<string, double>(_gameSecs, StringComparer.Ordinal);
            c._gameLast = new Dictionary<string, int>(_gameLast, StringComparer.Ordinal);
            c._workWindow = (double[])_workWindow.Clone();
            c._secEarned = (int[])_secEarned.Clone();
            c._dates = (bool[])_dates.Clone(); c._weekGrid = (bool[])_weekGrid.Clone(); c._minutes = (bool[])_minutes.Clone();
            c._appFirst = new Dictionary<string, int>(_appFirst, StringComparer.Ordinal);
            c._appSeen = new Dictionary<string, int>(_appSeen, StringComparer.Ordinal);
            c._newApps = new List<KeyValuePair<int, string>>(_newApps);
            c._questKinds = new HashSet<string>(_questKinds, StringComparer.Ordinal);
            c._weekBrowsers = new HashSet<string>(_weekBrowsers, StringComparer.OrdinalIgnoreCase);
            c._weekTotals = (double[])_weekTotals.Clone(); c._weekWorks = (double[])_weekWorks.Clone(); c._monthTotals = (double[])_monthTotals.Clone();
        }

        static int Bits(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }

        /// <summary>Start of a day: close the week or month that just ended.</summary>
        void BeginDay(DayFacts f)
        {
            DateTime d = f.Date;
            string week = Fmt.Iso(d.AddDays(-(((int)d.DayOfWeek + 6) % 7)));
            if (week != _week)
            {
                if (_week != null)
                {
                    if (_prevWeekWork >= 0 && _weekWork >= 3600 && _weekWork > _prevWeekWork) _trendRun++; else _trendRun = 0;
                    Hi("uptrend", _trendRun);
                    if (_weekQuests >= 4) _ffRun++; else _ffRun = 0;
                    Hi("fourbyfour", _ffRun);
                    _prevWeekWork = _weekWork;
                    // New Year, New Me: a year's weeks are judged once the next year's first week is over
                    if (_weekStart.Year != _nyYear)
                    {
                        If(_nyYear > 0 && _nyJan && _nyBest >= 10 * 3600 && FirstDay <= new DateTime(_nyYear, 1, 7), "newyearme");
                        _nyYear = _weekStart.Year; _nyBest = 0; _nyJan = false;
                    }
                    if (_weekWork > _nyBest) { _nyBest = _weekWork; _nyJan = _weekStart.Month == 1; }
                }
                _week = week; _weekWork = 0; _satWork = 0; _weekDays = _weekQuests = _weekdayQuests = 0;
                _weekFroze = _week40 = false; _weekXpStart = Xp;
                _weekStart = d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
                Array.Clear(_weekTotals, 0, 7); Array.Clear(_weekWorks, 0, 7); _weekBrowsers.Clear();
                _weekNights = 0; _satFocus = _weekWars = false;
            }
            string month = f.Day.Length >= 7 ? f.Day.Substring(0, 7) : f.Day;
            if (month != _month) { _month = month; _monthWork = 0; _monthQuests = 0; _month80 = false; }
            if (FirstDay != DateTime.MinValue) SinceFirst = Math.Max(0, (d - FirstDay).TotalDays);
            _dayXpStart = Xp;
        }

        /// <summary>The day's badge counters. Things that can still change before the day ends (a total that
        /// matches yesterday's, staying within limits, being done before 11 PM) wait until it's over.</summary>
        void Track(DayFacts f, bool today, int done, int runBefore, bool froze)
        {
            DateTime d = f.Date;
            int dow = (int)d.DayOfWeek;   // 0 = Sunday
            bool used = f.Total >= 60, quest = done > 0, seen = f.Total >= 900;
            _dayIndex++;

            // time
            Hi("bigday", f.Total);
            If(f.Total >= 14 * 3600, "yolo");
            If(f.FirstStretch >= 3600, "settle");
            If(f.QuickWork, "quickdraw");
            _weekWork += f.Work; _monthWork += f.Work;
            if (!_week40 && _weekWork >= 40 * 3600) { _week40 = true; Inc("workweek"); }
            if (!_month80 && _monthWork >= 80 * 3600) { _month80 = true; Inc("monthly"); }

            // rhythm
            If(f.FirstHour >= 4 && f.FirstHour < 7, "lark");
            If(f.Hours[7] >= 300, "breakfast");
            bool allDay = true;
            for (int h = 9; h < 17; h++) if (f.Hours[h] < 300) allDay = false;
            If(allDay, "ninefive");
            If(f.LunchBreak, "lunch");
            If(f.Breaks10 >= 5, "breather");
            If(f.WorkHours[20] + f.WorkHours[21] + f.WorkHours[22] + f.WorkHours[23] >= 900, "afterhours");
            If(f.WorkHours[0] + f.WorkHours[1] + f.WorkHours[2] + f.WorkHours[3] >= 600, "midnight");
            If(f.Hours[3] >= 60, "witching");
            If(!today && f.Total >= 3600 && f.LastHour >= 4 && f.LastHour < 23, "cleanfinish");
            for (int h = 0; h < 24; h++) if (f.Hours[h] >= 60) _hourMask |= 1 << h;
            C["roundclock"] = Bits(_hourMask);
            int ds = f.DayStartHour;
            If(_prevLastEnd >= (24 + ds) * 3600.0 - 120 && f.FirstStart >= 0 && f.FirstStart <= ds * 3600.0 + 120, "daycross");
            _prevLastEnd = f.LastEnd;
            If(f.At333, "t333");

            // calendar
            If(dow == 1 && f.Work >= 3600, "monday");
            If(dow == 3 && f.Work >= 7200, "humpday");
            If(dow == 5 && quest, "tgif");
            If(dow == 0 && f.Games >= 3600, "sundayfun");
            if (dow == 6) _satWork = f.Work;
            If(dow == 0 && _satWork >= 900 && f.Work >= 900, "weekendwork");
            if (used) _weekDays++;
            if (quest) { _weekQuests++; _monthQuests++; if (dow >= 1 && dow <= 5) _weekdayQuests++; }
            if (froze) _weekFroze = true;
            If(dow == 0 && _weekDays == 7, "fullweek");
            If(dow == 0 && _weekQuests == 7 && !_weekFroze, "perfectweek");
            If(dow == 5 && _weekdayQuests == 5, "weekdays");
            If(d.Day == DateTime.DaysInMonth(d.Year, d.Month) && _monthQuests == d.Day, "perfectmonth");
            if (used)
            {
                if (d.Year != _year) { _year = d.Year; _yearMonths = 0; }
                _yearMonths |= 1 << (d.Month - 1);
                Hi("months", Bits(_yearMonths));
                _seasonMask |= 1 << (d.Month % 12 / 3);   // Dec-Feb, Mar-May, Jun-Aug, Sep-Nov
                C["seasons"] = Bits(_seasonMask);
            }

            // balance
            If(f.Work >= 3600 && f.Games >= 3600, "workplay");
            int big = 0, any = 0;
            foreach (var kv in f.Cats) if (kv.Value >= 1800) big++;
            foreach (string cat in new[] { "Work", "Games", "Browsing", "Social", "Entertainment", "System", "Other" })
            {
                double v;
                if (f.Cats.TryGetValue(cat, out v) && v >= 60) any++;
            }
            If(big >= 4, "renaissance");
            If(any == 7, "rainbow");
            If(f.Total >= 7200 && f.TopShare >= 0.8, "specialist");
            if (f.Total >= 3600)
            {
                _legendRun = f.TopApp != null && f.TopApp == _prevTop ? _legendRun + 1 : 1;
                Hi("legend", _legendRun);
                _prevTop = f.TopApp;
            }
            else if (!today) { _legendRun = 0; _prevTop = null; }
            if (f.Work >= 1800 && _prevWork >= 0 && f.Work > _prevWork) { _betterRun++; Hi("better", _betterRun); }
            else if (!today) _betterRun = 0;
            _prevWork = f.Work;
            double sum = 0; int n = 0;
            foreach (double w in _workWindow) if (w > 0) { sum += w; n++; }
            If(n >= 5 && f.Work >= 7200 && f.Work >= 2 * (sum / n), "double");
            _workWindow[_workPos] = f.Work; _workPos = (_workPos + 1) % _workWindow.Length;
            If(!today && used && f.HasLimits && f.WithinLimits, "limits");
            long minutes = (long)(f.Total / 60);
            if (!today)
            {
                If(minutes >= 60 && minutes == _prevMinutes, "clockwork");
                if (minutes >= 60 && minutes < 24 * 60)
                {
                    string s = (minutes / 60).ToString() + (minutes % 60).ToString("00");
                    char[] rev = s.ToCharArray(); Array.Reverse(rev);
                    If(s == new string(rev), "palindrome");
                }
                If(d.Month == 4 && d.Day == 22 && f.Total > 0 && f.Total < 7200, "d.earth");
                If(f.Keys == 1337, "leet");
            }
            _prevMinutes = minutes;

            // personal bests (from two weeks in, so the first days aren't all records)
            if (Days >= 14)
            {
                If(_bestWork > 0 && f.Work > _bestWork, "pb");
                If(_bestTotal > 0 && f.Total > _bestTotal, "pb");
                If(_bestStretch > 0 && f.Longest > _bestStretch, "pb");
                If(_bestFocus > 0 && f.FocusLongest > _bestFocus, "pb");
            }
            _bestWork = Math.Max(_bestWork, f.Work); _bestTotal = Math.Max(_bestTotal, f.Total);
            _bestStretch = Math.Max(_bestStretch, f.Longest); _bestFocus = Math.Max(_bestFocus, f.FocusLongest);

            // apps and the web
            foreach (var kv in f.Apps)
            {
                if (kv.Value < 300) continue;
                int days; _appDays.TryGetValue(kv.Key, out days);
                _appDays[kv.Key] = ++days;
                Hi("loyal", days);
            }
            Hi("juggler", f.Switches);
            foreach (string s in f.SiteNames) SiteSet.Add(s);
            If(f.Sites >= 20, "tabs");
            If(f.Wiki >= 3600, "rabbithole");
            foreach (string doc in f.DocNames)
            {
                int days; DocDays.TryGetValue(doc, out days);
                DocDays[doc] = ++days;
                Hi("oldfaithful", days);
            }
            foreach (var kv in f.Kinds) Add("k." + kv.Key, kv.Value);
            foreach (var kv in f.Cats) Add("c." + kv.Key.ToLowerInvariant(), kv.Value);

            // games
            int games = 0;
            foreach (var kv in f.GameApps)
            {
                double before; _gameSecs.TryGetValue(kv.Key, out before);
                _gameSecs[kv.Key] = before + kv.Value;
                if (before < 1800 && before + kv.Value >= 1800) GamesPlayed++;
                if (kv.Value >= 300) games++;
                if (kv.Value < 900) continue;
                int last;
                bool had = _gameLast.TryGetValue(kv.Key, out last);
                If(had && _dayIndex - last >= 30, "comeback");
                If(had && _dayIndex - last >= 365, "backlog");
                _gameLast[kv.Key] = _dayIndex;
            }
            If(games >= 3, "variety");
            double evening = 0;
            foreach (int h in new[] { 18, 19, 20, 21, 22, 23, 0, 1, 2, 3 }) evening += f.GameHours[h];
            If(evening >= 3 * 3600, "raid");
            If((dow == 0 || dow == 6) && f.Games >= 7200, "weekendgame");
            If(f.LongestGame >= 4 * 3600, "onemore");
            If(f.GameHours[12] >= 600, "lunchgame");

            // keyboard and mouse
            Add("clicks", f.Clicks); Add("rclicks", f.RightClicks); Add("mclicks", f.MiddleClicks);
            Add("scroll", f.Scroll); Add("mm", f.MouseMm);
            Add("space", f.Space); Add("enter", f.Enter); Add("tab", f.Tab); Add("shift", f.Shift);
            Add("backspace", f.Backspace); Add("f5", f.F5); Add("esc", f.Esc);
            Hi("kbwarrior", f.Keys);
            If(f.Letters == 26, "alphabet");

            // focus
            Hi("deepdiver", f.FocusLongest);
            Hi("pomodoro", f.FocusDone);
            Add("grove", f.FocusMinutes * 60);
            Add("laser", f.FocusFlawless);

            // progress
            int mainCount = 0, mainDone = 0;   // the bonus quest (level 30+) isn't needed for a clean sweep
            foreach (Quest q in Quests) if (!q.Bonus) { mainCount++; if (q.Done) mainDone++; }
            If(mainCount > 0 && mainDone == mainCount, "sweep");
            bool workDone = false, playDone = false, habitDone = false;   // a day each, whatever the place (the 2026-12 book has two habits)
            foreach (Quest q in Quests)
                if (!q.Bonus && q.Done) { if (q.Kind == "work") workDone = true; else if (q.Kind == "play") playDone = true; else if (q.Kind == "habit") habitDone = true; }
            If(workDone, "workq");
            If(playDone, "playq");
            If(habitDone, "habitq");
            if (Run == 0 && runBefore >= 7) _lostBig = true;
            if (_lostBig && Run == 3 && runBefore == 2) { Inc("comebackkid"); _lostBig = false; }
            if (used)   // back after 3+ days with the PC off, and the paused streak goes on
            {
                If(quest && runBefore > 0 && _lastOn >= 0 && _dayIndex - _lastOn >= 4, "leftoff");
                _lastOn = _dayIndex;
            }
            Add("idleon", f.IdleOn);
            If(f.BackSound >= 4 * 3600, "soundtrack");
            If(dow == 2 && f.LunchBreak, "tacotuesday");
            If(!today && dow == 4 && f.Total >= 3600 && f.LastHour >= 4 && f.LastHour < 18, "fridayeve");
            double entMorning = 0;
            for (int h = 4; h < 12; h++) entMorning += f.EntHours[h];
            If(dow == 6 && entMorning >= 1800, "cartoons");
            If(d.Month == 8 && d.Day == 8 && f.Flag("cat") >= 60, "d.cat");
            If(d.Month == 11 && dow == 5 && d.Day >= 23 && d.Day <= 29 && f.Kind("shop") >= 600, "d.blackfriday");
            Add("side.scr", f.OtherScreen); Add("side.call", f.Calls); Add("side.aud", f.BackSound);
            Hi("freezes", Freezes);
            Hi("olympian", Xp - _weekXpStart);

            // special days
            int md = d.Month * 100 + d.Day;
            If(seen && md == 101, "d.newyear");
            If(seen && md == 229, "d.leap");
            If(md == 314 && f.AtPi, "d.pi");
            If(seen && md == 504, "d.starwars");
            If(seen && md == 525, "d.towel");
            If(seen && md == 621, "d.solstice");
            If(d.DayOfYear == 256 && f.Work >= 3600, "d.prog");
            If(seen && dow == 5 && d.Day == 13, "d.friday13");
            If(md == 1031 && f.Hours[22] + f.Hours[23] + f.Hours[0] + f.Hours[1] + f.Hours[2] + f.Hours[3] >= 300, "d.halloween");
            If(seen && md == 1225, "d.christmas");

            TrackMore(f, today, dow);
        }

        /// <summary>A badge was just earned: the counts behind Grand Slam, Section Sweep, Gold Rush and Secret Agent.</summary>
        void Counted(Game.Family fam, int index)
        {
            if (fam.Hidden != null) return;
            int s = Array.IndexOf(Game.Sections, fam.Section);
            if (s >= 0)
            {
                if (_secEarned[s]++ == 0) SectionsTouched++;
                if (_secEarned[s] == Game.SectionSize[s]) SectionsDone++;
            }
            if (!fam.Special && fam.TierOf(index) >= 3) GoldPlus++;
            if (fam.Secret) SecretsFound++;
        }
    }
}
