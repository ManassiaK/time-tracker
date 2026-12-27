using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Tools > Phone: switches the phone view on and off, shows the code that pairs a phone, and says what is sent and
    /// what never is. It does no network itself: it calls Service (CorePhone.cs), asks Program for a run, and shows what
    /// Service says of it.</summary>
    public sealed class PhoneDialog : DialogBase
    {
        const int ShowFor = 120;   // seconds a code stays on the screen
        const string About = "See today's time, your history and your progress on your phone. While this is on, an encrypted copy of your totals goes online every few minutes. Only a phone you pair here can read it.";

        /// <summary>What "Copy link" does (the tests put their own here: their desktop may have no clipboard).</summary>
        public static Action<string> Copy = link => Clipboard.SetText(link);

        readonly PhoneBlock _state, _pair, _gets, _never;
        readonly Button _setUp, _turnOff, _show, _hide, _copy, _disconnect;
        readonly Timer _timer = new Timer { Interval = 500 };
        string _link;       // of the code on the screen
        DateTime _since;    // when it came up

        /// <summary>For tests: the blocks, top to bottom.</summary>
        public PhoneBlock State { get { return _state; } }
        public PhoneBlock Pair { get { return _pair; } }
        /// <summary>The link of the code on the screen, or null.</summary>
        public string ShownLink { get { return _link; } }

        public PhoneDialog(MainForm app) : base(app, "Phone")
        {
            _setUp = UI.MakeButton("Set up", delegate { Do(App.Svc.PhonePair); }, true);
            _turnOff = UI.MakeButton("Turn off\u2026", delegate
            {
                if (Sure("Turn off the phone view?\n\nThe online copy is deleted, and your phones get no more updates. Everything on this PC stays as it is.", "Turn off", "Keep it on")) Do(App.Svc.PhoneUnpair);
            }, false);
            _show = UI.MakeButton("Show code", delegate { Do(App.Svc.PhoneNewCode); }, true);
            _hide = UI.MakeButton("Hide code", delegate { HideCode(); }, false);
            UI.Tonal(_hide);
            _copy = UI.MakeButton("Copy link", delegate { CopyLink(); }, false);
            _disconnect = UI.MakeButton("Disconnect phones\u2026", delegate
            {
                if (Sure("Disconnect every phone?\n\nThe online copy is deleted and a new one is made, with a new key. Each phone has to scan a new code before it gets anything again.", "Disconnect", "Cancel")) Do(App.Svc.PhoneDisconnect);
            }, false);

            _state = new PhoneBlock(true, _setUp, _turnOff) { TopLeft = true, TopRight = true };
            _pair = new PhoneBlock(false, _show, _hide, _copy, _disconnect);
            _gets = new PhoneBlock(false) { BottomLeft = true };
            _gets.Say("What your phone gets", Theme.Fg, null, Service.PhoneGets);
            _never = new PhoneBlock(false) { BottomRight = true };
            _never.Say("What never leaves this PC", Theme.Fg, null, Service.PhoneKeeps);

            // the page scrolls in a panel of its own, like Settings: how tall it is changes with what it shows
            var page = new PhonePage(DialogUi.Note(About, DialogUi.PageWidth), _state, _pair, _gets, _never, DialogUi.Note(Service.PhoneRelaySees, DialogUi.PageWidth)) { Dock = DockStyle.Top };
            var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(Theme.Px(18)), BackColor = Theme.Bg };
            scroller.Controls.Add(page);
            Controls.Add(scroller);

            _timer.Tick += delegate { Look(); };
            _timer.Start();
            FormClosed += delegate { _timer.Stop(); _timer.Dispose(); Forget(); };
            Look();
            Place(620, 560);
        }

        bool Sure(string question, string yes, string no)
        {
            return Msg.Show(this, question, "Time Tracker", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, yes, no) == DialogResult.Yes;
        }

        /// <summary>One of the four: done on this PC at once, and the relay hears of it in a run of its own.</summary>
        void Do(Action what)
        {
            try { what(); PhoneLink.Now(); }
            catch (Exception ex) { Fail(ex); }
            Look();
        }

        void HideCode() { Forget(); Look(); }

        /// <summary>The code goes from the screen, and the next run takes it from the relay, where it would stay good for whoever
        /// has a picture of it.</summary>
        void Forget()
        {
            if (App.Svc.PhoneCodeNow.Step == PhoneCodeStep.None) return;
            App.Svc.PhoneForgetCode();
            PhoneLink.Now();
        }

        void CopyLink()
        {
            string link = App.Svc.PhoneCodeNow.Link;
            if (link == null) return;
            try { Copy(link); }
            catch (System.Runtime.InteropServices.ExternalException) { Fail(new UserException("Another program is using the clipboard. Try again in a moment.")); return; }
            _copy.MinimumSize = _copy.Size;   // the buttons beside it stay where they are
            _copy.Text = "Copied";
        }

        /// <summary>Shows how things are now: on the timer, and after every button.</summary>
        public void Look()
        {
            if (IsDisposed) return;
            DateTime now = App.Svc.Clock();
            PhoneCodeInfo code = App.Svc.PhoneCodeNow;
            if (code.Link != _link)
            {
                _link = code.Link;
                _since = now;
                _copy.Text = "Copy link";
            }
            // two minutes are over, the clock was set back, or the window was closed with the code on it
            if (_link != null && ((now - _since).TotalSeconds >= ShowFor || now < _since || !App.Visible))
            {
                Forget();
                code = App.Svc.PhoneCodeNow;
                _link = code.Link;
            }

            PhoneInfo s = App.Svc.PhoneStatus(now);
            bool on = s.Mode == PhoneMode.On || s.Mode == PhoneMode.Problem;
            _state.Say(s.Mode == PhoneMode.On ? "On" : s.Mode == PhoneMode.Off ? "Off" : s.Mode == PhoneMode.Problem ? "Problem" : "Not available",
                       s.Mode == PhoneMode.On ? Theme.Good : s.Mode == PhoneMode.Problem ? Theme.Warn : Theme.Fg, s.Text, null);
            _state.Offer(_setUp, s.Mode == PhoneMode.Off);
            _state.Offer(_turnOff, on);

            bool shown = code.Step == PhoneCodeStep.Ready, waiting = code.Step == PhoneCodeStep.Waiting;
            _pair.Shown = on;
            _pair.Code.Text = shown ? code.Link : "";
            _pair.Say(shown ? "Point your phone's camera at this code" : waiting ? "Getting a code ready\u2026" : "Pair a phone",
                      Theme.Fg,
                      shown ? "This code works once, for ten minutes, and hides itself after two. Don't share a picture of it.\n\nIf your phone says the code was already used and that wasn't a phone of yours, choose Disconnect phones\u2026 to lock it out."
                      : waiting ? "This takes a moment."
                      : code.Text ?? "Show a code and point your phone's camera at it. Every phone needs a code of its own.", null);
            _pair.Offer(_show, !shown);
            _show.Enabled = !waiting;
            _pair.Offer(_hide, shown);
            _pair.Offer(_copy, shown);
            _pair.Offer(_disconnect, on);
        }
    }

    /// <summary>The page's content, one thing under the other: the note, the blocks (2 px apart; the last two side by side where
    /// there is room) and the line under them. As tall as that takes at its width.</summary>
    sealed class PhonePage : Panel
    {
        readonly Label _note, _under;
        readonly PhoneBlock _state, _pair, _gets, _never;
        bool _busy;

        public PhonePage(Label note, PhoneBlock state, PhoneBlock pair, PhoneBlock gets, PhoneBlock never, Label under)
        {
            _note = note; _state = state; _pair = pair; _gets = gets; _never = never; _under = under;
            BackColor = Theme.Bg;
            Controls.AddRange(new Control[] { note, state, pair, gets, never, under });
            foreach (PhoneBlock b in new[] { state, pair, gets, never }) b.Changed += Arrange;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }

        void Arrange()
        {
            if (_busy || Width <= 0) return;
            _busy = true;
            SuspendLayout();
            try
            {
                int gap = Theme.Px(2), y = 0, w = ClientSize.Width;
                _note.MaximumSize = new Size(Math.Min(w, DialogUi.PageWidth), 0);
                _note.Location = Point.Empty;
                y = _note.PreferredHeight + Theme.Px(14);
                foreach (PhoneBlock b in new[] { _state, _pair })
                {
                    b.Visible = b.Shown;
                    if (!b.Shown) continue;
                    b.Bounds = new Rectangle(0, y, w, b.HeightAt(w));
                    y += b.Height + gap;
                }
                bool beside = w >= Theme.Px(560);
                int left = beside ? (w - gap) / 2 : w, right = beside ? w - gap - left : w;
                int h = _gets.HeightAt(left), h2 = _never.HeightAt(right);
                if (beside) h = h2 = Math.Max(h, h2);
                _gets.BottomLeft = beside; _never.BottomLeft = !beside;
                _gets.Bounds = new Rectangle(0, y, left, h);
                _never.Bounds = new Rectangle(beside ? left + gap : 0, beside ? y : y + h + gap, right, h2);
                y = _never.Bottom + Theme.Px(14);
                _under.MaximumSize = _note.MaximumSize;
                _under.Location = new Point(0, y);
                Height = y + _under.PreferredHeight + Theme.Px(4);
            }
            finally { ResumeLayout(false); _busy = false; }
        }
    }

    /// <summary>A block of the Phone page: a heading, a text or a list of lines, the code (left of them, above them where it is
    /// narrow) and its buttons, under the text or, in the first block, to the right.</summary>
    public sealed class PhoneBlock : Panel
    {
        readonly Label _title, _text;
        readonly List<Label> _lines = new List<Label>();
        readonly Button[] _buttons;
        readonly HashSet<Button> _offered = new HashSet<Button>();
        readonly bool _aside;
        string _said = "";
        internal readonly QrView Code;
        internal bool TopLeft, TopRight, BottomLeft, BottomRight;   // the round corners: the ends of the run of blocks
        internal event Action Changed = delegate { };

        /// <summary>aside: the buttons stand to the right of the text.</summary>
        internal PhoneBlock(bool aside, params Button[] buttons)
        {
            _aside = aside; _buttons = buttons;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface1;   // what its controls take for the colour behind them
            _title = UI.MakeLabel("", Theme.BaseBold, Theme.Fg);
            _text = UI.MakeLabel("", Theme.Small, Theme.Muted);
            Code = new QrView { Visible = false };
            Controls.Add(Code); Controls.Add(_title); Controls.Add(_text);
            foreach (Button b in buttons) { b.Margin = new Padding(0); b.Visible = false; Controls.Add(b); }
            Code.TextChanged += delegate { Changed(); };
        }

        bool _shown = true;
        /// <summary>Whether the page has it now.</summary>
        internal bool Shown { get { return _shown; } set { if (_shown != value) { _shown = value; Changed(); } } }

        public string Title { get { return _title.Text; } }
        public string Says { get { return _text.Text; } }

        internal void Say(string title, Color color, string text, string[] lines)
        {
            string all = title + "\n" + text;
            _title.ForeColor = color;
            if (lines == null && all == _said) return;
            _said = all;
            _title.Text = title;
            _text.Text = text ?? "";
            if (lines != null) foreach (string line in lines) { Label l = UI.MakeLabel(line, Theme.Small, Theme.Muted); _lines.Add(l); Controls.Add(l); }
            Changed();
        }

        internal void Offer(Button b, bool offered)
        {
            if (offered == _offered.Contains(b)) return;
            if (offered) _offered.Add(b); else _offered.Remove(b);
            b.Visible = offered;
            Changed();
        }

        static Size Fits(Label l, int width) { return l.GetPreferredSize(new Size(width, 0)); }

        /// <summary>Puts everything in its place for this width; returns the height that takes.</summary>
        internal int HeightAt(int width)
        {
            int pad = Theme.Px(16), gap = Theme.Px(8), y = Theme.Px(12), x = pad, room = width - 2 * pad, bottom = 0;
            int ink = Theme.Px(4);   // a label's letters start this far inside it: the code and the buttons stand level with them
            bool code = Code.Text.Length > 0;
            Code.Visible = code;
            if (code)
            {
                Code.Location = new Point(pad + ink, pad);
                if (width >= Code.Width + Theme.Px(280)) { x += ink + Code.Width + Theme.Px(14); room = width - pad - x; y = pad; bottom = Code.Bottom + pad; }
                else y = Code.Bottom + Theme.Px(12);
            }
            int asideWidth = 0;
            if (_aside) foreach (Button b in _buttons) if (_offered.Contains(b)) asideWidth += b.PreferredSize.Width + gap;
            int words = room - asideWidth;

            _title.MaximumSize = new Size(words, 0);
            _title.Location = new Point(x, y);
            y += Fits(_title, words).Height;
            if (_text.Text.Length > 0)
            {
                y += Theme.Px(2);
                _text.MaximumSize = new Size(words, 0);
                _text.Location = new Point(x, y);
                y += Fits(_text, words).Height;
            }
            int dent = Theme.Px(12);
            foreach (Label l in _lines)
            {
                y += Theme.Px(5);
                l.MaximumSize = new Size(words - dent, 0);
                l.Location = new Point(x + dent, y);
                y += Fits(l, words - dent).Height;
            }
            if (_aside)
            {
                int bx = x + words + gap, tall = 0;
                foreach (Button b in _buttons) if (_offered.Contains(b)) tall = Math.Max(tall, b.PreferredSize.Height);
                bottom = Math.Max(y + Theme.Px(12), tall + 2 * Theme.Px(12));
                foreach (Button b in _buttons)
                    if (_offered.Contains(b)) { b.Location = new Point(bx, (bottom - b.PreferredSize.Height) / 2); bx += b.PreferredSize.Width + gap; }
                return bottom;
            }
            // under the text, on as many lines as they take
            int at = x + ink, line = 0;
            foreach (Button b in _buttons)
            {
                if (!_offered.Contains(b)) continue;
                Size s = b.PreferredSize;
                if (line == 0) y += Theme.Px(12);
                else if (at + s.Width > x + room) { at = x + ink; y += line + gap; line = 0; }
                b.Location = new Point(at, y);
                at += s.Width + gap;
                line = Math.Max(line, s.Height);
            }
            return Math.Max(bottom, y + line + Theme.Px(_buttons.Length > 0 ? 16 : 14));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.BackOf(this));
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            Func<bool, float> r = round => (round ? 16 : 4) * Theme.S;
            using (GraphicsPath p = UI.Corners(new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), r(TopLeft), r(TopRight), r(BottomRight), r(BottomLeft)))
            using (var br = new SolidBrush(BackColor)) g.FillPath(br, p);
            // a dot before each line of a list, in the middle of its first line's small letters
            int d = Theme.Px(5), first = TextRenderer.MeasureText("x", Theme.Small).Height / 2 + Theme.Px(1);
            using (var br = new SolidBrush(Theme.Muted))
                foreach (Label l in _lines) g.FillEllipse(br, l.Left - Theme.Px(12) + Theme.Px(4), l.Top + first - d / 2, d, d);
        }
    }

    /// <summary>A QR code (its Text), black on a white tile in both themes, as cameras like it, with the quiet zone of four modules
    /// the standard asks for. Every module is the same whole number of pixels.</summary>
    sealed class QrView : Control
    {
        const int Quiet = 4;
        bool[,] _dark = new bool[0, 0];
        static int Module { get { return Math.Max(2, Theme.Px(5)); } }

        public QrView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = "The code to scan";
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            _dark = Text.Length > 0 ? Qr.Encode(Text) : new bool[0, 0];
            int side = Text.Length > 0 ? (_dark.GetLength(0) + 2 * Quiet) * Module : 0;
            Size = new Size(side, side);
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.BackOf(this));
            UI.FillRound(g, 0, 0, Width, Height, 12, Color.White);
            g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.None;
            int m = Module, n = _dark.GetLength(0);
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    if (_dark[r, c]) g.FillRectangle(Brushes.Black, (Quiet + c) * m, (Quiet + r) * m, m, m);
        }
    }
}
