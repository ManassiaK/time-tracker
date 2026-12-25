using System;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Opens once, the first time the window shows on a PC with nothing tracked yet (Service.WelcomeDueAtStart):
    /// what the app does, where it lives, and that nothing leaves the PC. It looks like the setup it follows (<see cref="StepPage"/>).</summary>
    public sealed class WelcomeDialog : DialogBase
    {
        /// <summary>The "Start with Windows" switch (for tests).</summary>
        public Toggle Autostart { get; private set; }

        public WelcomeDialog(MainForm app) : base(app, "Welcome")
        {
            bool on = false;
            try { on = app.Svc.GetSettings().Autostart; } catch (Exception ex) { Log.Error("welcome: autostart state", ex); }
            Autostart = new Toggle { Checked = on };
            Autostart.CheckedChanged += delegate
            {
                try { App.Svc.UpdateSettings(null, null, Autostart.Checked); } catch (Exception ex) { Fail(ex); }
            };

            BackColor = Theme.Window;
            CardPanel card = StepPage.Card();
            var page = new StepPage(card, "schedule", "Welcome", "Time Tracker is already counting. This is all you need to know.");
            page.Row("It counts the window in front", "Second by second, and it pauses when you step away.", null, "timer");
            page.Row("It lives next to the clock", "Click its icon for today, double-click it for this window. Closing the window keeps it counting.", null, "schedule");
            page.Row("Everything stays on this PC", "No account, and nothing is uploaded unless you set up Tools > Phone. It looks for a new version once a day.", null, "home");
            page.Row("Start with Windows", "Quietly, so no time is missed.", Autostart, "power_settings_new");
            page.Primary = UI.MakeButton("Got it", delegate { Close(); }, true);
            page.Done();
            card.Controls.Add(page);
            Controls.Add(card);

            AcceptButton = page.Primary;
            FormBorderStyle = FormBorderStyle.FixedSingle;   // the card has one size
            MaximizeBox = false; MinimizeBox = false;
            Place(StepPage.WidthPx, StepPage.HeightPx);
            HandleCreated += delegate { Theme.DarkTitleBar(Handle, Theme.Window); };
            Shown += delegate { page.Primary.Focus(); };
        }
    }
}
