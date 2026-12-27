using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using TimeTracker;

/// <summary>The app itself, started as the user does (Program.cs), on a throwaway data folder: --data takes no single
/// instance, hooks no input, listens for no other copy and never goes online or touches the startup entry. It needs a
/// process of its own, so test.bat runs it as "uitests.exe start".</summary>
static partial class UiTests
{
    /// <summary>For a run of everything in one go ("uitests.exe" alone): the start, in a process of its own.</summary>
    static void TestStart()
    {
        if (part != "") return;   // test.bat runs that part beside this one
        var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "start") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        using (Process p = Process.Start(psi))
        {
            string said = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Check(p.ExitCode == 0, "the app starts, frees its window, builds it again and quits: " + said.Trim());
        }
    }

    /// <summary>What the app under test asked the phone view's relay.</summary>
    static readonly List<string> phoneAsked = new List<string>();
    static int PhoneAsked { get { lock (phoneAsked) return phoneAsked.Count; } }

    static readonly Type Prog = typeof(MainForm).Assembly.GetType("TimeTracker.Program");
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    static object Call(string method, params object[] args)
    {
        try { return Prog.GetMethod(method, Hidden).Invoke(null, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    static T Now<T>(string field) { return (T)Prog.GetField(field, Hidden).GetValue(null); }

    /// <summary>Runs Program.Main on this thread until the steps below have quit it (or half a minute has passed).</summary>
    static void StartApp()
    {
        Environment.SetEnvironmentVariable("TIMETRACKER_THEME", "light");
        string dir = NewDir();
        // the last restore was cut off: the first thing the app does is ask (answered Yes), and the daily limit is back
        var cut = new UsageStore(dir);
        cut.SetLimit("a.exe", 3600);
        cut.CreateBackup(UsageStore.RestoreUnfinished);
        File.Delete(Path.Combine(dir, "limits.tsv"));
        // the phone view is set up in this folder and the exe knows a relay: a --data run still sends nothing
        var paired = new Service(cut, new Tracker(cut, () => null, p => null, 1.0), () => DateTime.Today) { PhoneProtect = WinPlatform.Protect, PhoneUnprotect = WinPlatform.Unprotect };
        paired.PhonePair();
        PhoneLink.Relay = "https://relay.invalid";
        PhoneLink.Send = (relay, q) => { lock (phoneAsked) phoneAsked.Add(relay + " " + q.Method); return new PhoneReply(); };
        boxAnswer = DialogResult.Yes;
        bool done = false;
        var steps = new Thread(() =>
        {
            SynchronizationContext ui = null;
            var limit = Stopwatch.StartNew();
            while (limit.Elapsed.TotalSeconds < 30 && ((ui = Now<SynchronizationContext>("_ui")) == null || Now<MainForm>("_form") == null || !Now<MainForm>("_form").Visible)) Thread.Sleep(20);
            Check(ui != null && Now<MainForm>("_form") != null, "the app is up within half a minute");
            if (ui == null) Environment.Exit(1);
            // the welcome comes with a message of its own after the window shows
            bool welcomed = false;
            while (limit.Elapsed.TotalSeconds < 30 && !welcomed)
            {
                ui.Send(delegate { foreach (Form f in Application.OpenForms) if (f is WelcomeDialog) welcomed = true; }, null);
                Thread.Sleep(20);
            }
            foreach (Action step in Steps(dir))
            {
                Action a = step;
                ui.Send(delegate { NoThrow(a, "the running app"); }, null);
                Thread.Sleep(100);   // what a step posted to the window's thread runs before the next one
            }
            done = true;
            ui.Send(delegate { Call("Quit"); }, null);
        }) { IsBackground = true };
        Thread app = Thread.CurrentThread;
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(20000);
            Console.WriteLine("FAIL: the app hangs. Where it is:\r\n" + StackOf(app));
            Console.Out.Flush();
            Process.GetCurrentProcess().Kill();
        }) { IsBackground = true };
        watchdog.Start();
        steps.Start();
        object code = Prog.GetMethod("Main", Hidden).Invoke(null, new object[] { new[] { "--data", dir } });
        Eq(0, (int)code, "the app ends without an error");
        Check(done, "and only once it was told to quit");
        Check(boxes.Count == 1 && boxes[0].Contains("restoring a backup"), "it asked about the cut-off restore: " + string.Join(" | ", boxes.ToArray()));
        Eq(1, new UsageStore(dir).GetLimits().Count, "and brought the data back");
        string log = File.ReadAllText(Path.Combine(dir, "tracker.log"));
        Check(!log.Contains("ERROR"), "its log has no errors: " + log);
        Check(log.Contains("started") && log.TrimEnd().EndsWith("quit"), "it notes its start and its end");
        Check(File.Exists(Path.Combine(dir, "settings.ini")), "its data is saved");
        Check(new UsageStore(dir).GetSettings().Welcome == 2, "the welcome shows once only");
    }

    /// <summary>The question at start when a restore was cut off (the store's side: TestRestoreCutOff).</summary>
    static void TestCutRestoreQuestion()
    {
        foreach (bool yes in new[] { true, false })
        {
            string dir = NewDir();
            var st = new UsageStore(dir);
            st.AddUsage("2026-12-01", 9, "a.exe", "", 600);
            Eq("", Boxes(DialogResult.Yes, () => Call("OfferCutRestore", st)), "a usual start asks nothing");
            st.CreateBackup(UsageStore.RestoreUnfinished, true);
            File.Delete(Path.Combine(dir, "usage-2026-12.tsv"));   // the power went here
            st = new UsageStore(dir);
            string box = Boxes(yes ? DialogResult.Yes : DialogResult.No, () => Call("OfferCutRestore", st));
            Check(box.Contains("cut off while it was restoring a backup") && box.Contains("Bring it back now?"), "a cut-off restore: the start asks: " + box);
            Eq(yes ? 1 : 0, st.Rows(null, null).Count, yes ? "Yes brings the data back" : "No leaves the data as it is");
            Check(st.SafetyCopies().Contains(yes ? UsageStore.BeforeRestore : UsageStore.CutRestore), "and what isn't used is kept as a copy");
            Eq("", Boxes(DialogResult.Yes, () => Call("OfferCutRestore", new UsageStore(dir))), "the next start doesn't ask again");
        }
    }

    static string StackOf(Thread t)
    {
#pragma warning disable 618   // (the only way to see another thread's stack, and the process ends right after)
        t.Suspend();
        try { return new StackTrace(t, false).ToString(); }
        finally { t.Resume(); }
#pragma warning restore 618
    }

    static IEnumerable<Action> Steps(string dir)
    {
        MainForm first = null, second = null;
        yield return () =>
        {
            first = Now<MainForm>("_form");
            Eq(120, Theme.ScalePercent, "the size of a new setup");
            Check(first.Visible && first.RootLayoutProblem() == null, "the window is up");
            NotifyIcon tray = Now<NotifyIcon>("_tray");
            Check(tray != null && tray.Visible && tray.Text.StartsWith("Time Tracker · today "), "so is the tray icon, with today's time");
            Form welcome = null;
            foreach (Form f in Application.OpenForms) if (f is WelcomeDialog) welcome = f;
            Check(welcome != null, "a first start says welcome");
            if (welcome != null) welcome.Close();
        };
        yield return () =>
        {
            // the tray's menu
            ToolStripItemCollection menu = Now<NotifyIcon>("_tray").ContextMenuStrip.Items;
            var texts = new List<string>();
            foreach (ToolStripItem it in menu) if (!(it is ToolStripSeparator)) texts.Add(it.Text);
            Eq("Open Time Tracker | Pause tracking | Resume tracking | Quit", string.Join(" | ", texts.ToArray()), "the tray menu");
            Tracker tracker = Now<Tracker>("_tracker");
            tracker.Paused = true;
            Press(menu, "Resume tracking");
            Check(!tracker.Paused, "Resume tracking in the tray resumes");
            first.Close();
            Check(!first.Visible && !first.IsDisposed && Now<MainForm>("_form") == first, "the X only hides the window");
            Press(menu, "Open Time Tracker");
            Check(first.Visible, "the tray opens it again");
            first.Close();
        };
        yield return () =>
        {
            // two minutes after it is closed the window is freed (called here, not waited for); the tray needs none
            Call("FreeWindow");
            Check(first.IsDisposed && Now<MainForm>("_form") == null, "a closed window is freed");
            Call("Chores");
            Call("ToggleGlance");
            GlanceForm glance = Now<GlanceForm>("_glance");
            Check(glance != null && glance.Visible, "the quick glance opens without it");
            Call("ToggleGlance");
            Check(glance.IsDisposed && Now<GlanceForm>("_glance") == null, "and closes on another click");
            // news that comes while there is no window waits for the next one
            Call("Show", new Notice { Kind = "game", Title = "Level up", Text = "x", Events = new List<GameEvent> { new GameEvent { Kind = "level", Level = 2, Title = "Level up", Text = "x" } } });
            Check(Now<List<GameEvent>>("_waitingNews") != null, "news waits while there is no window");
            Press(Now<NotifyIcon>("_tray").ContextMenuStrip.Items, "Open Time Tracker");
            second = Now<MainForm>("_form");
            Check(second != null && second != first && second.Visible && Now<List<GameEvent>>("_waitingNews") == null, "the tray builds a new window, which gets the news");
            Call("FreeWindow");
            Check(!second.IsDisposed, "an open window is never freed");
            second.OpenSettings();
            Now<Service>("_svc").SetUiScale(100);   // as the drop-down in Settings does; the new window comes with the next message
        };
        yield return () =>
        {
            MainForm third = Now<MainForm>("_form");
            Check(third != second && second.IsDisposed && third.Visible && Theme.ScalePercent == 100, "another size builds the window again");
            Check(third.TopDialog is SettingsDialog, "with Settings open, where the size was changed");
            ContextMenuStrip tray = Now<NotifyIcon>("_tray").ContextMenuStrip;
            Check(tray.Font == Theme.Base && tray.Items[1].Padding.Top == Theme.Px(6), "and the tray's menu is in the new size too");
            // each notification opens what it is about
            var opens = new Dictionary<string, Type> { { "limit", typeof(LimitsDialog) }, { "focus", typeof(FocusDialog) }, { "break", typeof(BreaksDialog) }, { "summary", typeof(ReportDialog) }, { "whatsnew", typeof(WhatsNewDialog) }, { "update", typeof(SettingsDialog) } };
            MethodInfo click = typeof(NotifyIcon).GetMethod("OnBalloonTipClicked", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var o in opens)
            {
                Prog.GetField("_balloonKind", Hidden).SetValue(null, o.Key);
                click.Invoke(Now<NotifyIcon>("_tray"), null);
                Check(third.TopDialog != null && third.TopDialog.GetType() == o.Value, "a click on the \"" + o.Key + "\" notification opens its page");
                third.ClosePages();
            }
            Prog.GetField("_balloonKind", Hidden).SetValue(null, "game");
            click.Invoke(Now<NotifyIcon>("_tray"), null);
            Check(third.ProgressShowing, "and on a badge's, Progress");
        };
        yield return () =>
        {
            // the phone view: the key opens with Windows' own protection, and nothing was sent
            var svc = Now<Service>("_svc");
            DateTime now = DateTime.Now;
            byte[] k, w;
            Check(Service.ReadPhoneKey(dir, WinPlatform.Unprotect, out k, out w) && svc.PhoneStatus(now).Mode == PhoneMode.Unavailable && !svc.PhoneMaySend && !svc.PhoneDue(now), "a --data run with the phone view set up may not send");
            PhoneLink.Now();
            Call("PhoneRun", now);
        };
        yield return () =>
        {
            for (int i = 0; i < 100 && Now<int>("_phoneRunning") != 0; i++) Thread.Sleep(20);
            Eq(0, PhoneAsked, "and asks nothing, not even when told to");
            // were it allowed, this is the way a run takes: the worker, PhoneLink.Send, the relay's address
            var svc = Now<Service>("_svc");
            svc.PhoneMaySend = true;
            Check(svc.PhoneDue(DateTime.Now) && svc.PhoneStatus(DateTime.Now).Mode == PhoneMode.On, "allowed, a run would be due");
            Call("PhoneRun", DateTime.Now);
            for (int i = 0; i < 250 && Now<int>("_phoneRunning") != 0; i++) Thread.Sleep(20);
            Check(PhoneAsked == 1 && phoneAsked[0] == "https://relay.invalid PUT", "a run goes through PhoneLink.Send, and ends when nobody answers: " + string.Join(", ", phoneAsked.ToArray()));
            Eq(PhoneMode.Problem, svc.PhoneStatus(DateTime.Now).Mode, "which the status says");
            svc.PhoneMaySend = false;
        };
    }
}
