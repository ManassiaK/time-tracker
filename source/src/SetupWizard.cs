using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>The setup's window: one card on which its pages (<see cref="StepPage"/>) follow each other, sliding as the app's own do. They
    /// are <c>install</c> (a first install, or an update), <c>installed</c> (this version or a newer one is there already), <c>working</c>,
    /// <c>ready</c>, <c>remove</c>, <c>removed</c>, <c>missing</c> and <c>failed</c>. The work is <see cref="Installer"/>'s, on a
    /// thread of its own.</summary>
    public sealed class SetupWizard : Form
    {
        public const string Caption = "Time Tracker Setup";

        readonly SetupPaths _p;
        readonly string _old;           // the version installed when it opened, or null
        readonly DataFolder _data;      // the tracked time on this PC, or null
        readonly string _extraCopies;   // the folder with the extra backups, as Settings has it, or null
        readonly bool _direct;          // from Settings' "Update now": straight on, and back into the program
        readonly CardPanel _card;
        StepPage _page;
        DataFolder _bring;
        bool _deleteOnClose;

        /// <summary>The page that shows, by name, and its blocks and buttons.</summary>
        public string Page { get; private set; }
        public List<BlockRow> Rows { get { return _page.Rows; } }
        public Button Primary { get { return _page.Primary; } }
        public Button Other { get { return _page.Other; } }
        public Toggle Desktop, Autostart, DeleteData;
        /// <summary>The buttons on the blocks: tracked time from another PC, the way to the removal, installing over the same or a newer version.</summary>
        public Button Bring, Remove, Again;

        /// <summary>Starts the program with these arguments, opens a folder or page, and asks for a folder; the tests have their own.</summary>
        public Action<string, string> Start = (exe, args) => { Process.Start(exe, args).Dispose(); };
        public Action<string> Open = what => { using (Process.Start(what)) { } };
        public Func<IWin32Window, string> PickFolder = AskFolder;

        /// <summary>The size in percent this window can have on a screen with this much room: the size the app is set to, or less.</summary>
        public static int Fit(int percent, double dpi, Size room)
        {
            // its frame is about 16 x 39 at 96 DPI and doesn't grow with the setting
            double w = (room.Width / dpi - 16) / StepPage.WidthPx, h = (room.Height / dpi - 39) / StepPage.HeightPx;
            return Math.Max(60, Math.Min(percent, (int)Math.Floor(100 * Math.Min(w, h))));
        }

        /// <param name="mode">What <see cref="Installer.Mode"/> says: install, update or uninstall.</param>
        public SetupWizard(SetupPaths paths, string mode)
        {
            _p = paths;
            _old = Installer.InstalledVersion(_p);
            _data = DataFolder.Look(_p.DataDir);
            string copies = DataFolder.Setting(_p.DataDir, "backup_copy");   // looked at only when it is needed: a network drive that is gone takes seconds
            try { if (!string.IsNullOrEmpty(copies)) _extraCopies = Path.Combine(copies, UsageStore.CopyFolderName); }
            catch (ArgumentException) { }   // not a path
            _direct = mode == "update" && _old != null && (_p.Loose || Updates.Compare(_p.Version, _old) > 0);

            AutoScaleMode = AutoScaleMode.None;
            Text = Caption;
            Font = Theme.Base;
            BackColor = Theme.Window;
            ForeColor = Theme.Fg;
            try { Icon = AppIcon.Make(32); } catch { }
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = StepPage.ClientSizePx;
            _card = StepPage.Card();
            Controls.Add(_card);
            HandleCreated += delegate { Theme.DarkTitleBar(Handle, Theme.Window); };
            FormClosed += delegate { if (_deleteOnClose) Installer.DeleteAfterExit(_p); };

            if (mode == "uninstall") ShowRemove(Way.Top, false);
            else if (_direct) { ShowWorking("Updating", KeptText); Shown += delegate { DoInstall(File.Exists(_p.DesktopLink), StartsWithWindows()); }; }
            else ShowStart(Way.Top);
        }

        const string KeptText = "Your tracked time and settings stay.";

        bool StartsWithWindows() { return _p.Real && WinPlatform.AutostartEnabled(); }

        static string AskFolder(IWin32Window owner)
        {
            using (var dlg = new FolderBrowserDialog { ShowNewFolderButton = false, Description = "Pick a Time Tracker backup, the folder your backups are in, or a copy of the data folder from your other PC." })
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.SelectedPath : null;
        }

        /// <summary>Goes to another page: <paramref name="fill"/> adds its blocks and buttons.</summary>
        void Turn(Way way, string page, string icon, string heading, string text, Action fill)
        {
            PageFade fade = PageFade.Begin(this, _card.Bounds, way);
            StepPage old = _page;
            Page = page;
            _busyBlock = null;
            Desktop = Autostart = DeleteData = null;
            Bring = Remove = Again = null;
            _page = new StepPage(_card, icon, heading, text);
            fill();
            _page.Done();
            _card.Controls.Add(_page);
            if (old != null) { _card.Controls.Remove(old); old.Dispose(); }
            AcceptButton = Primary;
            if (fade != null) fade.Go(_card.Bounds, _page);
            if (Primary != null) Primary.Select();
        }

        static Toggle Switch(bool on) { return new Toggle { Checked = on }; }

        void Row(string title, string text, Control widget, string icon = null) { _page.Row(title, text, widget, icon); }

        void Buttons(string primary, Action go, string other, Action back)
        {
            _page.Primary = UI.MakeButton(primary, delegate { go(); }, true);
            if (other != null) _page.Other = UI.MakeButton(other, delegate { back(); }, false);
        }

        static Button RowButton(string text, Action go) { return UI.MakeButton(text, delegate { go(); }, false); }

        // Esc is the button beside the filled one; a page without one just closes
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key != Keys.Escape || _busy) return base.ProcessCmdKey(ref msg, key);
            if (Other != null) Other.PerformClick(); else Close();
            return true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Primary != null) Primary.Select();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;   // halfway it would leave neither the old nor the new
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _poll != null) _poll.Dispose();
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------ the first page
        void ShowStart(Way way)
        {
            if (_old != null && Updates.Compare(_p.Version, _old) <= 0) ShowInstalled(way); else ShowInstall(way);
        }

        void ShowInstall(Way way)
        {
            bool update = _old != null;
            Turn(way, "install", "schedule", update ? "Update Time Tracker" : "Install Time Tracker",
                 update ? (_old == "" ? "To version " : "From " + _old + " to ") + _p.Version + ". " + KeptText
                        : "See how long you use each program. Everything it records stays on this PC, unless you set up the phone view.", delegate
            {
                Desktop = Switch(!update || File.Exists(_p.DesktopLink));
                Autostart = Switch(!update || StartsWithWindows());
                Row("Desktop shortcut", "It is in the Start menu too.", Desktop);
                Row("Start with Windows", "Quietly, next to the clock, so no time is missed.", Autostart);
                if (update) RemoveRow();
                else if (_data != null)
                    Row("Your tracked time is still here", _data.Newer ? "A newer version saved it, so this one can only read it." : _data.Say(_p.Today) + ". It carries on from there.", null);
                else
                {
                    Bring = RowButton("Choose\u2026", ChooseData);
                    Row("Coming from another PC?", "Bring your tracked time along.", Bring);
                }
                _page.Foot("Version " + _p.Version + ". No administrator rights needed.", "For you only, in\n" + _p.AppDir);
                Buttons(update ? "Update" : "Install", delegate { DoInstall(Desktop.Checked, Autostart.Checked); }, "Cancel", Close);
            });
        }

        /// <summary>This version is there already, or a newer one: open it, install over it, or remove it.</summary>
        void ShowInstalled(Way way)
        {
            bool same = Updates.Compare(_p.Version, _old) == 0;
            Turn(way, "installed", "schedule", same ? "Already installed" : "A newer version is here",
                 same ? "Version " + _old + " is on this PC." : "This PC has version " + _old + ". This setup file is the older " + _p.Version + ".", delegate
            {
                Again = RowButton(same ? "Install again" : "Go back", delegate { DoInstall(File.Exists(_p.DesktopLink), StartsWithWindows()); });
                if (same) Row("Something not working?", "Put every piece in place again.", Again);
                else Row("Go back to " + _p.Version, "Your tracked time stays.", Again);
                RemoveRow();
                Buttons("Open Time Tracker", OpenProgram, "Close", Close);
            });
        }

        void RemoveRow()
        {
            Remove = RowButton("Remove\u2026", delegate { ShowRemove(Way.Forward, true); });
            Row("Remove Time Tracker", "Your tracked time can stay.", Remove);
        }

        void ChooseData()
        {
            string dir = PickFolder(this);
            if (dir == null) return;
            Cursor = Cursors.WaitCursor;
            DataFolder d;
            try { d = DataFolder.Find(dir); } finally { Cursor = Cursors.Default; }
            _bring = d != null && !d.Newer ? d : null;
            _page.Rows.Find(r => r.Widget == Bring).SetText(_bring != null ? _bring.Say(_p.Today) : d == null ? "No Time Tracker data in that folder." : "A newer Time Tracker saved it. Get the newest setup file first.",
                                                            _bring != null ? Theme.Muted : Theme.Bad);
            Bring.Text = _bring == null ? "Choose\u2026" : "Change\u2026";
            _page.Stack();
        }

        // ------------------------------------------------------------ working
        sealed class Step { public string Text; public double Part; }
        readonly List<Step> _steps = new List<Step>();   // both threads: under its own lock
        volatile bool _finished;
        volatile Exception _problem;
        bool _busy;
        BusyBlock _busyBlock;
        System.Windows.Forms.Timer _poll;
        Action _then;

        void ShowWorking(string heading, string text)
        {
            Turn(Way.Forward, "working", "schedule", heading, text, delegate { _page.Instead = _busyBlock = new BusyBlock { Text = "Getting ready" }; });
        }

        /// <summary>Does the work on a thread of its own (closing a running copy can take seconds) while its page shows how far it is,
        /// then goes on once the bar is full.</summary>
        void Work(Action<SetupRun> job, Action<SetupRun> done, Action<SetupRun, string> failed)
        {
            var run = new SetupRun { At = (text, part) => { lock (_steps) _steps.Add(new Step { Text = text, Part = part }); } };
            lock (_steps) _steps.Clear();
            _finished = false; _problem = null; _busy = true;
            _then = delegate
            {
                Exception ex = _problem;
                if (ex == null) { done(run); return; }
                if (!(ex is UserException)) Log.Error("setup failed", ex);
                failed(run, ex.Message);
            };
            if (_poll == null) { _poll = new System.Windows.Forms.Timer { Interval = 30 }; _poll.Tick += delegate { Poll(); }; }
            _poll.Start();
            var t = new Thread(delegate()
            {
                try { job(run); } catch (Exception ex) { _problem = ex; }
                _finished = true;
            }) { Name = "setup" };
            t.SetApartmentState(ApartmentState.STA);   // what Windows' shell wants for shortcuts and the Recycle Bin
            t.Start();
        }

        void Poll()
        {
            if (PageFade.Current != null) return;   // the bar begins to fill once the page is in place
            Step now = null;
            double to = 0;
            lock (_steps) foreach (Step s in _steps)
            {
                to = s.Part;
                if (now == null || s.Part <= _busyBlock.Part + 0.02) now = s;   // each step is named as the bar gets there
            }
            _busyBlock.To(_finished && _problem == null ? 1 : to);
            if (now != null) _busyBlock.Say(now.Text);
            if (!_finished || (_problem == null && _busyBlock.Part < 0.99)) return;
            _poll.Stop();
            _busy = false;
            _then();
        }

        // ------------------------------------------------------------ install
        void DoInstall(bool desktop, bool autostart)
        {
            if (Page != "working") ShowWorking(_old != null && Updates.Compare(_p.Version, _old) > 0 ? "Updating" : "Installing", _old == null ? "This takes a moment." : KeptText);
            DataFolder bring = _data == null ? _bring : null;
            Work(run => Installer.Install(_p, desktop, autostart, bring, run), run => Installed(run, desktop), (run, message) =>
            {
                // the copy that was closed for this goes on counting
                bool back = false;
                if (run.Ran != null && File.Exists(run.Ran)) try { Start(run.Ran, "--minimized"); back = true; } catch (Exception ex) { Log.Error("starting the old copy again failed", ex); }
                ShowFailed(message, back ? "Time Tracker runs on as before." : "Your tracked time is as it was.", delegate { DoInstall(desktop, autostart); });
            });
        }

        void Installed(SetupRun run, bool desktop)
        {
            bool older = Installer.OlderCopyRuns(_p);
            if (_direct && run.Warning == null && !older) { OpenProgram(); return; }
            // it was counting when the setup closed it: go on at once, not only when someone clicks here
            bool counts = false;
            if (run.Ran != null && !older) try { Start(_p.Exe, "--minimized"); counts = true; } catch (Exception ex) { Log.Error("starting the new copy failed", ex); }
            ShowReady(run, desktop, older, counts);
        }

        void ShowReady(SetupRun run, bool desktop, bool older, bool counts)
        {
            List<WhatsNewEntry> news = _old != null && !older && run.Warning == null ? WhatsNew.Since(_old, _p.Version) : new List<WhatsNewEntry>();
            Turn(Way.Forward, "ready", "check", _old != null && Updates.Compare(_p.Version, _old) >= 0 ? "Up to date" : "Ready",
                 _old != null ? "Version " + _p.Version + " is installed." + (counts ? " Time Tracker is counting again." : "")
                              : counts ? "It is counting in the background already." : "Open it once, and it keeps counting in the background.", delegate
            {
                if (older) Row("An older Time Tracker still runs", "Quit it from its tray icon (right-click > Quit), then open the new one.", null, "warning");
                if (run.Warning != null) Row("One thing didn't work", run.Warning, null, "warning");
                foreach (WhatsNewEntry e in news)
                    if (Rows.Count < 3) Row(Rows.Count == 0 ? "What's new" : "New in " + e.Version, e.Summary, null);
                if (news.Count == 0)
                {
                    Row("Look next to the clock", "Its icon has today's numbers. Windows may hide it behind the small arrow: drag it out.", null, "schedule");
                    Row("Open the window", desktop ? "From the desktop, or the Start menu." : "From the Start menu.", null, "bar_chart");
                    if (Rows.Count < 4) Row("Changed your mind?", "Settings > General > Uninstall Time Tracker.", null, "delete");
                }
                Buttons("Open Time Tracker", OpenProgram, "Close", Close);
            });
        }

        /// <summary>Opens the installed program and ends the setup. A copy that runs already comes forward.</summary>
        void OpenProgram()
        {
            try { Start(_p.Exe, ""); }
            catch (Exception ex)
            {
                Log.Error("opening the program failed", ex);
                ShowFailed(ex.Message, "Time Tracker is installed, but Windows would not open it.", OpenProgram);
                return;
            }
            Close();
        }

        // ------------------------------------------------------------ something went wrong
        void ShowFailed(string message, string text, Action again)
        {
            Turn(Way.Forward, "failed", "error", "That didn't work", text, delegate
            {
                Row("What happened", message, null);
                Buttons("Try again", again, "Close", Close);
            });
        }

        /// <summary>An error nothing here expected (Program's handler).</summary>
        public void Broke(Exception ex)
        {
            Log.Error("setup error", ex);
            if (IsDisposed || _busy) return;
            try { Turn(Way.Forward, "failed", "error", "That didn't work", "Close the setup and open it again.", delegate { Row("What happened", ex.Message, null); Buttons("Close", Close, null, null); }); }
            catch (Exception ex2) { Log.Error("showing the error failed", ex2); }
        }

        // ------------------------------------------------------------ remove
        void ShowRemove(Way way, bool canGoBack)
        {
            if (_old == null)
            {
                Turn(way, "missing", "schedule", "Not installed", "There is nothing to remove on this PC.", delegate { WebRow(); Buttons("Close", Close, null, null); });
                return;
            }
            Turn(way, "remove", "delete", "Remove Time Tracker", "The program and its shortcuts go." + (_data != null ? " Your tracked time stays, unless you choose otherwise." : ""), delegate
            {
                if (Directory.Exists(_p.DataDir))
                {
                    DeleteData = Switch(false);
                    if (_data != null) Row("Also delete my tracked time", _data.Say(_p.Today) + ", to the Recycle Bin.", DeleteData);
                    else Row("Also delete its settings", "To the Recycle Bin.", DeleteData);
                }
                else Row("Nothing stays behind", "There is no tracked time on this PC.", null);
                if (canGoBack) Buttons("Remove", DoRemove, "Back", delegate { ShowStart(Way.Back); }); else Buttons("Remove", DoRemove, "Cancel", Close);
            });
        }

        void DoRemove() { DoRemove(DeleteData != null && DeleteData.Checked); }

        void DoRemove(bool data)
        {
            ShowWorking("Removing", "This takes a moment.");
            Work(run => Installer.Uninstall(_p, data, run), run => { _deleteOnClose = run.ExeAfter; ShowRemoved(run); },
                 (run, message) => ShowFailed(message, "It is still in Windows' list of apps, so you can also try again later.", delegate { DoRemove(data); }));
        }

        void ShowRemoved(SetupRun run)
        {
            Turn(Way.Forward, "removed", "check", "Removed", "Time Tracker is gone from this PC.", delegate
            {
                if (run.Warning != null) Row("One thing didn't work", run.Warning, FolderButton(_p.DataDir), "warning");
                else if (run.DataGone) Row(_data != null ? "Your tracked time is in the Recycle Bin" : "Its settings are in the Recycle Bin", "Restore the TimeTracker folder there if you want it back.", null, "delete");
                else if (_data != null) Row("Your tracked time is still here", "Installing it again picks it up.", FolderButton(_p.DataDir), "history");
                if (_extraCopies != null && Directory.Exists(_extraCopies)) Row("So are your extra backups", "In the folder you picked for them.", FolderButton(_extraCopies), "folder_open");
                if (run.OnlineGone == true) Row("Your phone's online copy is deleted", "A paired phone still shows what it loaded last, until you unpair it there.", null, "check");
                else if (run.OnlineGone == false) Row("Your phone's online copy is still there", "It couldn't be reached now. It deletes itself after 90 days without this PC.", null, "warning");
                WebRow();
                Buttons("Close", Close, null, null);
            });
        }

        void WebRow() { Row("Want it back one day?", "The setup file is on its web page.", RowButton("Open page", delegate { TryOpen(Installer.WebPage); }), "open_in_new"); }

        Button FolderButton(string dir) { return RowButton("Open folder", delegate { TryOpen(dir); }); }

        void TryOpen(string what)
        {
            try { Open(what); }
            catch (Exception ex) { Msg.Show(this, "Windows could not open it:\n" + what + "\n\n" + ex.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }

        /// <summary>What it is doing, on a block like the others, over Google's progress bar.</summary>
        sealed class BusyBlock : Control
        {
            readonly Motion _done;
            public BusyBlock()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                Height = Theme.Px(84);
                BackColor = Theme.Surface1;
                AccessibleRole = AccessibleRole.ProgressBar;
                _done = new Motion(this, Spring.Progress);
            }

            public double Part { get { return _done.Part; } }
            public void To(double part) { _done.To(part); }
            public void Say(string text) { if (Text != text) { Text = text; Invalidate(); } }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.BackOf(this));
                UI.FillBlock(g, new RectangleF(0, 0, Width, Height), true, true, false, BackColor);
                int pad = Theme.Px(20), bar = Theme.Px(6);
                TextRenderer.DrawText(g, Text, Theme.Base, new Rectangle(pad, pad - Theme.Px(2), Width - 2 * pad, Theme.Px(24)), Theme.Fg,
                                      TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                GamePaint.Bar(g, new RectangleF(pad, Height - pad - bar, Width - 2 * pad, bar), _done.Part, Theme.Accent);
            }
        }
    }
}
