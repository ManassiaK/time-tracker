using System;

namespace TimeTracker
{
    /// <summary>
    /// Every kind of per-day number in stats-YYYY-MM.tsv (day, key, value), in one place. Parts of a key are joined by
    /// <see cref="UsageStore.Sep"/> (shown here as |).
    /// The rule that keeps versions compatible: a new kind of number is a new key. Older builds load keys they don't know
    /// and write them back as they were, so no DataVersion change is needed. Deleting an app's data removes every key with
    /// |exe| inside or |exe at the end (UsageStore.DeleteUsage), so put the exe in its own part.
    /// </summary>
    public static class StatKeys
    {
        public const string On = "on";              // seconds the PC was on with the tracker running, whatever you did
        public const string Site = "site";          // site|exe|name: seconds on a website, from the address bar or the tab title (CoreSites.cs)
        public const string Doc = "doc";            // doc|exe|name: seconds on a document, from window titles
        public const string TitleFlag = "tf";       // tf|exe|flag: seconds with a title flag (Extract.TitleFlags), for badges
        public const string Screen = "scr";         // scr|exe: seconds the app showed on another screen (2026.12.3.6)
        public const string Call = "call";          // call|exe: seconds the app had the microphone or camera while you were there (2026.12.3.10)
        public const string Sound = "aud";          // aud|exe: seconds the app played sound while another was in front (2026.12.3.10)
        public const string Project = "prj";        // prj|exe|name: seconds in a project: an editor's workspace, or a file's folder, from the title (after 2026.12.12)

        // keyboard and mouse counts (Insights > Keyboard & mouse), all starting with "in."
        public const string Input = "in.";
        public const string Keys = "in.keys", LeftClicks = "in.lc", RightClicks = "in.rc", MiddleClicks = "in.mc";
        public const string Scrolls = "in.scroll", MouseMm = "in.mm";
        public const string KeyCode = "in.vk";      // in.vk|code: presses of one virtual key
        public const string Heat = "in.heat";       // in.heat|cell: clicks in one cell of the screen
        public const string AppKeys = "in.ak";      // in.ak|exe: keys pressed in one app
        public const string AppClicks = "in.ac";    // in.ac|exe: clicks in one app

        /// <summary>A key made of a kind and its parts: Of(Site, "chrome.exe", "GitHub") = site|chrome.exe|GitHub.</summary>
        public static string Of(string kind, params string[] parts)
        {
            return parts.Length == 0 ? kind : kind + UsageStore.Sep + string.Join(UsageStore.Sep.ToString(), parts);
        }

        /// <summary>The prefix of every key of a kind that has parts: kind|.</summary>
        public static string Prefix(string kind) { return kind + UsageStore.Sep; }
    }
}
