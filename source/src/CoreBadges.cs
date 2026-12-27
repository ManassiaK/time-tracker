using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // The badge families and the counters behind them. Like the rest of the game, every badge is worked out again by
    // replaying your history (GameRun.Apply, one day at a time), so past days count and edits re-score.
    //
    // Adding a family: one F(...) row below, with a metric. Most metrics read a counter (R.Get("id")) that Track()
    // updates once a day; give it an icon from GamePaint.GlyphChar.

    public static partial class Game
    {
        internal sealed class Family
        {
            public string Id, Name, Glyph, Section;
            public bool IsTime;                 // tiers are seconds (shown as hours)
            public double[] Tiers;
            public Func<double, string> Describe;
            public Func<GameRun, double> Metric;
            public bool Special;                // a one-off: one tier, drawn in the "special" colour, 50 XP
            public bool Secret;                 // shown as "???" until earned
            public bool Env;                    // about your setup (renamed an app...), checked on today only
            public bool Input;                  // needs key / mouse counting
            public bool Meta;                   // about other badges (Grand Slam...): checked after the rest each day
            public Func<GameRun, bool> Hidden;  // true = can't be earned here (no clock changes, a date gone by): not listed unless earned
            public string[] Decoy;              // a prank: name, glyph and text shown until it's earned
            public bool Spicy;                  // about spicy content: hidden until you have some (Spice)
            public Func<GameRun, bool> Retired; // true = what it counts is gone (Work quests): not listed unless earned, but counted like any other
            /// <summary>The tier number for colours and XP: 1 bronze ... 5 diamond, 6 master, 7 legend, or SpecialTier for a one-off.</summary>
            public int TierOf(int index) { return Special ? SpecialTier : index + 1; }
        }

        public static readonly string[] Sections =
            { "Time", "Rhythm", "Calendar", "Balance", "Apps & web", "Games", "Keyboard & mouse", "Focus", "Progress", "Special days", "Secret", "Setup" };

        static Family F(string section, string id, string name, string glyph, double[] tiers, Func<double, string> describe, Func<GameRun, double> metric)
        {
            return new Family { Section = section, Id = id, Name = name, Glyph = glyph, Tiers = tiers, Describe = describe, Metric = metric };
        }
        static Family T(string section, string id, string name, string glyph, double[] tiers, Func<double, string> describe, Func<GameRun, double> metric)
        {
            Family f = F(section, id, name, glyph, tiers, describe, metric);
            f.IsTime = true;
            return f;
        }
        /// <summary>A one-off badge: earned when the metric reaches 1 (or the given target).</summary>
        static Family One(string section, string id, string name, string glyph, string text, Func<GameRun, double> metric, double target = 1)
        {
            Family f = F(section, id, name, glyph, C(target), t => text, metric);
            f.Special = true;
            return f;
        }
        static Family Secret(Family f) { f.Secret = true; return f; }
        static Family Input(Family f) { f.Input = true; return f; }
        static Family Env(Family f) { f.Env = true; return f; }
        static Family AboutBadges(Family f) { f.Meta = true; return f; }
        static Family HideWhen(Family f, Func<GameRun, bool> hidden) { f.Hidden = hidden; return f; }
        static Family RetireWhen(Family f, Func<GameRun, bool> retired) { f.Retired = retired; return f; }
        static Family Prank(Family f, string name, string glyph, string text) { f.Decoy = new[] { name, glyph, text }; return f; }
        /// <summary>A spicy badge (CoreSpicy.cs): not listed until its counter has some spicy content.</summary>
        static Family Spice(Family f, string counter = "spicy") { f.Spicy = true; f.Hidden = r => r.Get(counter) <= 0; return f; }
        /// <summary>The made-up goal on the prank badge's card: 25 hours in one day.</summary>
        public const double DecoyTarget = 25 * 3600;

        static double[] H(params double[] hours) { var r = new double[hours.Length]; for (int i = 0; i < r.Length; i++) r[i] = hours[i] * 3600; return r; }
        static double[] C(params double[] counts) { return counts; }
        static Func<GameRun, double> M(string id) { return r => r.Get(id); }   // a counter Track() keeps
        static string Days(double n) { return Times(n, "day"); }
        static string Weeks(double n) { return Times(n, "week"); }

        static string Distance(double m)
        {
            switch ((int)m)
            {
                case 100: return "100 m: a football pitch";
                case 5000: return "5 km: a park run";
                case 34000: return "34 km: across the English Channel";
                case 42195: return "42.2 km: a marathon";
                case 82000: return "82 km: the length of the Panama Canal";
                case 100000: return "100 km: an ultramarathon";
                case 1200000: return "1,200 km: the length of Italy";
            }
            return Num(m / 1000) + " km";
        }

        /// <summary>A book about as long as this many key presses (characters, spaces included).</summary>
        static string Book(double keys)
        {
            switch ((int)keys)
            {
                case 500000: return "a novel";
                case 1200000: return "Moby-Dick";
                case 3200000: return "War and Peace";
                case 6000000: return "all seven Harry Potter books";
            }
            return Num(keys) + " characters";
        }

        /// <summary>The pepper as hot as this many hours of spicy content (Scoville Scale).</summary>
        static string Pepper(double seconds)
        {
            switch ((int)(seconds / 3600))
            {
                case 1: return "a bell pepper";
                case 10: return "a jalape\u00f1o";
                case 25: return "a serrano";
                case 50: return "a cayenne";
                case 100: return "a habanero";
                case 200: return "a ghost pepper";
                case 400: return "a Carolina Reaper";
            }
            return "hot";
        }


        static string Height(double notches)
        {
            switch ((int)notches)
            {
                case 9300: return "the Statue of Liberty (93 m)";
                case 33000: return "the Eiffel Tower (330 m)";
                case 82800: return "the Burj Khalifa (828 m)";
                case 377600: return "Mount Fuji (3,776 m)";
                case 884900: return "Mount Everest (8,849 m)";
                case 10000000: return "the edge of space (100 km)";
            }
            return Num(notches / 100) + " m";
        }

        internal static readonly Family[] Families =
        {
            // ---------------------------------------------------------------- time
            T("Time", "dedicated", "Dedicated", "clock", H(10, 100, 1000, 2000, 3000, 6000), t => "Track " + Hours(t) + " in all", r => r.TotalSecs),
            T("Time", "workhorse", "Workhorse", "work", H(25, 250, 750, 1000, 1200, 2500), t => Hours(t) + " of Work", r => r.WorkSecs),
            F("Time", "regular", "Regular", "calendar", C(7, 30, 100, 200, 250, 300, 700), t => "Use your PC on " + Days(t), r => r.Days),
            T("Time", "marathon", "Marathon", "stopwatch", H(2, 4, 6, 8, 12), t => Hours(t) + " in one app without a break", r => r.Marathon),
            T("Time", "bigday", "Big Day", "gauge", H(8, 10, 11, 12, 13, 15), t => "Track " + Hours(t) + " in one day", M("bigday")),
            F("Time", "workweek", "Workweek Warrior", "briefcase", C(1, 4, 8, 12, 26), t => Weeks(t) + " with 40h+ of Work", M("workweek")),
            F("Time", "monthly", "Monthly Challenge", "chart", C(1, 3, 6, 12, 24), t => Times(t, "month") + " with 80h+ of Work", M("monthly")),
            T("Time", "screensaver", "Screensaver", "power", H(10, 50, 250, 750, 1500), t => Hours(t) + " with the PC on and nobody at it", M("idleon")),
            F("Time", "settle", "Settle In", "home", C(5, 25, 50, 100, 500), t => "First session lasts 1h+, on " + Days(t), M("settle")),
            F("Time", "quickdraw", "Quickdraw", "bolt", C(1, 10, 25, 50, 500), t => "Work within 5 min of starting, " + Days(t), M("quickdraw")),
            // an April Fool: the card shows an impossible goal until April 1 gives it away
            Prank(One("Time", "gotcha", "Gotcha", "smile", "Used your PC on April 1. Gotcha", M("d.april")), "Overtime", "clock", "Track 25 hours in one day"),

            // ---------------------------------------------------------------- rhythm (time of day)
            F("Rhythm", "nightowl", "Night owl", "moon", C(1, 10, 25, 50, 125), t => "30+ min after midnight, on " + Times(t, "night"), r => r.Nights),
            F("Rhythm", "earlybird", "Early bird", "sun", C(1, 10, 25, 50, 100), t => "30+ min from 5 to 7 AM, on " + Times(t, "morning"), r => r.Mornings),
            F("Rhythm", "lark", "Lark", "sparkle", C(1, 10, 25, 50, 100), t => "Start before 7 AM, on " + Days(t), M("lark")),
            F("Rhythm", "breakfast", "Breakfast Club", "cup", C(5, 25, 50, 100, 250), t => "Active from 7 to 8 AM, on " + Days(t), M("breakfast")),
            F("Rhythm", "ninefive", "Nine to Five", "briefcase", C(1, 10, 25, 50, 150), t => "Active in every hour from 9 to 5, on " + Days(t), M("ninefive")),
            F("Rhythm", "lunch", "Lunch Break", "pizza", C(5, 25, 50, 100, 365), t => "A 30-min break from 11 to 2, on " + Days(t), M("lunch")),
            F("Rhythm", "breather", "Breather", "heartbeat", C(1, 10, 25, 50, 100), t => "Five 10-min breaks in a day, " + Days(t), M("breather")),
            F("Rhythm", "afterhours", "After Hours", "timer", C(5, 25, 50, 100, 250), t => "15+ min of Work after 8 PM, on " + Days(t), M("afterhours")),
            F("Rhythm", "midnight", "Midnight Oil", "bulb", C(1, 10, 25, 50, 100), t => "10+ min of Work after midnight, on " + Times(t, "night"), M("midnight")),
            F("Rhythm", "witching", "Witching Hour", "eye", C(1, 5, 10, 25, 50), t => "Active at 3 AM, on " + Times(t, "night"), M("witching")),
            F("Rhythm", "cleanfinish", "Clean Finish", "power", C(7, 30, 50, 100, 365), t => "Done by 11 PM after 1h+, on " + Days(t), M("cleanfinish")),
            F("Rhythm", "roundclock", "Round the Clock", "clockcheck", C(8, 16, 20, 24), t => "Use your PC in " + Num(t) + " different hours of the day", M("roundclock")),
            F("Rhythm", "daycross", "Day Crosser", "sync", C(1, 5, 10, 25, 50), t => "Keep going past the day's start, " + Times(t, "time"), M("daycross")),
            F("Rhythm", "minutes", "Minute Collector", "clockcheck", C(600, 900, 1200, 1300, 1440), t => "Active at " + Num(t) + " different minutes of the clock", M("minutes")),
            F("Rhythm", "habit", "Creature of Habit", "repeat", C(3, 5, 8, 12, 20), t => "Start within 15 min of the weekday before, " + Num(t) + " weekdays in a row", M("habit")),
            F("Rhythm", "earlybed", "Early to Bed", "moon", C(5, 10, 20, 40, 60), t => "Done by 10 PM on " + Num(t) + " weekdays in a row", M("earlybed")),
            One("Rhythm", "nightshift", "Night Shift", "moon", "6 hours between 10 PM and 6 AM", M("nightshift")),
            One("Rhythm", "dracula", "Dracula", "bulb", "15+ min after midnight on 5 nights of one week", M("dracula")),
            One("Rhythm", "siesta", "Siesta", "cup", "A 1-hour break between noon and 4 PM, with 2 hours of use on each side", M("siesta")),
            One("Rhythm", "splitshift", "Split Shift", "swap", "Work in the morning and the evening, 3+ hours apart", M("splitshift")),
            One("Rhythm", "oneanddone", "One and Done", "power", "A 3-hour day in one go, without a 5-minute gap", M("oneanddone")),
            One("Rhythm", "hitandrun", "Hit and Run", "bolt", "10 separate sessions in one day (10+ min apart)", M("hitandrun")),
            One("Rhythm", "speedrun", "Speedrun", "stopwatch", "A day with under 10 minutes in all", M("speedrun")),

            // ---------------------------------------------------------------- calendar
            F("Calendar", "monday", "Monday Motivation", "calendar", C(4, 12, 24, 36, 100), t => "An hour of Work on " + Times(t, "Monday"), M("monday")),
            F("Calendar", "humpday", "Hump Day", "chart", C(4, 12, 24, 36, 100), t => "2 hours of Work on " + Times(t, "Wednesday"), M("humpday")),
            F("Calendar", "tgif", "TGIF", "like", C(4, 12, 24, 36, 100), t => "Finish a quest on " + Times(t, "Friday"), M("tgif")),
            F("Calendar", "sundayfun", "Sunday Funday", "smile", C(4, 12, 20, 30, 75), t => "An hour of games on " + Times(t, "Sunday"), M("sundayfun")),
            F("Calendar", "tacotuesday", "Taco Tuesday", "pizza", C(4, 12, 24, 36, 100), t => "A lunch break on " + Times(t, "Tuesday"), M("tacotuesday")),
            F("Calendar", "fridayeve", "Friday Eve", "sun", C(4, 12, 24, 36, 100), t => "Done by 6 PM after 1h+, on " + Times(t, "Thursday"), M("fridayeve")),
            F("Calendar", "cartoons", "Saturday Morning Cartoons", "tv", C(4, 12, 24, 36, 100), t => "30+ min of Entertainment before noon on " + Times(t, "Saturday"), M("cartoons")),
            F("Calendar", "weekendwork", "Weekend Warrior", "tools", C(1, 5, 10, 20, 52), t => "Work on both days of a weekend, " + Times(t, "weekend"), M("weekendwork")),
            F("Calendar", "fullweek", "Full Week", "grid", C(1, 4, 8, 12, 52), t => "Use your PC Monday to Sunday, " + Weeks(t), M("fullweek")),
            F("Calendar", "weekdays", "Weekday Sweep", "checklist", C(1, 4, 8, 12, 75), t => "Quests Monday to Friday, " + Weeks(t), M("weekdays")),
            F("Calendar", "months", "Twelve Months", "calendar", C(3, 6, 9, 12), t => "Use your PC in " + Num(t) + " months of one year", M("months")),
            One("Calendar", "seasons", "Four Seasons", "leaf", "Track in winter, spring, summer and autumn", M("seasons"), 4),
            F("Calendar", "anniversary", "Anniversary", "ribbon", C(30, 180, 270, 365, 730), t => Num(t) + " days since you started tracking", r => r.SinceFirst),
            F("Calendar", "holiday", "Every Day Is a Holiday", "calendar", C(50, 100, 200, 300, 366),
                t => t >= 366 ? "Use your PC on every date of the year, February 29 too" : "Use your PC on " + Num(t) + " different dates of the year", M("dates")),
            One("Calendar", "weekgrid", "Full Week Grid", "grid", "Active in all 168 hours of the week, over time", M("weekgrid"), 168),
            One("Calendar", "metronome", "Metronome", "heartbeat", "Monday to Friday all within 30 minutes of each other (1h+)", M("metronome")),
            One("Calendar", "fourday", "Four-Day Week", "briefcase", "32 hours of Work Monday to Thursday, then none on Friday", M("fourday")),
            One("Calendar", "spooky", "Spooky Season", "eye", "Use your PC on 25 days of October", M("spooky")),
            One("Calendar", "hibernation", "Hibernation", "thermo", "Your biggest month of the year is December or January", M("hibernation")),
            One("Calendar", "summerbreak", "Summer Break", "sun", "A week in July or August under 5 hours", M("summerbreak")),
            One("Calendar", "newyearme", "New Year, New Me", "sparkle", "Your best Work week of the year starts in January", M("newyearme")),

            // ---------------------------------------------------------------- balance
            F("Balance", "workplay", "Work Hard, Play Hard", "swap", C(1, 10, 25, 50, 200), t => "1h of Work and 1h of games, " + Days(t), M("workplay")),
            F("Balance", "renaissance", "Renaissance", "cap", C(1, 10, 25, 50, 500), t => "4 categories with 30+ min, " + Days(t), M("renaissance")),
            F("Balance", "rainbow", "Rainbow Day", "palette", C(1, 10, 15, 25, 200), t => "All 7 categories in one day, " + Days(t), M("rainbow")),
            F("Balance", "specialist", "Specialist", "eye", C(1, 10, 25, 50, 100), t => "One app is 80% of a 2h+ day, " + Days(t), M("specialist")),
            F("Balance", "legend", "Local Legend", "pin", C(7, 14, 21, 30, 60), t => "The same top app " + Num(t) + " days in a row", M("legend")),
            F("Balance", "better", "Better Than Yesterday", "trend", C(2, 3, 4, 5), t => "More Work than the day before, " + Num(t) + " days running", M("better")),
            F("Balance", "uptrend", "Upward Trend", "chart", C(1, 2, 3, 4), t => t == 1 ? "More Work than the week before" : "More Work than the week before, " + Num(t) + " weeks running", M("uptrend")),
            F("Balance", "double", "Double Day", "layers", C(1, 10, 15, 25, 50), t => "Twice your usual Work (2h+), " + Times(t, "time"), M("double")),
            F("Balance", "limits", "Within Limits", "shield", C(7, 30, 50, 100, 365), t => "Stay within all your daily limits, " + Days(t), M("limits")),
            F("Balance", "underbudget", "Under Budget", "shield", C(5, 20, 50, 100, 250), t => "End the day at half of every limit, " + Days(t), M("underbudget")),
            One("Balance", "closeshave", "Close Shave", "timer", "Stop within 2 minutes of a daily limit without going over", M("closeshave")),
            One("Balance", "touchgrass", "Touch Grass", "leaf", "A day off after 5 days in a row of 6+ hours", M("touchgrass")),
            One("Balance", "unplugged", "Weekend Unplugged", "power", "Both weekend days under an hour, after a working week", M("unplugged")),
            One("Balance", "welcomeback", "Welcome Back", "home", "Come back after 7 or more days away", M("welcomeback")),
            One("Balance", "dnd", "Do Not Disturb", "shield", "6 hours of Work with no chat apps", M("dnd")),
            One("Balance", "onlychild", "Only Child", "pin", "A 2-hour day spent in a single app", M("onlychild")),

            // ---------------------------------------------------------------- apps and the web
            F("Apps & web", "explorer", "Explorer", "compass", C(10, 25, 35, 50, 100), t => Num(t) + " different apps, 5+ minutes each", r => r.AppsCount),
            F("Apps & web", "collector", "App Collector", "puzzle", C(25, 50, 75, 100, 200), t => "Use " + Num(t) + " different apps", r => r.AppsMinute),
            F("Apps & web", "pokedex", "Pokédex", "grid", C(5, 10, 20, 25, 30, 50), t => Num(t) + " apps with an hour or more each", r => r.AppsHour),
            F("Apps & web", "loyal", "Loyal", "heart", C(30, 100, 200, 300, 600), t => "Use one app on " + Days(t), M("loyal")),
            F("Apps & web", "juggler", "Juggler", "shuffle", C(128, 512, 768, 1024, 2048, 3072), t => "Switch apps " + Num(t) + " times in one day", M("juggler")),
            F("Apps & web", "surfer", "Surfer", "globe", C(50, 200, 300, 500, 1000), t => "Visit " + Num(t) + " different websites", r => r.SiteSet.Count),
            F("Apps & web", "tabs", "Tab Hoarder", "layers", C(1, 10, 25, 50, 100), t => "20+ different websites in one day, " + Days(t), M("tabs")),
            F("Apps & web", "docs", "Wordsmith", "doc", C(10, 30, 50, 80, 200), t => "Work on " + Num(t) + " different documents", r => r.DocDays.Count),
            F("Apps & web", "oldfaithful", "Old Faithful", "save", C(5, 10, 20, 30, 60), t => "The same document on " + Days(t), M("oldfaithful")),
            T("Apps & web", "code", "Code Monkey", "code", H(10, 100, 300, 400, 600, 1200), t => Hours(t) + " in code editors", M("k.code")),
            T("Apps & web", "terminal", "Terminal Junkie", "terminal", H(10, 50, 100, 250, 400), t => Hours(t) + " in terminals", M("k.terminal")),
            T("Apps & web", "sheets", "Spreadsheet Sage", "calc", H(10, 50, 100, 250, 400), t => Hours(t) + " in spreadsheets", M("k.sheets")),
            T("Apps & web", "word", "Wordsmith Pro", "pencil", H(10, 50, 100, 250, 400), t => Hours(t) + " in writing apps", M("k.word")),
            T("Apps & web", "art", "Pixel Pusher", "brush", H(10, 50, 100, 250, 400), t => Hours(t) + " in design and video apps", M("k.art")),
            T("Apps & web", "music", "DJ", "music", H(5, 20, 30, 50, 100), t => Hours(t) + " in music apps", M("k.music")),
            T("Apps & web", "chat", "Chatterbox", "chat", H(10, 50, 100, 200, 400), t => Hours(t) + " in chat apps", M("k.chat")),
            T("Apps & web", "social", "Social Butterfly", "people", H(10, 50, 150, 200, 300, 500), t => Hours(t) + " of Social", M("c.social")),
            T("Apps & web", "netizen", "Netizen", "globe2", H(10, 50, 200, 300, 500, 1000), t => Hours(t) + " of Browsing", M("c.browsing")),
            T("Apps & web", "couch", "Couch Critic", "tv", H(10, 50, 150, 200, 300, 500), t => Hours(t) + " of Entertainment", M("c.entertainment")),
            T("Apps & web", "sysadmin", "Sysadmin", "gear", H(2, 10, 20, 25, 30, 100), t => Hours(t) + " of System", M("c.system")),
            T("Apps & web", "ai", "AI Whisperer", "robot", H(5, 25, 100, 250, 500), t => Hours(t) + " with AI chat (ChatGPT, Claude, Gemini...)", M("k.ai")),
            T("Apps & web", "mail", "You've Got Mail", "mail", H(5, 25, 100, 200, 400), t => Hours(t) + " in email", M("k.mail")),
            T("Apps & web", "bookworm", "Bookworm", "book", H(5, 25, 100, 200, 400), t => Hours(t) + " reading PDFs", M("k.pdf")),
            T("Apps & web", "learner", "Lifelong Learner", "cap", H(5, 25, 50, 100, 250), t => Hours(t) + " on learning sites (Duolingo, Khan Academy...)", M("k.learn")),
            T("Apps & web", "stream", "Streamer", "camera", H(5, 25, 50, 100, 250), t => Hours(t) + " in OBS and other streaming apps", M("k.stream")),
            T("Apps & web", "daw", "Composer", "mic", H(5, 25, 100, 250, 500), t => Hours(t) + " making music (FL Studio, Ableton, Reaper...)", M("k.daw")),
            T("Apps & web", "video", "Director's Cut", "video", H(5, 25, 100, 250, 500), t => Hours(t) + " editing video (Premiere, DaVinci, CapCut...)", M("k.video")),
            T("Apps & web", "threed", "3D Printer", "cube", H(5, 25, 100, 250, 500), t => Hours(t) + " in 3D apps (Blender, Fusion, slicers...)", M("k.3d")),
            F("Apps & web", "email", "Could Have Been an Email", "people", C(1, 5, 10, 25, 50), t => "3 hours of meetings in one day (Teams, Zoom, Meet), " + Days(t), M("email")),
            F("Apps & web", "calckid", "Calculator Kid", "calc", C(10, 25, 50, 100, 200), t => "Use Calculator on " + Days(t), M("calckid")),
            F("Apps & web", "so", "Copy-Paste Engineer", "copy", C(10, 25, 50, 100, 200), t => "Visit Stack Overflow on " + Days(t), M("so")),
            F("Apps & web", "weather", "Weather Watcher", "cloud", C(10, 25, 50, 100, 200), t => "Check the weather on " + Days(t), M("weather")),
            F("Apps & web", "news", "Breaking News", "news", C(10, 25, 50, 100, 200), t => "Read news sites on " + Days(t), M("news")),
            F("Apps & web", "obsessed", "Obsessed", "eye", C(7, 30, 100, 200, 365), t => "Open Time Tracker on " + Days(t), M("obsessed")),
            F("Apps & web", "apphabet", "App-habet", "letters", C(10, 14, 18, 21, 24, 26), t => t >= 26 ? "An app for every letter, A to Z (5+ min each)" : "Apps starting with " + Num(t) + " different letters (5+ min each)", M("apphabet")),
            F("Apps & web", "rings", "Ring Collector", "ribbon", C(1, 3, 5, 10, 20), t => (t == 1 ? "An app" : Num(t) + " apps") + " with 50+ hours (a gold ring)", M("rings")),
            One("Apps & web", "diamondhands", "Diamond Hands", "gauge", "One app reaches 200 hours (a diamond ring)", r => r.Get("appmax") / 3600, 200),
            One("Apps & web", "fivethousand", "Five Thousand Club", "bank", "One app passes 5,000 hours", r => r.Get("appmax") / 3600, 5000),
            One("Apps & web", "fullstack", "Full Stack", "layers", "An hour each in an editor, a terminal and a browser, in one day", M("fullstack")),
            One("Apps & web", "office", "Office Hat Trick", "doc", "Word, Excel and PowerPoint in one day", M("office")),
            One("Apps & web", "instant", "Instant Classic", "starfill", "A new app becomes the day's top app within its first week", M("instant")),
            One("Apps & web", "folder", "Folder Diver", "folder", "An hour in File Explorer in one day", M("folder")),
            One("Apps & web", "taskmgr", "Task Manager on Speed Dial", "chart", "Open Task Manager 3 times in one day", M("taskmgr")),
            One("Apps & web", "shopper", "Window Shopper", "shop", "An hour on shopping sites in one day", M("shopper")),
            One("Apps & web", "movienight", "Movie Night", "tv", "2 hours of Entertainment after 7 PM", M("movienight")),
            One("Apps & web", "browserwars", "Browser Wars", "globe", "3 different browsers in one week (5+ min each)", M("browserwars")),
            One("Apps & web", "untitled", "Untitled Masterpiece", "pencil", "An hour in a window still called \"Untitled\"", M("untitled")),
            // spicy content (CoreSpicy.cs): listed only once you have some, and left out of the section counts (Grand Slam...)
            Spice(T("Apps & web", "scoville", "Scoville Scale", "pepper", H(1, 10, 25, 50, 100, 200, 400), t => Hours(t) + " of spicy content: " + Pepper(t), M("spicy"))),
            Spice(F("Apps & web", "spicerack", "Spice Rack", "pepper", C(3, 5, 10, 20, 40), t => "Try " + Num(t) + " different spicy sites and games", r => r.SpicySet.Count)),
            Spice(F("Apps & web", "hotdays", "Some Like It Hot", "pepper", C(5, 25, 50, 100, 200), t => "15+ min of spicy content on " + Days(t), M("hotdays"))),
            F("Apps & web", "hunter404", "404 Hunter", "warn", C(1, 5, 10, 25, 50), t => "Land on a \"404 Not Found\" page on " + Days(t), M("404")),
            T("Apps & web", "purr", "Purr-crastinator", "heart", H(1, 3, 10, 25, 50), t => Hours(t) + " of cat videos", M("f.cat")),
            T("Apps & web", "localhost", "Localhost Hero", "code", H(1, 5, 10, 25, 50), t => Hours(t) + " on localhost pages", M("f.localhost")),
            T("Apps & web", "dual", "Dual Wielder", "taskview", H(10, 100, 500, 1000, 2000), t => Hours(t) + " with an app showing on another screen", M("side.scr")),
            T("Apps & web", "onair", "On Air", "mic", H(5, 25, 100, 250, 500), t => Hours(t) + " in calls (microphone or camera on)", M("side.call")),
            T("Apps & web", "bgmusic", "Background Music", "headphones", H(10, 50, 250, 500, 1000), t => Hours(t) + " of sound playing behind what you're doing", M("side.aud")),
            One("Apps & web", "soundtrack", "Soundtrack", "music", "4 hours of background sound in one day", M("soundtrack")),
            T("Apps & web", "frozen", "Frozen Solid", "thermo", C(60, 600, 1800, 3600, 7200), t => Span(t) + " of windows Not Responding", M("f.hung")),

            // ---------------------------------------------------------------- games (playing is never bad news)
            T("Games", "gamer", "Gamer", "game", H(10, 100, 250, 350, 500, 1000), t => Hours(t) + " of games", r => r.GamesSecs),
            F("Games", "library", "Game Library", "library", C(3, 10, 15, 25, 50), t => Num(t) + " different games, 30+ minutes each", r => r.GamesPlayed),
            F("Games", "raid", "Raid Night", "people", C(1, 10, 25, 50, 100), t => "3h+ of games in one evening, " + Times(t, "time"), M("raid")),
            F("Games", "weekendgame", "Weekend Gamer", "game", C(4, 20, 40, 60, 120), t => "2h+ of games on a weekend day, " + Times(t, "time"), M("weekendgame")),
            F("Games", "comeback", "Comeback Quest", "repeat", C(1, 2, 3, 4, 8), t => "Back to a game after 30+ days, " + Times(t, "time"), M("comeback")),
            F("Games", "onemore", "One More Turn", "timer", C(1, 5, 10, 20, 40), t => "4h in one game without a break, " + Times(t, "time"), M("onemore")),
            F("Games", "variety", "Variety Pack", "cart", C(1, 5, 10, 20, 50), t => "3 different games in one day, " + Days(t), M("variety")),
            F("Games", "lunchgame", "Lunchtime Gamer", "cup", C(5, 25, 50, 100, 250), t => "10+ min of games from 12 to 1, on " + Days(t), M("lunchgame")),
            One("Games", "backlog", "Backlog Archaeologist", "library", "Play a game you haven't touched in a year", M("backlog")),
            One("Games", "champions", "Breakfast of Champions", "cup", "10+ min of games before 8 AM", M("champions")),
            One("Games", "lanparty", "LAN Party", "people", "Games and Discord in the same 3 hours", M("lanparty")),
            One("Games", "plottwist", "Plot Twist", "swap", "Games beat Work after 5 Work-heavy days in a row", M("plottwist")),
            One("Games", "quickmatch", "Quick Match", "bolt", "5 short game sessions (under 15 minutes) in one day", M("quickmatch")),
            Spice(T("Games", "fanservice", "Fan Service", "pepper", H(1, 10, 25, 50, 100), t => Hours(t) + " in spicy games", M("spicygames")), "spicygames"),

            // ---------------------------------------------------------------- keyboard and mouse
            Input(F("Keyboard & mouse", "typist", "Typist", "keyboard", C(10000, 100000, 250000, 1000000, 10000000), t => "Type " + Num(t) + " keys", r => r.Keys)),
            Input(F("Keyboard & mouse", "novelist", "Novelist", "pencil", C(500000, 1200000, 3200000, 6000000),
                t => "Type " + Num(t) + " keys: about " + Book(t), r => r.Keys)),
            Input(F("Keyboard & mouse", "kbwarrior", "Keyboard Warrior", "keyboard2", C(10000, 20000, 25000, 30000, 40000, 60000), t => "Type " + Num(t) + " keys in one day", M("kbwarrior"))),
            Input(F("Keyboard & mouse", "clicker", "Clicker", "hand", C(10000, 100000, 250000, 1000000, 3000000), t => "Click " + Num(t) + " times", M("clicks"))),
            Input(F("Keyboard & mouse", "mousetour", "Mouse World Tour", "mouse", C(100, 5000, 34000, 42195, 82000, 100000, 1200000), t => "Move the mouse " + Distance(t), r => r.Get("mm") / 1000)),
            Input(F("Keyboard & mouse", "doomscroll", "Doomscroller", "updown", C(9300, 33000, 82800, 377600, 884900, 10000000), t => "Scroll the height of " + Height(t), M("scroll"))),
            Input(F("Keyboard & mouse", "space", "Space Cadet", "keyboard", C(10000, 100000, 250000, 750000, 1500000), t => "Press the spacebar " + Num(t) + " times", M("space"))),
            Input(F("Keyboard & mouse", "enter", "Enter the Matrix", "play", C(2500, 10000, 20000, 30000, 60000), t => "Press Enter " + Num(t) + " times", M("enter"))),
            Input(F("Keyboard & mouse", "tab", "Tab Master", "taskview", C(1000, 3000, 4000, 6000, 12000), t => "Press Tab " + Num(t) + " times", M("tab"))),
            Input(F("Keyboard & mouse", "shift", "Shift Happens", "up", C(5000, 25000, 50000, 75000, 150000), t => "Press Shift " + Num(t) + " times", M("shift"))),
            Input(F("Keyboard & mouse", "alphabet", "Alphabet Soup", "letters", C(1, 10, 25, 50, 600), t => "Every letter A to Z in a day, " + Days(t), M("alphabet"))),
            Input(One("Keyboard & mouse", "ambi", "Ambidextrous", "mouse", "10%+ of 1,000+ clicks are right-clicks",
                r => r.Get("clicks") >= 1000 && r.Get("rclicks") >= r.Get("clicks") * 0.1 ? 1 : 0)),
            Input(One("Keyboard & mouse", "wheel", "Wheel of Fortune", "mouse", "Middle-click 100 times", M("mclicks"), 100)),
            Input(F("Keyboard & mouse", "ctrl", "Ctrl Freak", "keyboard", C(1000, 10000, 40000, 80000, 160000), t => "Press Ctrl " + Num(t) + " times", M("ctrl"))),
            Input(F("Keyboard & mouse", "alt", "Alt-ernative", "keyboard2", C(500, 2500, 10000, 20000, 40000), t => "Press Alt " + Num(t) + " times", M("alt"))),
            Input(F("Keyboard & mouse", "winkey", "Windows Key Wizard", "grid", C(50, 250, 1000, 2000, 4000), t => "Press the Windows key " + Num(t) + " times", M("win"))),
            Input(F("Keyboard & mouse", "numpad", "Number Cruncher", "calc", C(100, 1000, 5000, 15000, 30000), t => "Press number-pad keys " + Num(t) + " times", M("numpad"))),
            Input(F("Keyboard & mouse", "snap", "Snap Happy", "camera", C(10, 25, 100, 250, 500), t => "Press Print Screen " + Num(t) + " times", M("prtsc"))),
            Input(F("Keyboard & mouse", "commute", "Desk Commute", "mouse", C(1000, 2000, 3000, 4000, 5000),
                t => "Move the mouse " + (t >= 1000 ? Num(t / 1000) + " km" : Num(t) + " m") + " in one day", M("commute"))),
            Input(One("Keyboard & mouse", "fkeys", "Function Junction", "keyboard", "Press all 12 F-keys in one day", M("fkeys"))),
            Input(One("Keyboard & mouse", "fullkb", "Full Keyboard", "keyboard2", "Press 70 different keys in one day", M("keykinds"), 70)),
            Input(One("Keyboard & mouse", "arrows", "Arrow Through the Heart", "up", "1,000 arrow-key presses in one day", M("arrowsday"), 1000)),
            Input(One("Keyboard & mouse", "clickstorm", "Click Storm", "hand", "5,000 clicks in one day", M("clicksday"), 5000)),
            Input(One("Keyboard & mouse", "rightclick", "Right-Click Connoisseur", "mouse", "A quarter of a day's clicks are right-clicks (200+ clicks)", M("rightclick"))),
            Input(One("Keyboard & mouse", "leanback", "Lean Back", "tv", "A 2-hour day with under 100 key presses", M("leanback"))),
            Input(One("Keyboard & mouse", "purist", "Keyboard Purist", "keyboard", "Under 1 m of mouse travel on a 2-hour day", M("purist"))),
            Input(One("Keyboard & mouse", "perfectionist", "Perfectionist", "key", "Backspace is over 10% of a 2,000-key day", M("perfectionist"))),
            Input(One("Keyboard & mouse", "noregrets", "No Regrets", "check", "Backspace under 1% of a 2,000-key day", M("noregrets"))),

            // ---------------------------------------------------------------- focus
            F("Focus", "focus", "Deep focus", "target", C(1, 10, 25, 50, 200), t => "Finish " + Times(t, "focus session"), r => r.FocusCount),
            F("Focus", "deepdiver", "Deep Diver", "headphones", C(45, 60, 90), t => "A " + Num(t) + "-minute focus session", M("deepdiver")),
            F("Focus", "pomodoro", "Pomodoro Day", "timer", C(2, 4, 5, 6, 8), t => Num(t) + " focus sessions in one day", M("pomodoro")),
            T("Focus", "grove", "Grove", "leaf", H(10, 30, 50, 75, 150), t => Hours(t) + " of focus sessions in all", M("grove")),
            F("Focus", "laser", "Laser Focus", "eye", C(1, 10, 25, 50, 150), t => "Focus with no distractions, " + Times(t, "time"), M("laser")),
            F("Focus", "focusstreak", "Focus Streak", "target", C(3, 7, 15, 30, 60), t => "A focus session " + Num(t) + " days in a row (a weekend day without one doesn't break it)", M("focusstreak")),
            One("Focus", "beforecoffee", "Before Coffee", "cup", "Finish a focus session started before 8 AM", M("beforecoffee")),
            One("Focus", "flow", "Flow State", "headphones", "A 90-minute focus session in one app", M("flow")),
            One("Focus", "weekendmonk", "Weekend Monk", "leaf", "A focus session on Saturday and on Sunday", M("weekendmonk")),

            // ---------------------------------------------------------------- progress
            F("Progress", "quester", "Quester", "flag", C(10, 100, 250, 500, 2000), t => "Finish " + Times(t, "daily quest"), r => r.QuestCount),
            F("Progress", "onfire", "On fire", "flame", C(3, 7, 30, 100, 200, 365, 730), t => "A " + Num(t) + "-day quest streak", r => r.Best),
            F("Progress", "sweep", "Clean Sweep", "check", C(1, 10, 25, 50, 200), t => "All 3 quests in one day, " + Days(t), M("sweep")),
            F("Progress", "perfectweek", "Perfect Week", "starfill", C(1, 4, 12, 20, 26, 52), t => "Quests Monday to Sunday, no freeze, " + Weeks(t), M("perfectweek")),
            F("Progress", "perfectmonth", "Perfect Month", "calendar", C(1, 2, 3, 4, 12), t => "A quest every day of a month, " + Times(t, "month"), M("perfectmonth")),
            F("Progress", "fourbyfour", "4×4", "grid", C(4, 8, 12, 16, 104), t => "Quests 4+ days a week, " + Num(t) + " weeks running", M("fourbyfour")),
            RetireWhen(F("Progress", "workq", "Work Quest Master", "briefcase", C(25, 100, 150, 250, 500), t => "Finish " + Times(t, "Work quest"), M("workq")),
                r => r.NewQuestBook),   // the 2026-12 quests have no Work quests
            F("Progress", "playq", "Player One", "game", C(25, 100, 150, 250, 500), t => "Finish " + Times(t, "play or variety quest"), M("playq")),
            F("Progress", "habitq", "Habit Former", "checklist", C(25, 100, 150, 250, 500), t => "Finish " + Times(t, "habit quest"), M("habitq")),
            F("Progress", "levelup", "Level Up", "trend", C(10, 25, 50, 75, 100, 150), t => "Reach level " + Num(t), r => LevelFor(r.Xp)),
            F("Progress", "xp", "XP Hoarder", "bank", C(10000, 100000, 200000, 300000, 750000), t => "Earn " + Num(t) + " XP in all", r => r.Xp),
            F("Progress", "olympian", "XP Olympian", "gauge", C(1000, 2500, 3500, 5000, 10000, 12500), t => "Earn " + Num(t) + " XP in one week", M("olympian")),
            F("Progress", "hunter", "Badge Hunter", "ribbon", C(10, 25, 50, 75, 100, 400, 500), t => "Earn " + Times(t, "badge"), r => r.Earned.Count),
            F("Progress", "pb", "Personal Best", "starfill", C(1, 5, 7, 10, 15), t => "Beat a personal record " + Times(t, "time"), M("pb")),
            F("Progress", "comebackkid", "Comeback Kid", "recycle", C(1, 3, 5, 10, 25), t => "A 3-day streak after losing 7+, " + Times(t, "time"), M("comebackkid")),
            One("Progress", "icecold", "Ice Cold", "thermo", "Hold 2 streak freezes at once", r => r.Get("freezes"), 2),
            F("Progress", "questtourist", "Quest Tourist", "compass", C(3, 5, 6, 7, 8), t => "Finish " + Num(t) + " different kinds of quest", M("questkinds")),
            F("Progress", "overachiever", "Overachiever", "starfill", C(10, 50, 100, 250, 500), t => "Finish the bonus quest " + Times(t, "time"), M("bonusq")),
            AboutBadges(F("Progress", "goldrush", "Gold Rush", "ribbon", C(25, 50, 100, 180, 250), t => Num(t) + " badges at gold or better", r => r.GoldPlus)),
            AboutBadges(F("Progress", "secretagent", "Secret Agent", "eye", C(3, 5, 10, 15, 20), t => "Find " + Times(t, "secret badge"), r => r.SecretsFound)),
            AboutBadges(F("Progress", "sectionsweep", "Section Sweep", "check", C(1, 2, 3), t => "Earn every badge in " + Times(t, "section"), r => r.SectionsDone)),
            AboutBadges(One("Progress", "grandslam", "Grand Slam", "starfill", "Earn a badge in every section", r => r.SectionsTouched, Sections.Length)),
            One("Progress", "xpfeast", "XP Feast", "pizza", "Earn 1,000 XP in one day", M("dayxp"), 1000),
            One("Progress", "leftoff", "Right Where You Left Off", "flame", "Come back after 3+ days with the PC off and carry your streak on", M("leftoff")),
            One("Progress", "igloo", "Igloo", "home", "Hold 4 streak freezes at once, the most there is", r => r.Get("freezes"), 4),
            One("Progress", "wardrobe", "Wardrobe", "palette", "Every colour and frame to level 100", r => LevelFor(r.Xp), WardrobeLevel),
            One("Progress", "couturier", "Couturier", "brush", "Every colour and frame, Legend too", r => LevelFor(r.Xp), CouturierLevel),

            // ---------------------------------------------------------------- special days (only on that date)
            One("Special days", "newyear", "New Year", "sparkle", "Use your PC on New Year's Day", M("d.newyear")),
            One("Special days", "leapday", "Leap Day", "calendar", "Use your PC on February 29", M("d.leap")),
            One("Special days", "piday", "Pi Day", "calc", "Active at 3:14 PM on March 14", M("d.pi")),
            One("Special days", "earthday", "Earth Day", "globe2", "Under 2 hours of use on April 22", M("d.earth")),
            One("Special days", "starwars", "Star Wars Day", "starfill", "Use your PC on May the 4th", M("d.starwars")),
            One("Special days", "towel", "Towel Day", "globe", "Use your PC on May 25 (don't panic)", M("d.towel")),
            One("Special days", "solstice", "Longest Day", "sun", "Use your PC on June 21", M("d.solstice")),
            One("Special days", "progday", "Programmers' Day", "code", "An hour of Work on day 256 of the year", M("d.prog")),
            One("Special days", "friday13", "Friday the 13th", "warn", "Use your PC on a Friday the 13th", M("d.friday13")),
            One("Special days", "halloween", "Halloween", "moon", "Active after 10 PM on October 31", M("d.halloween")),
            One("Special days", "christmas", "Christmas Day", "bell", "Use your PC on December 25", M("d.christmas")),
            One("Special days", "lunar", "Lunar New Year", "sparkle", "Use your PC on Lunar New Year", M("d.lunar")),
            Env(One("Special days", "backupday", "World Backup Day", "save", "Make a backup on March 31", r => r.Env.BackupDay)),
            One("Special days", "tau", "Tau Day", "calc", "Active at 6:28 PM on June 28 (twice as good as Pi Day)", M("d.tau")),
            One("Special days", "sysadminday", "Sysadmin Day", "gear", "Use your PC on the last Friday of July", M("d.sysadmin")),
            One("Special days", "catday", "International Cat Day", "heart", "Watch a cat video on August 8", M("d.cat")),
            One("Special days", "pirate", "Talk Like a Pirate", "flag", "Use your PC on September 19. Arr!", M("d.pirate")),
            One("Special days", "equinox", "Equinox", "swap", "Work and everything else within 15 minutes on an equinox (Mar 20, Sep 22 or 23)", M("d.equinox")),
            One("Special days", "ada", "Ada Lovelace Day", "code", "An hour of Work on the second Tuesday of October", M("d.ada")),
            One("Special days", "greatscott", "Great Scott!", "bolt", "Use your PC on October 21, Back to the Future day", M("d.bttf")),
            Input(One("Special days", "capsday", "INTERNATIONAL CAPS LOCK DAY", "up", "PRESS CAPS LOCK ON OCTOBER 22", M("d.caps"))),
            One("Special days", "mole", "Mole Day", "bulb", "Active at 6:02 on October 23", M("d.mole")),
            One("Special days", "wish", "Make a Wish", "sparkle", "Active at 11:11 on November 11", M("d.wish")),
            One("Special days", "blackfriday", "Black Friday", "shop", "10+ min on shopping sites on the Friday after the fourth Thursday of November", M("d.blackfriday")),
            One("Special days", "shortest", "Shortest Day", "moon", "Use your PC on December 21", M("d.shortest")),
            One("Special days", "patch", "Patch Tuesday", "sync", "Open Windows Settings on the second Tuesday of a month", M("d.patch")),

            // ---------------------------------------------------------------- secret (???)
            Secret(One("Secret", "hello", "Hello World", "smile", "Your first tracked day", r => r.Days)),
            Secret(One("Secret", "t333", "3:33", "clock", "Active at 3:33 AM", M("t333"))),
            Secret(One("Secret", "yolo", "YOLO", "bolt", "A 14-hour day", M("yolo"))),
            Secret(One("Secret", "palindrome", "Palindrome", "swap", "A day total that reads the same both ways, like 1:11 or 12:21", M("palindrome"))),
            Secret(One("Secret", "clockwork", "Clockwork", "gear", "Two days in a row with the same total, to the minute", M("clockwork"))),
            Secret(One("Secret", "rabbithole", "Rabbit Hole", "globe", "An hour on Wikipedia in one day", M("rabbithole"))),
            Secret(One("Secret", "closecall", "Close Call", "thermo", "A freeze saved your streak", r => r.FreezesUsed)),
            Secret(One("Secret", "fortytwo", "42", "question", "Use 42 different apps", r => r.AppsMinute, 42)),
            Secret(Input(One("Secret", "leet", "1337", "code", "Type exactly 1,337 keys in a day", M("leet")))),
            Secret(Input(One("Secret", "backspace", "Backspace Regret", "key", "Press Backspace 10,000 times", M("backspace"), 10000))),
            Secret(Input(One("Secret", "f5", "F5 Fanatic", "sync", "Press F5 1,000 times", M("f5"), 1000))),
            Secret(Input(One("Secret", "escape", "Escape Artist", "x", "Press Esc 1,000 times", M("esc"), 1000))),
            Secret(One("Secret", "void", "Staring Into the Void", "eye", "10 minutes on a New Tab page in one day", M("void"))),
            Secret(One("Secret", "finalfinal", "final_FINAL_v3", "doc", "Open a document called final twice over, or final plus a version", M("finalfinal"))),
            Secret(One("Secret", "copyof", "Copy of Copy of", "copy", "Open a document named \"Copy of Copy of...\"", M("copyof"))),
            Secret(One("Secret", "smash", "Keyboard Smash", "keyboard", "Open a document named asdf, test or new", M("smash"))),
            Secret(One("Secret", "avalanche", "Notification Avalanche", "bell", "A window title showing (99+)", M("avalanche"))),
            Secret(One("Secret", "rickroll", "Never Gonna Give You Up", "music", "Get Rickrolled", M("rick"))),
            Secret(One("Secret", "watcher", "Watching the Watcher", "eye", "10 minutes looking at Time Tracker itself in one day", M("watcher"))),
            Secret(One("Secret", "notresponding", "(Not Responding)", "warn", "A window froze", r => r.Get("f.hung") > 0 ? 1 : 0)),
            Secret(One("Secret", "errors", "Error Collector", "error", "Windows titled \"Error\" on 10 days", M("errors"), 10)),
            Secret(One("Secret", "conflict", "Merge Conflict", "code", "A merge conflict in your editor", M("conflict"))),
            Secret(One("Secret", "squirrel", "Squirrel!", "shuffle", "100 app switches in one hour", M("squirrel"))),
            Secret(One("Secret", "settings", "Settings Spelunker", "gear", "30 minutes in Windows Settings in one day", M("settings"))),
            Secret(One("Secret", "lurker", "Launcher Lurker", "game", "30 minutes in a game launcher without playing", M("lurker"))),
            Secret(One("Secret", "editorwars", "Editor Wars", "code", "Two different code editors on the same day", M("editorwars"))),
            Secret(One("Secret", "onehit", "One-Hit Wonder", "star", "10 apps used once, for under a minute, and never again", M("onehit"), 10)),
            Secret(One("Secret", "groundhog", "Groundhog Day", "repeat", "Three days in a row within 5 minutes of each other (1h+)", M("groundhog"))),
            Secret(One("Secret", "bullseye", "Bullseye", "target", "A day that ends on the hour, like 8h 00m", M("bullseye"))),
            Secret(One("Secret", "powernap", "Power Nap", "moon", "A 20 to 30-minute break in the afternoon", M("powernap"))),
            Secret(One("Secret", "golden", "Golden Ratio", "chart", "Work is 1.618 times everything else (within 1%)", M("golden"))),
            Secret(One("Secret", "thanos", "Perfectly Balanced", "swap", "Work and games within 2 minutes of each other, an hour each", M("thanos"))),
            Secret(One("Secret", "midnightmonk", "Midnight Monk", "moon", "A focus session that runs past midnight", M("midnightmonk"))),
            Secret(Spice(One("Secret", "threealarm", "Three-Alarm Chili", "pepper", "3 hours of spicy content in one day", M("threealarm")))),
            Secret(One("Secret", "easter", "Easter Egg", "sparkle", "Use your PC on Easter Sunday", M("d.easter"))),
            Secret(HideWhen(One("Secret", "dst", "Daylight Saver", "clock", "Use your PC on the day the clocks change", M("d.dst")),
                r => !TimeZoneInfo.Local.SupportsDaylightSavingTime)),
            Secret(HideWhen(One("Secret", "epoch", "Epoch Witness", "clock", "Active when Unix time hit 1,800,000,000 (January 15, 2027)", M("d.epoch")),
                r => r.LastDate > EpochUtc.ToLocalTime().Date.AddDays(1))),
            Secret(Input(One("Secret", "over9000", "It's Over 9000!", "bolt", "More than 9,000 key presses in one day", M("over9000")))),
            Secret(Input(One("Secret", "scrolllock", "Scroll Lock Archaeologist", "key", "Press Scroll Lock or Pause/Break", M("oddkeys")))),
            Secret(Input(One("Secret", "insertcoin", "Insert Coin", "game", "Press Insert (on purpose?)", M("insert")))),
            Secret(Input(One("Secret", "balance", "Perfect Balance", "swap", "Keys and clicks within 1% of each other (1,000+ each)", M("perfectbalance")))),
            Secret(Input(One("Secret", "runon", "Run-On Sentence", "pencil", "Under 1 Enter per 500 keys on a 3,000-key day", M("runon")))),
            Secret(Input(One("Secret", "hotcorner", "Hot Corner", "mouse", "Click in the very corners of your screen 100 times", M("corner"), 100))),

            // ---------------------------------------------------------------- your setup
            Env(One("Setup", "tidy", "Tidy Up", "pencil", "Rename an app", r => r.Env.Renamed)),
            Env(One("Setup", "organizer", "Organiser", "tag", "Pick a category for an app", r => r.Env.Categorized)),
            Env(One("Setup", "rulemaker", "Rule Maker", "list", "Make a title rule", r => r.Env.Rules)),
            Env(One("Setup", "selfcontrol", "Self-Control", "shield", "Set a daily limit", r => r.Env.Limits)),
            Env(One("Setup", "dressup", "Dress Up", "palette", "Change your game colour or frame (Progress, Customise)", r => r.Env.Dressed)),
            Env(One("Setup", "fashion", "Fashion Week", "palette", "Try 5 different looks", r => r.Env.Looks, 5)),
            Env(One("Setup", "timelord", "Time Lord", "clock", "Change when your day starts", r => r.Env.DayStart)),
            Env(One("Setup", "belt", "Belt and Braces", "save", "Set an extra backup copy folder", r => r.Env.BackupCopy)),
            Env(One("Setup", "cheese", "Say Cheese", "camera", "Save your player card as an image", r => r.Env.CardSaved)),
            Env(One("Setup", "papertrail", "Paper Trail", "doc", "Export your usage as a CSV file (Settings > Data)", r => r.Env.Exported)),
            Env(One("Setup", "offrecord", "Off the Record", "power", "Pause tracking", r => r.Env.Paused)),
        };

        /// <summary>Unix time 1,800,000,000, for Epoch Witness.</summary>
        internal static readonly DateTime EpochUtc = new DateTime(2027, 1, 15, 8, 0, 0, DateTimeKind.Utc);

        /// <summary>Wardrobe's level: the last colour or frame before the rewards went past 100. It stays at 100 so that
        /// nobody who earned it loses it.</summary>
        internal const int WardrobeLevel = 100;
        /// <summary>The level that unlocks the last colour or frame (Couturier; a test checks it against Rewards).</summary>
        internal const int CouturierLevel = 170;

        /// <summary>How many badges each section has (families that may be hidden don't count).</summary>
        internal static int[] SectionSize
        {
            get
            {
                if (_sectionSize == null)
                {
                    var n = new int[Sections.Length];
                    foreach (Family f in Families)
                    {
                        int i = Array.IndexOf(Sections, f.Section);
                        if (i >= 0 && f.Hidden == null) n[i] += f.Tiers.Length;
                    }
                    _sectionSize = n;
                }
                return _sectionSize;
            }
        }
        static int[] _sectionSize;

        public static int BadgeCount { get { int n = 0; foreach (Family f in Families) n += f.Tiers.Length; return n; } }
        public static int FamilyCount { get { return Families.Length; } }
        public static int SecretFamilyCount { get { int n = 0; foreach (Family f in Families) if (f.Secret) n++; return n; } }
        /// <summary>Every family's glyph, hidden families too (tools\glyphs.cs).</summary>
        /// <summary>Every family as id, name, section, glyph, what its top tier asks and that tier (1 to 7, or 8 for a one-off) (for the tools and the tests).</summary>
        public static List<string[]> FamilyRows
        {
            get
            {
                var l = new List<string[]>();
                foreach (Family f in Families) l.Add(new[] { f.Id, f.Name, f.Section, f.Glyph, f.Describe(f.Tiers[f.Tiers.Length - 1]), f.TierOf(f.Tiers.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) });
                return l;
            }
        }
        public static List<string> FamilyGlyphs { get { var l = new List<string>(); foreach (Family f in Families) l.Add(f.Glyph); return l; } }
        /// <summary>The spicy badges, not listed until you have spicy content.</summary>
        public static int SpicyBadgeCount { get { int n = 0; foreach (Family f in Families) if (f.Spicy) n += f.Tiers.Length; return n; } }
        public static int SpicyFamilyCount { get { int n = 0; foreach (Family f in Families) if (f.Spicy) n++; return n; } }
    }
}
