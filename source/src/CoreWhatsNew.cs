using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>One release in a sentence or two: what the person using it will notice.</summary>
    public sealed class WhatsNewEntry
    {
        public string Version, Summary;
    }

    /// <summary>
    /// The short version of each release, newest first. CHANGELOG.md has every detail; this is what the app itself says
    /// after an update (one tray notification, and Tools > What's new). Each summary fits a notification: at most
    /// <see cref="MaxSummary"/> characters, plain words, the one or two things worth knowing.
    /// A row with the version "" is written ahead for the next release: the <c>release</c> skill gives it its version
    /// (a test fails while the newest version in CHANGELOG.md has no row here).
    /// </summary>
    public static class WhatsNew
    {
        public const int MaxSummary = 200;

        static WhatsNewEntry E(string version, string summary) { return new WhatsNewEntry { Version = version, Summary = summary }; }

        public static readonly WhatsNewEntry[] All =
        {
            E("2026.12.27.4", "No more flashes: pages fade evenly into each other without a black blink, and the window appears once all of it is drawn. Games opens faster."),
            E("2026.12.27.3", "Tidier everywhere: a big window keeps everything in one column in the middle, questions are a card in the app's own look, and a click anywhere on a row in Settings turns its switch."),
            E("2026.12.27.2", "Smoother and rounder: pages fade straight into each other and open faster, and every button in a group is a round pill. The welcome's button no longer covers a switch."),
            E("2026.12.27", "Six badges go one tier higher, for when you are through with them: Big Day, Keyboard Warrior, Juggler, XP Olympian, App-habet and Quest Tourist."),
            E("2026.12.26", "See your time on your phone: Tools > Phone shows a code to scan. It is off until you set it up, and only your phone can read what is sent. RPG Maker games go by their own name."),
            E("2026.12.23", "Moving the mouse over the app list no longer pops up a card. An app's hours milestone is in its details: double-click the app."),
            E("2026.12.22.2", "The day's chart fits the hours you used, the app looks and moves more like Google's, and setup is new: from now on \"Update now\" does the whole update in one click."),
            E("2026.12.22", "A round of fixes: restoring a backup is all or nothing, a late quest swap gives one you can still do, and today's report compares with yesterday at this time."),
            E("2026.12.20.7", "Simpler daily quests: one for play, a break and a habit, with no Work or focus quests. Each has its own picture, and you can swap one a day on Progress."),
            E("2026.12.20.6", "Fixed: the round and outlined buttons, such as Back and the arrows beside the day, showed scraps of other parts of the window around them."),
            E("2026.12.20.5", "A new look, after Google's apps: Google's font, rounded cards and a bar on the left to get around. And every badge now has a hand-drawn picture of its own."),
            E("2026.12.20.4", "Websites now show their own icons, and apps sharper ones that stay after you uninstall them. Time Tracker also knows hundreds more programs and websites by name."),
            E("2026.12.20.3", "Time Tracker is lighter in the background: two minutes after you close the window, it gives the window's memory back to Windows. Task Manager shows less than half of what it did."),
            E("2026.12.20.2", "Settings > Data now says it plainly: forgetting old window titles never takes away your time per website, which is kept for good like your time per app."),
            E("2026.12.20", "Your data is safer: deleting data saves a copy first, and backups now go back a year (one a week, then one a month). Saves are flushed to the disk."),
            E("2026.12.19", "Settings > Data > Summary for other apps saves your time per game, app, project and website to a file three times a day, for a program of your own to read. Nothing is sent."),
            E("2026.12.17.3", "Hover over anything on your player card in Progress: a badge shows its tiers and progress, the level ring your XP, the streak your freezes."),
            E("2026.12.17.2", "Closing the window no longer shows a notification that Time Tracker is still running. It goes on counting from the tray as before."),
            E("2026.12.17", "Progress has more room for your badges: the quests are one small row, and they and the rewards slide away as you scroll. Your player card shows your newest badges."),
            E("2026.12.16", "Websites are now read from the address bar in Chrome and Edge, so far fewer end up under \"Other sites\". Pages in Chrome's Incognito windows are left out again."),
            E("2026.12.15.2", "A new badge now tells its story: its medal, what it was for, how long it took and what comes next. Progress lists the badges you earned last."),
            E("2026.12.15", "A livelier look: the day's total on a card in the colours of what you spent most time on, rounder chart bars, and app icons on coloured tiles."),
            E("2026.12.13.2", "A tidier look: slim scrollbars in place of the wide Windows ones, and the same arrow on every button, list and menu."),
            E("2026.12.13", "\"Update available\" now opens Settings on the tab with \"Update now\". With years of history the app starts several times faster and uses much less memory."),
            E("2026.12.12.2", "Limits for weekdays, weekends and websites, shown in the app list; a page for each category; a day's chart in quarter hours; time per project on Sites & docs."),
            E("2026.12.12", "Ctrl+Alt+T can open the quick look at today from any app (Settings > General), a focus session shows its time left in the header, and the Calendar can show any category."),
            E("2026.12.10", "A game whose file and folder say nothing about it is now named from Steam's own records, the Apps list, or its window title."),
            E("2026.12.9","Two games whose program file is just game.exe no longer share one entry: each is its own app, with its own icon and time."),
            E("2026.12.8.2","Insights is now a few pages with a switch on top, app details opens on an overview of the app, and one Reports page covers a day, week, month or year."),
            E("2026.12.8", "Starting with Windows now always stays quietly in the tray: the window no longer pops up when you sign in."),
            E("2026.12.7", "Far more apps sort themselves into a category, so little is left in Other. " +
                           "Tools > What's new now shows what each update changed."),
            E("2026.12.5.7", "Games whose file is just \"game.exe\" or \"launcher.exe\" are now named after the folder they are installed in."),
            E("2026.12.5.6", "When a newer version is out, \"Update available\" stays at the bottom of the window until you update."),
            E("2026.12.5.5", "One window: Progress, every Insights and Tools page, Settings and an app's details open inside " +
                             "the main window. Back or Esc returns."),
            E("2026.12.5.3", "Safer updates: an update is only offered when it carries Time Tracker's own signature."),
            E("2026.12.5", "Lighter on the disk: your time is saved once a minute instead of every 10 seconds."),
            E("2026.12.4.12", "12 new badges, for other screens, calls, background sound and more."),
            E("2026.12.4.11", "A day with the PC off no longer breaks your streak or uses a freeze."),
            E("2026.12.4.10", "Rounded buttons and boxes, Settings in four tabs, a shorter Insights menu and a welcome for new installs."),
        };

        /// <summary>The releases after <paramref name="seen"/> up to <paramref name="current"/>, newest first (rows
        /// without a version yet are left out). A <paramref name="seen"/> that is empty or not a version gives only
        /// the current version's row.</summary>
        public static List<WhatsNewEntry> Since(string seen, string current)
        {
            var r = new List<WhatsNewEntry>();
            if (string.IsNullOrEmpty(current)) return r;
            bool known = !string.IsNullOrEmpty(seen) && Updates.Compare(seen, "0.0") > 0;
            foreach (WhatsNewEntry e in All)
            {
                if (e.Version.Length == 0 || Updates.Compare(e.Version, current) > 0) continue;
                if (known ? Updates.Compare(e.Version, seen) > 0 : e.Version == current) r.Add(e);
            }
            return r;
        }

        /// <summary>Every released row up to this version, newest first (all of them for a build without a version).</summary>
        public static List<WhatsNewEntry> UpTo(string current)
        {
            var r = new List<WhatsNewEntry>();
            foreach (WhatsNewEntry e in All)
                if (e.Version.Length > 0 && (string.IsNullOrEmpty(current) || Updates.Compare(e.Version, current) <= 0)) r.Add(e);
            return r;
        }
    }

    public sealed partial class Service
    {
        /// <summary>The releases the What's new page lists: this version and the ones before it, newest first.</summary>
        public List<WhatsNewEntry> WhatsNewList() { return WhatsNew.UpTo(CurrentVersion); }

        /// <summary>Once after an update: what the new version brought, in a sentence. The version last seen is kept in
        /// settings.ini (<c>seen_version</c>). A new install says nothing (the welcome covers it), and so does going
        /// back to an older version.</summary>
        Notice WhatsNewNotice(DateTime now)
        {
            string v = CurrentVersion, seen = _store.GetSettings().SeenVersion ?? "";
            if (string.IsNullOrEmpty(v) || seen == v || _store.ReadOnly) return null;
            _store.EditSettings(s => s.SeenVersion = v);
            _store.Save();
            if (seen.Length == 0)
            {
                // the first build that keeps this: an update only if there was tracked time before today
                string first = _store.FirstDay();
                if (first == null || string.CompareOrdinal(first, Fmt.Iso(Today)) >= 0) return null;
            }
            else if (Updates.Compare(v, seen) <= 0) return null;
            List<WhatsNewEntry> news = WhatsNew.Since(seen, v);
            if (news.Count == 0) return null;
            return new Notice
            {
                Kind = "whatsnew", Title = "Time Tracker was updated to " + v,
                Text = news[0].Summary + (news.Count > 1 ? " (and " + (news.Count - 1) + " more: click to read)" : "")
            };
        }
    }
}
