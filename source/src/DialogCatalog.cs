using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>One row of <see cref="DialogCatalog"/>: a dialog, or a menu item that does something else.</summary>
    public sealed class CatalogEntry
    {
        public string Id;                  // the dialog's id: MainForm.Open(id), and the picture "dlg-<id>" in shots/look
        public string Menu;                // "Insights", "Tools", or null (opened from somewhere else)
        public string Text;                // the menu text (&& shows &)
        public Func<MainForm, Form> Make;  // makes the dialog; null for an item that runs an action instead
        public Action<MainForm> Run;       // that action
        public Type Type;                  // the dialog's class (a page finds its row, and so its group, from it)
        public string Group;               // the group of pages it shares one menu item and a pill switch with, or null
        public string Tab;                 // its label in that switch (a pill: & shows &)
        public bool Separator;             // a line above the item in its menu
        public bool Shot = true;           // shots/look takes a picture of it (off where a view of its own covers it)
        public int MaxWidth;               // the page gets no wider than this (96-DPI px; 0: as wide as its card), see FormWidth
        public Func<bool> Hidden;          // its menu leaves it out while this is true (asked when the window is built); null: never
    }

    /// <summary>A few related pages under one menu item; each page shows a pill switch to the others (DialogPage).</summary>
    public sealed class CatalogGroup
    {
        public string Id;
        public string Text;        // the menu text: the name and what is in it
        public bool Separator;     // a line above it in its menu
    }

    /// <summary>
    /// Every dialog that opens once (as a page of the main window; opening it again brings it to the top) and every item of the footer menus, in menu
    /// order. A new dialog is one row here (plus a README line): the menus, <c>MainForm.Open(id)</c>, the UI tests and the
    /// shots/look pictures all read this list. Not in it: dialogs that need an argument (AppDialog) and
    /// Settings (it has its own button). A UI test fails for a DialogBase subclass that is in neither.
    /// </summary>
    public static class DialogCatalog
    {
        static CatalogEntry D<T>(string id, string menu, string text, Func<MainForm, T> make) where T : Form
        {
            return new CatalogEntry { Id = id, Menu = menu, Text = text, Make = f => make(f), Type = typeof(T) };
        }
        static CatalogEntry Sep(CatalogEntry e) { e.Separator = true; return e; }
        static CatalogEntry NoShot(CatalogEntry e) { e.Shot = false; return e; }
        static CatalogEntry HiddenWhile(Func<bool> hidden, CatalogEntry e) { e.Hidden = hidden; return e; }
        static CatalogEntry Form(CatalogEntry e) { e.MaxWidth = FormWidth; return e; }
        static CatalogEntry In(string group, string tab, CatalogEntry e) { e.Group = group; e.Tab = tab; return e; }

        /// <summary>The widest a page of settings or fields gets, in 96-DPI pixels: a switch or a value stays near the words it belongs
        /// to, as on Google's own settings pages. Charts, lists and the calendar use the whole card.</summary>
        public const int FormWidth = 760;

        /// <summary>The widest a dialog of this class gets as a page (96-DPI px), 0 for as wide as its card.</summary>
        public static int MaxWidthOf(Type t)
        {
            if (t == typeof(SettingsDialog)) return FormWidth;   // not in the catalog: the rail has it
            CatalogEntry e = ForType(t);
            return e != null ? e.MaxWidth : 0;
        }

        /// <summary>The Insights groups, in menu order: one item each, opening the page last used in it.</summary>
        public static readonly CatalogGroup[] Groups =
        {
            new CatalogGroup { Id = "time", Text = "Over time: calendar, trends, rhythm" },
            new CatalogGroup { Id = "where", Text = "Where it goes: sites, games, screens, calls" },
            new CatalogGroup { Id = "habits", Text = "Habits: records, breaks, keyboard" },
        };

        public static readonly CatalogEntry[] All =
        {
            In("time", "Calendar", D("calendar", "Insights", "Calendar", f => new CalendarDialog(f))),
            In("time", "Trends", D("trends", "Insights", "Trends", f => new TrendsDialog(f))),
            In("time", "Rhythm", D("rhythm", "Insights", "Rhythm", f => new RhythmDialog(f))),
            In("where", "Sites & docs", D("sites", "Insights", "Sites && docs", f => new SitesDialog(f))),
            In("where", "Games", D("games", "Insights", "Games", f => new GamesDialog(f))),
            In("where", "Other screens", D("screens", "Insights", "Other screens", f => new ScreensDialog(f))),
            In("where", "Calls & sound", D("calls", "Insights", "Calls && sound", f => new CallsDialog(f))),
            In("habits", "Records", D("records", "Insights", "Records && streaks", f => new RecordsDialog(f))),
            In("habits", "Breaks", D("breaks", "Insights", "Breaks", f => new BreaksDialog(f))),
            In("habits", "Keyboard & mouse", D("input", "Insights", "Keyboard && mouse", f => new InputDialog(f))),
            Sep(D("search", "Insights", "Search titles", f => new SearchDialog(f))),
            D("reports", "Insights", "Reports", f => new ReportDialog(f)),   // a day, week, month or year; print; the year in review

            Form(D("focus", "Tools", "Focus session", f => new FocusDialog(f))),
            Form(D("limits", "Tools", "Daily limits", f => new LimitsDialog(f))),
            Form(D("rules", "Tools", "Title rules", f => new RulesDialog(f))),
            HiddenWhile(() => PhoneLink.Relay.Length == 0, Form(D("phone", "Tools", "Phone", f => new PhoneDialog(f)))),   // nothing to set up while the exe knows no relay
            Sep(Form(D("whatsnew", "Tools", "What's new", f => new WhatsNewDialog(f)))),

            D("rewards", null, "Rewards", f => new RewardsDialog(f)),   // from Progress
            Form(D("backups", null, "Backups", f => new BackupsDialog(f))),   // from Settings > Data, with export, the data folder and delete all
        };

        /// <summary>The dialog with this id, or null.</summary>
        public static CatalogEntry Find(string id)
        {
            foreach (CatalogEntry e in All) if (e.Id == id) return e;
            return null;
        }

        /// <summary>The row of a dialog class, or null (AppDialog, Settings...).</summary>
        public static CatalogEntry ForType(Type t)
        {
            foreach (CatalogEntry e in All) if (e.Type == t) return e;
            return null;
        }

        public static CatalogGroup FindGroup(string id)
        {
            foreach (CatalogGroup g in Groups) if (g.Id == id) return g;
            return null;
        }

        /// <summary>The pages of a group, in switch order.</summary>
        public static List<CatalogEntry> Members(string group)
        {
            var l = new List<CatalogEntry>();
            foreach (CatalogEntry e in All) if (e.Group == group) l.Add(e);
            return l;
        }

        // the page last shown in each group, for this session: its menu item goes back there
        static readonly Dictionary<string, string> _last = new Dictionary<string, string>();

        /// <summary>Remember that a page of a group was shown.</summary>
        public static void Shown(CatalogEntry e) { if (e != null && e.Group != null) _last[e.Group] = e.Id; }

        /// <summary>The page a group's menu item opens: the last one shown, or its first.</summary>
        public static CatalogEntry LastOf(string group)
        {
            string id;
            CatalogEntry e = _last.TryGetValue(group, out id) ? Find(id) : null;
            return e ?? Members(group)[0];
        }
    }
}
