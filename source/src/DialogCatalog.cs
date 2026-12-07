using System;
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
        public string Sub;                 // the side menu it sits in ("More"), or null for the menu itself
        public bool Separator;             // a line above the item in its menu (for a side menu's first item: above the side menu)
        public bool Shot = true;           // shots/look takes a picture of it (off where a view of its own covers it)
    }

    /// <summary>
    /// Every dialog that opens once (as a page of the main window; opening it again brings it to the top) and every item of the footer menus, in menu
    /// order. A new dialog is one row here (plus a README line): the menus, <c>MainForm.Open(id)</c>, the UI tests and the
    /// shots/look pictures all read this list. Not in it: dialogs that need an argument (AppDialog, RecapDialog) and
    /// Settings (it has its own button). A UI test fails for a DialogBase subclass that is in neither.
    /// </summary>
    public static class DialogCatalog
    {
        static CatalogEntry D(string id, string menu, string text, Func<MainForm, Form> make)
        {
            return new CatalogEntry { Id = id, Menu = menu, Text = text, Make = make };
        }
        static CatalogEntry A(string menu, string text, Action<MainForm> run)
        {
            return new CatalogEntry { Menu = menu, Text = text, Run = run, Shot = false };
        }
        static CatalogEntry Sep(CatalogEntry e) { e.Separator = true; return e; }
        static CatalogEntry NoShot(CatalogEntry e) { e.Shot = false; return e; }
        static CatalogEntry More(CatalogEntry e) { e.Sub = "More"; return e; }   // the less used windows share one side menu

        public static readonly CatalogEntry[] All =
        {
            new CatalogEntry { Id = "progress", Menu = "Insights", Text = "Progress && badges", Run = f => f.ShowProgress(), Shot = false },   // a page of the main window, not a dialog
            D("records", "Insights", "Records && streaks", f => new RecordsDialog(f)),
            D("calendar", "Insights", "Calendar", f => new CalendarDialog(f)),
            D("trends", "Insights", "Trends", f => new TrendsDialog(f)),
            Sep(D("games", "Insights", "Games", f => new GamesDialog(f))),
            D("sites", "Insights", "Sites && docs", f => new SitesDialog(f)),
            D("input", "Insights", "Keyboard && mouse", f => new InputDialog(f)),
            D("search", "Insights", "Search titles…", f => new SearchDialog(f)),
            Sep(More(D("rhythm", "Insights", "Rhythm", f => new RhythmDialog(f)))),
            More(D("breaks", "Insights", "Breaks", f => new BreaksDialog(f))),
            More(D("screens", "Insights", "Other screens", f => new ScreensDialog(f))),
            More(D("calls", "Insights", "Calls && sound", f => new CallsDialog(f))),
            D("reports", "Insights", "Reports…", f => new ReportDialog(f)),   // the printable report and the year in review

            D("focus", "Tools", "Focus session…", f => new FocusDialog(f)),
            D("limits", "Tools", "Daily limits…", f => new LimitsDialog(f)),
            D("rules", "Tools", "Title rules…", f => new RulesDialog(f)),
            Sep(A("Tools", "Export CSV…", f => f.ExportCsv(f))),
            D("backups", "Tools", "Backups…", f => new BackupsDialog(f)),
            A("Tools", "Open data folder", f => f.OpenDataFolder()),
            Sep(D("whatsnew", "Tools", "What's new", f => new WhatsNewDialog(f))),

            D("rewards", null, "Rewards", f => new RewardsDialog(f)),   // from Progress
        };

        /// <summary>The dialog with this id, or null.</summary>
        public static CatalogEntry Find(string id)
        {
            foreach (CatalogEntry e in All) if (e.Id == id) return e;
            return null;
        }
    }
}
