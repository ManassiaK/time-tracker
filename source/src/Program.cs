using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimeTracker
{
    /// <summary>Entry point: tracker thread + window + tray icon.</summary>
    static class Program
    {
        static MainForm _form;   // null while the window is closed and freed: Window() builds it, Live() only looks
        static System.Threading.SynchronizationContext _ui;   // the UI thread, for other threads: there may be no window to go through
        static Tracker _tracker;
        static NotifyIcon _tray;

        static bool _quitting;
        static string _lastTrayTitle;
        static string _balloonKind;      // what clicking the current tray notification should open
        static Recap _pendingRecap;
        static Service _svc;
        static System.Windows.Forms.Timer _chores, _firstChores, _focusTimer;
        static InputAggregator _agg;
        static double _mmPerPx;
        static int _pendingYear;
        static int _backupRunning;   // 1 while the daily backup runs on a worker thread
        static int _shareRunning;    // 1 while the summary file for other apps is written on a worker thread
        static DateTime _lastNudge;
        static int _phoneRunning;    // 1 while a run of the phone view's uploads is on a worker thread
        static bool _online;         // off when run on a copy of the data (--data): such a run sends and fetches nothing
        static volatile bool _phoneAgain;   // the page asked for one: when one is going, another follows it

        [STAThread]
        static int Main(string[] args)
        {
            bool minimized = Array.IndexOf(args, "--minimized") >= 0;
            string preview = null;     // --preview <dir>: run on a copy of the data folder (used for screenshots)
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--data") preview = args[i + 1];

            Theme.MakeDpiAware();   // before any window exists
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            string setup = preview == null ? Installer.Mode(Application.ExecutablePath, args) : null;
            _forcedTheme = Environment.GetEnvironmentVariable("TIMETRACKER_THEME");   // "dark" / "light": for screenshots and testing
            if (setup != null) { RunSetup(setup, args); return 0; }   // the setup file is this exe under a name with "Setup" in it; --uninstall comes from Windows' Apps list

            string dir = preview ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimeTracker");
            try
            {
                Directory.CreateDirectory(dir);
                Log.Path = Path.Combine(dir, "tracker.log");
            }
            catch (Exception ex)
            {
                Fatal("Time Tracker can't use its data folder:\n" + dir + "\n\n" + ex.Message);
                return 1;
            }

            // a second copy exits; the running one shows itself, except for a start with Windows (--minimized)
            if (preview == null && !WinPlatform.AcquireSingleInstance(!minimized)) return 0;

            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { OnUiError(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log.Error("unhandled error", e.ExceptionObject as Exception);
                try { if (_tracker != null) _tracker.Flush(); } catch { }
            };

            UsageStore store;
            var loading = System.Diagnostics.Stopwatch.StartNew();
            try { store = new UsageStore(dir); }
            catch (Exception ex)
            {
                Log.Error("could not open data", ex);
                Fatal("Time Tracker could not read its data in:\n" + dir + "\n\n" + ex.Message +
                      "\n\nThe files were not changed. Close anything using them and try again.");
                return 1;
            }
            // how long the history took to read and what the app holds after it: the numbers DEV-PLAN.md's "Ten years of data" waits for
            Log.Info("loaded " + store.DayCount.ToString("N0", Fmt.Inv) + " days in " + loading.ElapsedMilliseconds.ToString("N0", Fmt.Inv) + " ms, about "
                     + (GC.GetTotalMemory(false) / 1048576).ToString("N0", Fmt.Inv) + " MB in memory"
                     + (store.MonthsOnDisk > 0 ? ", the window titles of " + store.MonthsOnDisk.ToString("N0", Fmt.Inv) + " older months left in their files" : ""));
            if (store.ReadOnly)
            {
                Log.Info("data is from a newer version: read-only");
                try { Msg.Show(null, UsageStore.ReadOnlyText + "\n\nData folder: " + dir, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
            }

            OfferCutRestore(store);

            // theme and size come after the store: the size is a saved setting
            Theme.Init(WantDark(), store.GetSettings().UiScale);
            Theme.Animate = WinPlatform.AnimationsOn();
            HoverTip.Live = true;

            _tracker = new Tracker(store, WinPlatform.SampleForeground, WinPlatform.Describe, 1.0);
            // Insights > Calls & sound: apps with the microphone or camera, and apps playing sound behind the one in front
            _tracker.Collectors.Add(new AppProbeCollector(StatKeys.Call, WinPlatform.CallApps, false));
            _tracker.Collectors.Add(new AppProbeCollector(StatKeys.Sound, MediaDetect.PlayingApps, true));
            var svc = new Service(store, _tracker, delegate { return Tracker.LogicalDay(DateTime.Now, store.GetSettings().DayStartHour); });
            svc.ReplayInBackground = true;   // the game is counted on a worker: at start, and when a category or rule change re-scores it
            svc.GameReplayed += delegate     // on that worker: the window shows the result now, not at its next poll
            {
                OnUi(() => { MainForm f = Live(); if (f != null) f.GameArrived(); });
            };
            svc.GetAutostart = WinPlatform.AutostartEnabled;
            svc.SetAutostart = WinPlatform.SetAutostart;
            if (preview == null) WinPlatform.RefreshAutostart();   // a run on a copy of the data never touches the real startup entry
            WinPlatform.MediaKeepsActive = () => store.GetSettings().MediaActive;
            WinPlatform.ReadAddresses = () => store.GetSettings().TrackSites;
            // the phone view (CorePhone.cs): no relay's address in this exe, or a copy of the data: nothing is ever sent
            _online = preview == null;
            svc.PhoneProtect = WinPlatform.Protect;
            svc.PhoneUnprotect = WinPlatform.Unprotect;
            svc.PhoneIconOf = (name, site) => PhoneIcons.For(svc, name, site);
            svc.PhoneMaySend = _online && PhoneLink.Relay.Length > 0;
            if (_online) PhoneLink.Now = () => { _phoneAgain = true; PhoneRun(DateTime.Now); };

            _welcomeDue = svc.WelcomeDueAtStart();   // before the tracker starts: it asks whether anything was tracked before
            _svc = svc;
            _ui = new WindowsFormsSynchronizationContext();   // before any other thread can ask for the UI thread
            svc.SettingsChanged += OnSizeSettingChanged;
            _tracker.Start();
            BuildTray();

            // keyboard & mouse counting (started/stopped when the setting changes)
            _agg = new InputAggregator();
            _agg.CurrentExe = () => { string[] c = _tracker.Current; return c != null ? c[0] : null; };
            _agg.Off = () => _tracker.Paused;
            _mmPerPx = InputHooks.MmPerPixel();
            if (preview == null) { ApplyInputSetting(); svc.SettingsChanged += ApplyInputSetting; }
            ApplyHotkeySetting(); svc.SettingsChanged += ApplyHotkeySetting;   // the Ctrl+Alt+T shortcut, when Settings turned it on

            // focus sessions tick every second while one runs
            _focusTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _focusTimer.Tick += delegate { FocusTick(); };
            _focusTimer.Start();

            // background chores: daily limits, backups, summaries, recap, milestones
            _chores = new System.Windows.Forms.Timer { Interval = 30000 };
            _chores.Tick += delegate { Chores(); };
            _chores.Start();
            _firstChores = new System.Windows.Forms.Timer { Interval = 15000 };   // shortly after start-up
            _firstChores.Tick += delegate
            {
                _firstChores.Stop();
                Chores();
                if (_online) System.Threading.ThreadPool.QueueUserWorkItem(delegate { Updater.CleanUp(Path.GetTempPath()); });   // the setup this version came with
            };
            _firstChores.Start();

            // a second launch asks us to come forward
            if (preview == null)
            {
                WinPlatform.ListenForShowRequests(delegate { OnUi(() => Window().ShowWindow()); });
                // the setup asks a running copy to close before it replaces the exe
                WinPlatform.ListenForQuitRequests(delegate { OnUi(Quit); });
            }

            SystemEvents.SessionEnding += delegate { try { _tracker.Flush(); } catch { } };
            SystemEvents.SessionEnded += delegate { EndFocus(); };   // not on Ending: another program can still call the shutdown off
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend) { try { _tracker.Flush(); } catch { } } };   // save before sleep
            // Windows switched between light and dark: follow it with a new window, as a size change does
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General || _forcedTheme == "dark" || _forcedTheme == "light") return;
                OnUi(() => RebuildWindow(false));
            };

            UpdateTray(svc.GetStatus());   // the tooltip's "today 2h 05m", window or not
            if (!minimized)
            {
                MainForm f = Window();
                f.Show();
                if (f.LastGame == null && !svc.GameReplaying) f.GameArrived();   // counted before there was a window to be told
            }
            else FreeWindowSoon();   // a start with Windows builds no window: in two minutes what loading left behind goes back to Windows
            Log.Info("started" + (minimized ? " (minimized)" : ""));
            Application.Run(new ApplicationContext());

            return 0;
        }

        /// <summary>The setup's window instead of the program: as big as the app is set to, as far as the screen has room.</summary>
        static void RunSetup(string mode, string[] args)
        {
            SetupPaths p = SetupPaths.ForThisPc(args);
            if (Directory.Exists(p.DataDir)) Log.Path = Path.Combine(p.DataDir, "tracker.log");
            if (!WinShell.OnlySetup(SetupWizard.Caption)) return;
            Theme.Init(WantDark(), SetupWizard.Fit(DataFolder.UiScale(p.DataDir), Theme.ScreenScale(), Screen.FromPoint(Control.MousePosition).WorkingArea.Size));
            Theme.Animate = WinPlatform.AnimationsOn();
            HoverTip.Live = true;
            var w = new SetupWizard(p, mode);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { w.Broke(e.Exception); };
            Application.Run(w);
        }

        /// <summary>The last restore was cut off (a power cut): asks whether to bring back the data from just before it. Before
        /// anything is tracked, shown or saved. After a No the copy stays in the list of backups.</summary>
        static void OfferCutRestore(UsageStore store)
        {
            try
            {
                string copy = store.UnfinishedRestore();
                if (copy == null) return;
                Log.Info("the last restore was cut off");
                DateTime when = store.SafetyCopyTime(copy);
                bool yes = Msg.Show(null, "Time Tracker was cut off while it was restoring a backup, so some of your data may be missing.\n\n" +
                                          "Your data from just before that" + (when > DateTime.MinValue ? " (" + Fmt.DayLabel(when, true) + ", " + when.ToString("t") + ")" : "") +
                                          " is safe. Bring it back now?\n\n" +
                                          "With No, it stays under Settings > Data > Backups.", "Time Tracker",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
                if (!yes) { store.KeepUnfinishedRestore(); return; }
                store.RestoreBackup(copy);
                Log.Info("the data from before the cut-off restore is back");
            }
            catch (Exception ex)
            {
                Log.Error("bringing back the data from before a cut-off restore failed", ex);
                Fatal("Your data couldn't be brought back: " + ex.Message + "\n\nThe copy is still there: Settings > Data > Backups.");
            }
        }

        // ------------------------------------------------------------ window
        static bool _welcomeDue;

        /// <summary>The first-run welcome, once, when the window first shows (a start in the tray waits for that).</summary>
        static void ShowWelcome(MainForm f)
        {
            if (!_welcomeDue || _quitting) return;
            _welcomeDue = false;
            try
            {
                _svc.SetWelcomeShown();
                new WelcomeDialog(f).Show(f);
            }
            catch (Exception ex) { Log.Error("welcome failed", ex); }
        }

        static MainForm NewForm()
        {
            var f = new MainForm(_svc, _tracker);
            f.Shown += delegate { try { f.BeginInvoke(new Action(() => ShowWelcome(f))); } catch { } };
            f.ClosedToTray = delegate
            {
                FreeWindowSoon();
                if (f.Unminimized != null) OnUi(() => RebuildWindow(false));   // closed from the taskbar with a new look waiting
            };
            // closed for real from outside (a WM_CLOSE with no reason, as Task Manager's "End task" sends): Window() builds a
            // new one when asked, and what this one held goes back to Windows as after the X
            f.FormClosed += delegate { if (!f.AllowClose) FreeWindowSoon(); };
            f.StatusChanged = UpdateTray;
            f.QuitRequested = Quit;
            return f;
        }

        /// <summary>The window, or null while it is closed and freed: for a refresh that only matters if it exists.</summary>
        static MainForm Live()
        {
            MainForm f = _form;
            return f != null && !f.IsDisposed ? f : null;
        }

        /// <summary>The window, built again if it was freed (it opens on the saved place, period and grouping). For
        /// anything that shows it or opens a page in it.</summary>
        static MainForm Window()
        {
            MainForm f = Live();
            if (f != null) return f;
            f = NewForm();
            var _ = f.Handle;
            _form = f;
            if (_waitingNews != null) { List<GameEvent> news = _waitingNews; _waitingNews = null; f.Celebrate(news); }
            FreeWindowSoon();   // built for something that never shows it (Year in review opens in the browser): it goes again
            return f;
        }

        // ------------------------------------------------------------ the closed window is freed
        // Closing the window hides it; two minutes later (opening it again in between keeps it) it is disposed with its
        // pages, the views' caches are dropped and the memory goes back to Windows, so the tracker alone stays in the
        // background. Reopening builds a new one, as a size change does. A start with Windows builds none until asked.
        const int FreeAfterMs = 2 * 60 * 1000;
        static System.Windows.Forms.Timer _freeTimer;
        static List<GameEvent> _waitingNews;   // confetti for the next window: news that came while there was none

        static void FreeWindowSoon()
        {
            if (_quitting) return;
            if (_freeTimer == null)
            {
                _freeTimer = new System.Windows.Forms.Timer { Interval = FreeAfterMs };
                _freeTimer.Tick += delegate { _freeTimer.Stop(); FreeWindow(); };
            }
            _freeTimer.Stop();
            _freeTimer.Start();
        }

        static void FreeWindow()
        {
            if (_quitting) return;
            MainForm f = Live();
            if (f != null)
            {
                if (f.Visible) return;                                // open again: freed after it is next closed
                if (_glance != null) { FreeWindowSoon(); return; }   // the quick glance borrows its colours and icons
                _form = null;
                List<GameEvent> news = f.TakeNews();
                if (news != null) { if (_waitingNews == null) _waitingNews = news; else _waitingNews.AddRange(news); }
                try { f.CloseDialogs(); f.AllowClose = true; f.Close(); f.Dispose(); }
                catch (Exception ex) { Log.Error("freeing the window failed", ex); }
            }
            try { _svc.DropViewCaches(); } catch (Exception ex) { Log.Error("dropping caches failed", ex); }
            BadgeArt.Clear();   // the medals' pictures, drawn at the sizes the window wanted
            WinPlatform.GiveMemoryBack();
        }

        /// <summary>The window's refresh, or while there is none, just the tray's tooltip.</summary>
        static void RefreshNow(bool light)
        {
            MainForm f = Live();
            if (f != null) f.RefreshAll(false, light);
            else UpdateTray(_svc.GetStatus());
        }

        /// <summary>Run on the UI thread, from any thread.</summary>
        static void OnUi(Action a)
        {
            try { _ui.Post(delegate { if (!_quitting) a(); }, null); }
            catch (Exception ex) { Log.Error("could not reach the UI thread", ex); }
        }

        /// <summary>Every control takes its fonts and sizes when it is built, so a new size means a new window.
        /// Runs after the Settings handler that changed it has returned (the old window and its dialogs go away).</summary>
        static void OnSizeSettingChanged()
        {
            if (_quitting || _svc.Store.GetSettings().UiScale == Theme.ScalePercent) return;
            OnUi(() => RebuildWindow(true));
        }

        static string _forcedTheme;

        /// <summary>Dark or light: TIMETRACKER_THEME when set, else what Windows uses for apps.</summary>
        static bool WantDark()
        {
            return _forcedTheme == "dark" ? true : _forcedTheme == "light" ? false : Theme.WindowsDark();
        }

        /// <summary>A new window when the size setting or the Windows theme changed (fromSettings: reopen Settings after).</summary>
        static void RebuildWindow(bool fromSettings)
        {
            int scale = _svc.Store.GetSettings().UiScale;
            bool dark = WantDark();
            if (_quitting || (scale == Theme.ScalePercent && dark == Theme.Dark)) return;
            if (_glance != null) _glance.Close();   // painted in the old colours
            MainForm old = Live();
            if (old == null || !old.Visible)   // closed: free it now, and the next one is built in the new look
            {
                if (old != null) FreeWindow();
                Theme.Init(dark, scale);
                NewTrayMenu();
                Log.Info("new look for the next window: size " + scale + "%, " + (dark ? "dark" : "light"));
                return;
            }
            if (old.WindowState == FormWindowState.Minimized)
            {
                // it has no place on the screen now, and a new window would come up over what you are doing: when it is back
                old.Unminimized = () => OnUi(() => RebuildWindow(fromSettings));
                return;
            }
            bool maximized = old.WindowState == FormWindowState.Maximized, behind = Form.ActiveForm == null && !fromSettings;
            if (behind && maximized)
            {
                // Windows brings a new maximized window to the front, over what you are doing: when you are back at this one
                EventHandler back = null;
                back = delegate { old.Activated -= back; OnUi(() => RebuildWindow(false)); };
                old.Activated += back;
                return;
            }
            Rectangle was = old.Bounds;
            try
            {
                Theme.Init(dark, scale);
                NewTrayMenu();
                MainForm f = NewForm();
                var _ = f.Handle;
                // keep the window's centre where it was
                Rectangle wa = Screen.FromRectangle(was).WorkingArea;
                int x = was.Left + (was.Width - f.Width) / 2, y = was.Top + (was.Height - f.Height) / 2;
                f.Location = new Point(Math.Max(wa.Left, Math.Min(x, wa.Right - f.Width)), Math.Max(wa.Top, Math.Min(y, wa.Bottom - f.Height)));
                if (maximized) f.WindowState = FormWindowState.Maximized;
                f.SavePlacement();
                _form = f;
                old.HandOverNews(f);   // a confetti burst still waiting for you isn't lost
                Action pages = old.HandOverView(f);
                f.ShowQuietly = behind;
                if (behind) { f.Show(); WinPlatform.PlaceUnder(f.Handle, old.Handle); }   // where the old one was, not in front of you
                old.CloseDialogs();
                old.AllowClose = true;
                old.Close();
                old.Dispose();
                if (!behind) f.Show();
                f.ShowQuietly = false;
                pages();
                if (fromSettings) f.OpenSettings();   // back where the change was made
                Log.Info("window rebuilt: size " + scale + "%, " + (dark ? "dark" : "light"));
            }
            catch (Exception ex) { Log.Error("rebuild window failed", ex); }
        }

        // ------------------------------------------------------------ tray
        /// <summary>The tray icon's menu. It needs no window: what it does goes to the tracker, or builds one.</summary>
        public static ContextMenuStrip TrayMenu(Tracker tracker)
        {
            ContextMenuStrip menu = UI.MakeMenu();
            ToolStripMenuItem open = UI.MenuItem("Open Time Tracker", () => Window().ShowWindow());
            open.Font = Theme.BaseBold;   // what a double-click on the icon does
            // "Pause tracking" opens the choices (15 minutes, 1 hour, until tomorrow, until I resume); while paused it's "Resume"
            ToolStripMenuItem pause = UI.MenuItem("Pause tracking", null);
            UI.AddPauseChoices(UI.Submenu(pause), tracker, () => RefreshNow(false));
            ToolStripMenuItem resume = UI.MenuItem("Resume tracking", delegate { tracker.Paused = false; RefreshNow(false); });
            menu.Items.AddRange(new ToolStripItem[] { open, pause, resume, UI.MenuLine(), UI.MenuItem("Quit", () => Quit()) });
            menu.Opening += delegate
            {
                pause.Visible = !tracker.Paused;
                resume.Visible = tracker.Paused;
                string p = tracker.PausedText(DateTime.Now);   // "Paused" or "Paused until 3:40 PM"
                resume.Text = p == "Paused" ? "Resume tracking" : "Resume tracking (" + p.Substring("Paused ".Length) + ")";
            };
            return menu;
        }

        /// <summary>Another size or theme: the fonts and the room in the tray's menu are of the old one.</summary>
        static void NewTrayMenu()
        {
            if (_tray == null) return;
            ContextMenuStrip old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = TrayMenu(_tracker);
            if (old != null) old.Dispose();
        }

        static void BuildTray()
        {
            Size sm = SystemInformation.SmallIconSize;
            _tray = new NotifyIcon
            {
                Icon = AppIcon.Make(Math.Max(16, sm.Width)),
                Text = "Time Tracker",
                ContextMenuStrip = TrayMenu(_tracker),
                Visible = true
            };
            // one click: the quick glance; double-click: the full window
            _tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ToggleGlance(); };
            _tray.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                if (_glance != null) _glance.Close();
                Window().ShowWindow();
            };
            _tray.BalloonTipClicked += delegate
            {
                MainForm w = Window();
                if (_balloonKind == "year" && _pendingYear > 0) { w.OpenYearInReview(_pendingYear); return; }
                w.ShowWindow();
                if (_balloonKind == "recap" && _pendingRecap != null) w.OpenReport("week", Fmt.ParseDay(_pendingRecap.Start));
                else if (_balloonKind == "summary") w.OpenReport("day", w.Svc.Today);
                else if (_balloonKind == "limit") w.OpenLimits();
                else if (_balloonKind == "focus") w.OpenFocus();
                else if (_balloonKind == "game") w.OpenProgress();
                else if (_balloonKind == "break") w.Open("breaks");
                else if (_balloonKind == "update") w.OpenUpdate();
                else if (_balloonKind == "whatsnew") w.Open("whatsnew");
            };
        }

        static GlanceForm _glance;
        static DateTime _glanceClosedAt = DateTime.MinValue;

        /// <summary>Open the tray's quick glance, or close it if it is open.</summary>
        static void ToggleGlance()
        {
            if (_quitting) return;
            if (_glance != null) { _glance.Close(); return; }
            // clicking the tray icon while the glance is open first deactivates (and so closes) it: don't reopen it
            if ((DateTime.Now - _glanceClosedAt).TotalMilliseconds < 300) return;
            try
            {
                var g = new GlanceForm(_svc, _tracker, Live(), () => Window().ShowWindow());
                g.FormClosed += delegate
                {
                    _glanceClosedAt = DateTime.Now;
                    if (_glance == g) _glance = null;
                    if (Live() == null) UpdateTray(_svc.GetStatus());   // paused or resumed in it, with no window to say so
                };
                _glance = g;
                g.ShowAt(Cursor.Position);
            }
            catch (Exception ex) { Log.Error("quick glance failed", ex); _glance = null; }
        }

        static void UpdateTray(Status st)
        {
            if (_tray == null) return;
            string title = "Time Tracker · today " + Fmt.Dur(st.TodaySeconds);
            if (st.State == "paused" || st.State == "idle") title += " · paused";
            if (title == _lastTrayTitle) return;
            _lastTrayTitle = title;
            try { _tray.Text = Fmt.Clip(title, 63); } catch { }   // Windows allows at most 63 characters
        }

        static void Notify(string kind, string title, string text, ToolTipIcon icon)
        {
            if (_tray == null) return;
            _balloonKind = kind;
            try { _tray.ShowBalloonTip(10000, title, Fmt.Clip(text, Notice.MaxText), icon); } catch { }
        }

        static void ApplyInputSetting()
        {
            try
            {
                bool want = _svc.Store.GetSettings().InputStats;
                if (want && !InputHooks.Running) InputHooks.Start(_agg);
                else if (!want && InputHooks.Running) { InputHooks.Stop(); DrainInput(); }
            }
            catch (Exception ex) { Log.Error("input hooks failed", ex); }
        }

        static bool _hotkeyOn, _hotkeyWanted, _hotkeyAsked;   // held; what the setting said last time; asked at all yet

        /// <summary>Registers or drops the Ctrl+Alt+T shortcut as the setting says (off by default). The key is held by
        /// this process only while the setting is on, so other programs can use it otherwise.</summary>
        static void ApplyHotkeySetting()
        {
            try
            {
                bool want = _svc.Store.GetSettings().GlanceHotkey;
                if (want == _hotkeyOn) { _hotkeyWanted = want; _hotkeyAsked = true; return; }
                if (want)
                {
                    _hotkeyOn = WinPlatform.RegisterGlanceHotkey(ToggleGlance);
                    if (!_hotkeyOn) Log.Info("the shortcut key " + WinPlatform.GlanceHotkeyText + " is taken by another program");
                    // just switched on: off again, and Settings says why. At the start of the app the setting stays: the
                    // other program may be gone the next time.
                    if (!_hotkeyOn && !_hotkeyWanted && _hotkeyAsked) { _svc.SetGlanceHotkey(false); want = false; }
                }
                else { WinPlatform.UnregisterGlanceHotkey(); _hotkeyOn = false; }
                _hotkeyWanted = want; _hotkeyAsked = true;
            }
            catch (Exception ex) { Log.Error("shortcut key failed", ex); }
        }

        static void DrainInput()
        {
            try { _svc.AddInput(DateTime.Now, _agg.Drain(_mmPerPx)); } catch (Exception ex) { Log.Error("input save failed", ex); }
        }

        /// <summary>A focus session still running when the app or Windows goes: saved as stopped now, not lost.</summary>
        static void EndFocus()
        {
            try { _svc.StopFocus(DateTime.Now); } catch (Exception ex) { Log.Error("saving the focus session failed", ex); }
        }

        static void FocusTick()
        {
            if (_quitting || _svc.Focus == null) return;
            try
            {
                DateTime now = DateTime.Now;
                FocusEvent ev = _svc.FocusTick(now);
                if (ev == null) return;
                if (ev.Kind == "finished")
                {
                    Notify("focus", "Focus session done", ev.Text, ToolTipIcon.Info);
                    RefreshNow(true);
                }
                else if (ev.Kind == "distracted" && (now - _lastNudge).TotalSeconds > 60)
                {
                    _lastNudge = now;
                    FocusSession f = _svc.Focus;
                    string left = f != null ? " " + Math.Ceiling(f.Remaining(now) / 60) + " min left." : "";
                    Notify("focus", "Focus session", (ev.AppName ?? "This app") + " counts as " + ev.Category + "." + left, ToolTipIcon.Warning);
                }
            }
            catch (Exception ex) { Log.Error("focus tick failed", ex); }
        }

        static DateTime _backupAgainAt = DateTime.MinValue;

        static void Chores()
        {
            if (_quitting) return;
            DateTime now = DateTime.Now;
            DrainInput();
            InputHooks.RefreshScreen();
            if (Live() == null) try { UpdateTray(_svc.GetStatus()); } catch (Exception ex) { Log.Error("tray text failed", ex); }   // the window does it while it exists

            // the daily backup copies every data file: do it off the UI thread so the window never stalls
            if (now >= _backupAgainAt && System.Threading.Interlocked.CompareExchange(ref _backupRunning, 1, 0) == 0)
            {
                DateTime day = _svc.Today;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { if (_svc.AutoBackup(day)) Log.Info("daily backup made"); }
                    catch (Exception ex) { Log.Error("backup failed", ex); _backupAgainAt = now.AddMinutes(30); }   // a full disk: not again every 30 seconds
                    finally { System.Threading.Interlocked.Exchange(ref _backupRunning, 0); }
                });
            }

            // three times a day, when the setting is on: the summary file for other apps (CoreShare.cs), off the UI thread
            if (_svc.ShareDue(now) && System.Threading.Interlocked.CompareExchange(ref _shareRunning, 1, 0) == 0)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { _svc.WriteShareFile(now); }
                    catch (Exception ex) { Log.Error("summary file failed", ex); }
                    finally { System.Threading.Interlocked.Exchange(ref _shareRunning, 0); }
                });

            // once a day, when titles are kept for a limited time: forget the old ones (in memory; the files follow with the next save)
            try { int tidied = _svc.TidyHistory(now); if (tidied > 0) Log.Info("forgot the window titles of " + tidied + " days"); }
            catch (Exception ex) { Log.Error("tidy failed", ex); }

            // once a day, when the setting is on: is there a newer version? (reads one small text file, off the UI thread)
            if (_online && _svc.UpdateCheckDue(now))
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Updater.Check(_svc); UpdateInfo u = _svc.AvailableUpdate; if (u != null) Log.Info("update available: " + u.Version); }
                    catch (Exception ex) { _svc.UpdateCheckFailed(now); Log.Info("update check skipped: " + ex.Message); }   // offline is normal
                });

            // when it is set up: what changed goes to the phone view's relay, encrypted
            if (_online && _svc.PhoneDue(now)) PhoneRun(now);

            // limits, recap, day summary, year in review, level-ups and badges, milestones: one at a time (CoreNotices.cs)
            Notice n = _svc.NextNotice(now);
            if (n != null) Show(n);
        }

        /// <summary>One run of the phone view's uploads (Service.PhoneSync), off the UI thread, one at a time.</summary>
        static void PhoneRun(DateTime now)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _phoneRunning, 1, 0) != 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    do { _phoneAgain = false; _svc.PhoneSync(now, q => PhoneLink.Send(PhoneLink.Relay, q)); now = DateTime.Now; } while (_phoneAgain);
                }
                catch (Exception ex) { Log.Info("phone: " + ex.Message); }   // never a key, a code or a link: none of the messages has one
                finally { System.Threading.Interlocked.Exchange(ref _phoneRunning, 0); }
            });
        }

        static void Show(Notice n)
        {
            if (n.Kind == "recap") _pendingRecap = n.Recap;
            if (n.Kind == "year") _pendingYear = n.Year;
            if (!n.Silent) Notify(n.Kind, n.Title, n.Text, n.Warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
            try
            {
                MainForm f = Live();
                if (n.Kind == "limit") RefreshNow(false);
                else if (n.Kind == "game" && f != null) f.Celebrate(n.Events);   // confetti if the window is up, else when it is next
                else if (n.Kind == "game" && n.Events != null && _svc.Celebrate)
                {
                    if (_waitingNews == null) _waitingNews = new List<GameEvent>();
                    _waitingNews.AddRange(n.Events);
                }
            }
            catch (Exception ex) { Log.Error("notice follow-up failed", ex); }
        }

        // ------------------------------------------------------------ quit
        static void Quit()
        {
            if (_quitting) return;
            _quitting = true;
            try
            {
                if (_chores != null) _chores.Stop();
                if (_focusTimer != null) _focusTimer.Stop();
                if (_freeTimer != null) _freeTimer.Stop();
                try { InputHooks.Stop(); } catch { }
                try { WinPlatform.UnregisterGlanceHotkey(); } catch { }
                DrainInput();
                EndFocus();
                MainForm f = Live();
                if (f != null) { try { f.SavePlacement(); } catch { } f.CloseDialogs(); }
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                _tracker.Stop();   // final save
                if (f != null) { f.AllowClose = true; f.Close(); f.Dispose(); }
            }
            catch (Exception ex) { Log.Error("quit failed", ex); }
            Log.Info("quit");
            Application.ExitThread();
        }

        // ------------------------------------------------------------ errors
        static DateTime _lastErrorBox = DateTime.MinValue;

        static void OnUiError(Exception ex)
        {
            Log.Error("UI error", ex);
            // At most one error box a minute, so a repeating fault can't bury the user in dialogs.
            DateTime now = DateTime.UtcNow;
            if ((now - _lastErrorBox).TotalSeconds < 60) return;
            _lastErrorBox = now;
            MainForm f = Live();
            if (f != null && f.IsHandleCreated) Theme.Cloak(f.Handle, false);   // it may be on its way: a box over a cloaked window can't be seen either
            try { Msg.Show(null, "Something went wrong:\n" + ex.Message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            catch { }
        }

        static void Fatal(string message)
        {
            try { Msg.Show(null, message, "Time Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
    }
}
