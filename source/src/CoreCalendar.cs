using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // Calendar facts for the badges: holidays that move, clock changes, the Unix-time moment. The badge table is in
    // CoreBadges.cs, the counters in CoreBadgeCount.cs and CoreBadgeMore.cs.
    public static partial class Game
    {
        /// <summary>Easter Sunday (Gregorian, the anonymous algorithm).</summary>
        internal static DateTime Easter(int y)
        {
            int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
            int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
            int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
            return new DateTime(y, month, day);
        }

        /// <summary>The first day of the Chinese lunisolar year that starts in this year, or MinValue outside 1901-2100.</summary>
        internal static DateTime LunarNewYear(int y)
        {
            lock (LunarCache)
            {
                DateTime d;
                if (LunarCache.TryGetValue(y, out d)) return d;
                try { d = new ChineseLunisolarCalendar().ToDateTime(y, 1, 1, 0, 0, 0, 0).Date; }
                catch (ArgumentException) { d = DateTime.MinValue; }
                LunarCache[y] = d;
                return d;
            }
        }
        static readonly Dictionary<int, DateTime> LunarCache = new Dictionary<int, DateTime>();

        /// <summary>True on a date when the local clocks go forward or back.</summary>
        internal static bool ClocksChange(DateTime day)
        {
            try
            {
                TimeZoneInfo tz = TimeZoneInfo.Local;
                if (!tz.SupportsDaylightSavingTime) return false;
                return tz.GetUtcOffset(day.Date.AddHours(0.5)) != tz.GetUtcOffset(day.Date.AddHours(23.5));
            }
            catch (Exception) { return false; }
        }

        /// <summary>The logical day and clock minute of Unix time 1,800,000,000 here (for Epoch Witness).</summary>
        internal static void EpochMoment(int dayStartHour, out DateTime day, out int minute)
        {
            DateTime local = EpochUtc.ToLocalTime();
            day = Tracker.LogicalDay(local, dayStartHour);
            minute = local.Hour * 60 + local.Minute;
        }
    }
}
