using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>
    /// settings.ini, as a table: one row per key says how to write it and how to read it back. Load (ReadSetting) and SettingsText
    /// both read <see cref="SettingDefs"/>. A new setting is a field in <see cref="Settings"/> and a row
    /// here (in the order the file is written: add it at the end). Keys this build doesn't know are kept and written back
    /// (_extraSettings), so older and newer builds share the file.
    /// </summary>
    public sealed partial class UsageStore
    {
        sealed class SettingDef
        {
            public string Key;
            public Func<Settings, string> Write;       // the text to write, or null to leave the key out
            public Func<Settings, string, bool> Read;  // stores the value if it is valid; false = ignored
        }

        static SettingDef Bool(string key, Func<Settings, bool> get, Action<Settings, bool> set)
        {
            return new SettingDef { Key = key, Write = s => get(s) ? "1" : "0", Read = (s, v) => { set(s, v == "1"); return true; } };
        }

        /// <summary>A whole number in min..max, written always (or only when <paramref name="writeIf"/> says so).</summary>
        static SettingDef Int(string key, int min, int max, Func<Settings, int> get, Action<Settings, int> set, Func<int, bool> writeIf = null)
        {
            return new SettingDef
            {
                Key = key,
                Write = s => writeIf == null || writeIf(get(s)) ? get(s).ToString(Fmt.Inv) : null,
                Read = (s, v) =>
                {
                    int n;
                    if (!int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) || n < min || n > max) return false;
                    set(s, n);
                    return true;
                }
            };
        }

        /// <summary>A day (yyyy-MM-dd), or nothing.</summary>
        static SettingDef Day(string key, Func<Settings, string> get, Action<Settings, string> set)
        {
            return new SettingDef
            {
                Key = key, Write = get,
                Read = (s, v) => { DateTime d; if (!Fmt.TryParseDay(v, out d)) return false; set(s, v); return true; }
            };
        }

        /// <summary>Free text shorter than <paramref name="maxLength"/>, written only when not empty.</summary>
        static SettingDef Text(string key, int maxLength, Func<Settings, string> get, Action<Settings, string> set)
        {
            return new SettingDef
            {
                Key = key,
                Write = s => string.IsNullOrEmpty(get(s)) ? null : Clean(get(s)),
                Read = (s, v) => { if (v.Length >= maxLength) return false; set(s, v); return true; }
            };
        }

        /// <summary>A level-reward key (<see cref="IsLookKey"/>), written only when one is chosen.</summary>
        static SettingDef Look(string key, Func<Settings, string> get, Action<Settings, string> set)
        {
            return new SettingDef
            {
                Key = key,
                Write = s => IsLookKey(get(s)) && get(s).Length > 0 ? get(s) : null,
                Read = (s, v) => { if (!IsLookKey(v)) return false; set(s, v); return true; }
            };
        }

        /// <summary>Every setting, in the order settings.ini is written (after data_version, which comes first).</summary>
        static readonly SettingDef[] SettingDefs =
        {
            Int("idle_minutes", 0, 240, s => s.IdleMinutes, (s, v) => s.IdleMinutes = v),
            Bool("track_titles", s => s.TrackTitles, (s, v) => s.TrackTitles = v),
            Day("recap_week", s => s.RecapWeek, (s, v) => s.RecapWeek = v),
            Day("last_backup", s => s.LastBackup, (s, v) => s.LastBackup = v),
            Text("backup_copy", 400, s => s.BackupCopy, (s, v) => s.BackupCopy = v),
            Int("day_start_hour", 0, 6, s => s.DayStartHour, (s, v) => s.DayStartHour = v),
            Bool("media_active", s => s.MediaActive, (s, v) => s.MediaActive = v),
            Bool("track_sites", s => s.TrackSites, (s, v) => s.TrackSites = v),
            Bool("track_docs", s => s.TrackDocs, (s, v) => s.TrackDocs = v),
            Bool("input_stats", s => s.InputStats, (s, v) => s.InputStats = v),
            Int("summary_hour", -1, 23, s => s.SummaryHour, (s, v) => s.SummaryHour = v),
            Day("last_summary", s => s.LastSummaryDay, (s, v) => s.LastSummaryDay = v),
            Bool("milestones_seeded", s => s.MilestonesSeeded, (s, v) => s.MilestonesSeeded = v),
            Int("year_review_shown", int.MinValue, int.MaxValue, s => s.YearReviewShown, (s, v) => s.YearReviewShown = v, v => v > 0),
            Int("ui_scale", 50, 300, s => s.UiScale, (s, v) => s.UiScale = v),
            Int("night_start", -1, 23, s => s.NightStart, (s, v) => s.NightStart = v),
            Int("night_end", 0, 23, s => s.NightEnd, (s, v) => s.NightEnd = v),
            Bool("chart_folded", s => s.ChartFolded, (s, v) => s.ChartFolded = v),
            Text("window", 80, s => s.WindowPlacement, (s, v) => s.WindowPlacement = v),
            Text("view", 40, s => s.LastView, (s, v) => s.LastView = v),
            Text("progress_size", 24, s => s.ProgressSize, (s, v) => s.ProgressSize = v),
            Int("game_level", 0, int.MaxValue, s => s.GameLevel, (s, v) => s.GameLevel = v, v => v > 0),
            Bool("celebrate", s => s.Celebrate, (s, v) => s.Celebrate = v),
            Look("game_color", s => s.GameColor, (s, v) => s.GameColor = v),
            Look("game_confetti", s => s.GameConfetti, (s, v) => s.GameConfetti = v),
            Look("game_frame", s => s.GameFrame, (s, v) => s.GameFrame = v),
            Look("game_title", s => s.GameTitle, (s, v) => s.GameTitle = v),
            Text("pause_until", 32, s => s.PauseUntil, (s, v) => s.PauseUntil = v),
            Int("break_reminder", 0, 600, s => s.BreakReminder, (s, v) => s.BreakReminder = v, v => v > 0),
            Bool("update_check", s => s.UpdateCheck, (s, v) => s.UpdateCheck = v),
            Text("update_notified", 40, s => s.UpdateNotified, (s, v) => s.UpdateNotified = v),
            Int("welcome", 0, 2, s => s.Welcome, (s, v) => s.Welcome = v, v => v > 0),
            Text("seen_version", 40, s => s.SeenVersion, (s, v) => s.SeenVersion = v),
            Bool("glance_hotkey", s => s.GlanceHotkey, (s, v) => s.GlanceHotkey = v),
            Int("title_months", 0, 120, s => s.TitleMonths, (s, v) => s.TitleMonths = v, v => v > 0),
            Bool("share_summary", s => s.ShareSummary, (s, v) => s.ShareSummary = v),
            Bool("spicy", s => s.SpicyOn, (s, v) => s.SpicyOn = v),
            Text("spicy_marks", 20000, s => s.SpicyMarks, (s, v) => s.SpicyMarks = v),
            Day("quests_from", s => s.QuestsFrom, (s, v) => s.QuestsFrom = v),
            Day("limits_from", s => s.LimitsFrom, (s, v) => s.LimitsFrom = v),
            Bool("notify_recap", s => s.NotifyRecap, (s, v) => s.NotifyRecap = v),
            Bool("notify_milestones", s => s.NotifyMilestones, (s, v) => s.NotifyMilestones = v),
            Bool("notify_game", s => s.NotifyGame, (s, v) => s.NotifyGame = v),
            Day("limit_badges_from", s => s.LimitBadgesFrom, (s, v) => s.LimitBadgesFrom = v),
            Int("fit_hours", 0, 1, s => s.FitHours ? 1 : 0, (s, v) => s.FitHours = v == 1, v => v == 0),
            Text("limits_shown", 8000, s => s.LimitsShown, (s, v) => s.LimitsShown = v),
        };

        // after SettingDefs, in this file: static fields are set in the order they are written
        static readonly Dictionary<string, SettingDef> SettingsByKey = MakeSettingsByKey();
        static Dictionary<string, SettingDef> MakeSettingsByKey()
        {
            var d = new Dictionary<string, SettingDef>(StringComparer.Ordinal);
            foreach (SettingDef s in SettingDefs) d.Add(s.Key, s);   // throws on a repeated key: caught by every test run
            return d;
        }

        /// <summary>Read one settings.ini line's key and value into _settings, or keep it for writing back when unknown.</summary>
        void ReadSetting(string k, string v)
        {
            int n;
            SettingDef def;
            if (k == "data_version") { if (int.TryParse(v, NumberStyles.Integer, Fmt.Inv, out n) && n > DataVersion) _readOnly = true; }
            else if (SettingsByKey.TryGetValue(k, out def)) def.Read(_settings, v);
            else if (_extraSettings.Count < 500) _extraSettings.Add(Clean(k) + "=" + Clean(v));
        }

        static string SettingsText(Settings s, List<string> extra)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("data_version=").Append(DataVersion.ToString(Fmt.Inv)).Append('\n');
            foreach (SettingDef d in SettingDefs)
            {
                string v = d.Write(s);
                if (v != null) sb.Append(d.Key).Append('=').Append(v).Append('\n');
            }
            foreach (string line in extra) sb.Append(line).Append('\n');   // from a newer build: kept, not understood
            return sb.ToString();
        }
    }
}
