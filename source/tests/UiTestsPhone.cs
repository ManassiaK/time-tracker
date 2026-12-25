using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using TimeTracker;

/// <summary>The phone view's network side (Phone.cs), the real thing, against a listener on this PC only; and its page.</summary>
static partial class UiTests
{
    /// <summary>Takes one connection after another on 127.0.0.1, notes each request as it came and gives the next answer.</summary>
    sealed class CannedRelay : IDisposable
    {
        readonly TcpListener _l = new TcpListener(IPAddress.Loopback, 0);
        readonly Queue<string> _answers = new Queue<string>();
        public string Head = ""; public byte[] Body;   // of the last request
        public int WaitMs;
        public readonly string Url;

        public CannedRelay()
        {
            _l.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)_l.LocalEndpoint).Port;
            new Thread(Serve) { IsBackground = true }.Start();
        }
        public void Dispose() { _l.Stop(); }

        void Serve()
        {
            try { for (;;) using (TcpClient c = _l.AcceptTcpClient()) One(c.GetStream()); }
            catch (SocketException) { }   // stopped
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        void One(NetworkStream s)
        {
            try
            {
                s.ReadTimeout = 10000;
                var head = new StringBuilder();
                int b;
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && (b = s.ReadByte()) >= 0) head.Append((char)b);
                int length = 0;
                foreach (string line in head.ToString().Split('\n'))
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.Substring(15).Trim());
                var body = new byte[length];
                for (int got = 0, n; got < length && (n = s.Read(body, got, length - got)) > 0; got += n) { }
                Head = head.ToString(); Body = body;
                string answer;
                lock (_answers) answer = _answers.Dequeue();
                if (WaitMs > 0) Thread.Sleep(WaitMs);
                byte[] a = Encoding.ASCII.GetBytes(answer);
                s.Write(a, 0, a.Length);
            }
            catch (IOException) { }
        }

        /// <summary>What Http makes of this answer. headers: "Name: value" lines, apart by "|".</summary>
        public PhoneReply Ask(PhoneRequest q, string status, string headers, string body)
        {
            lock (_answers)
                _answers.Enqueue(status == "" ? "" : "HTTP/1.1 " + status + "\r\n" + (headers == "" ? "" : headers.Replace("|", "\r\n") + "\r\n") + (status.StartsWith("204") ? "" : "Content-Length: " + body.Length + "\r\n") + "Connection: close\r\n\r\n" + body);
            return PhoneLink.Http(Url, q);
        }
    }

    /// <summary>The icons as they are sent (PhoneIcons.cs): from an exe, from the kept copy when that is gone, and a website's.</summary>
    static void TestPhonePictures()
    {
        string dir = NewDir(), exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var store = new UsageStore(dir);
        store.UpsertApp("explorer.exe", exe, null); store.UpsertApp("gone.exe", @"C:\nowhere\gone.exe", null); store.UpsertApp("pathless.exe", null, null);
        var svc = new Service(store, new Tracker(store, () => null, p => null, 1.0), () => DateTime.Today);
        Func<PhoneIcon, Bitmap> read = i => { using (var ms = new MemoryStream(i.Png)) using (Image img = Image.FromStream(ms)) return new Bitmap(img); };
        PhoneIcon a = PhoneIcons.For(svc, "explorer.exe", false), again = PhoneIcons.For(svc, "explorer.exe", false);
        Check(a != null && a.Png.Length <= Service.PhoneIconBytes && Convert.ToBase64String(a.Png) == Convert.ToBase64String(again.Png), "phone icons: an exe's, and twice the same bytes");
        using (Bitmap b = read(a)) Check(b.Width == 64 && b.Height == 64, "phone icons: 64 px");
        Check(!Directory.Exists(Path.Combine(dir, "icons")), "phone icons: making them writes nothing");
        Check(PhoneIcons.For(svc, "gone.exe", false) == null && PhoneIcons.For(svc, "pathless.exe", false) == null && PhoneIcons.For(svc, "never.exe", false) == null, "phone icons: none for an exe that is gone");
        using (Bitmap b = read(a)) MainForm.KeptIcon(dir, "gone.exe", b);
        PhoneIcon kept = PhoneIcons.For(svc, "gone.exe", false);
        Check(kept != null && kept.Png.Length > 200, "phone icons: but for the copy that the window kept");

        PhoneIcon site = PhoneIcons.For(svc, "GitHub", true), tube = PhoneIcons.For(svc, "YouTube", true);
        Check(site != null && tube != null && tube.Plate == 0, "phone icons: a website's");
        Check(PhoneIcons.For(svc, "kottke.org", true) == null, "phone icons: none for a site not on the list");
        int none = 0, plates = 0;
        foreach (string name in Sites.Known().Keys) { PhoneIcon i = PhoneIcons.For(svc, name, true); if (i == null) none++; else if (i.Plate != 0) plates++; }
        Check(none < 20 && plates > 20, "phone icons: nearly every well-known site has one (" + none + " have none), and some need a plate (" + plates + ")");

        // one that can't be packed at 64 px goes smaller
        using (var busy = new Bitmap(64, 64))
        {
            var dice = new Random(3);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) busy.SetPixel(x, y, Color.FromArgb(dice.Next(256), dice.Next(256), dice.Next(256)));
            PhoneIcon i = PhoneIcons.Small(busy);
            Check(i != null && i.Png.Length <= Service.PhoneIconBytes, "phone icons: a busy one still fits");
            using (Bitmap b = read(i)) Check(b.Width == 48, "phone icons: at 48 px");
        }
        using (var dark = new Bitmap(64, 64))
        {
            using (Graphics g = Graphics.FromImage(dark)) g.FillEllipse(Brushes.Black, 8, 8, 48, 48);
            Check(PhoneIcons.Small(dark).Plate == 1, "phone icons: a black one needs a pale plate");
            using (Graphics g = Graphics.FromImage(dark)) g.FillEllipse(Brushes.White, 7, 7, 50, 50);
            Check(PhoneIcons.Small(dark).Plate == 2, "phone icons: a white one a dark plate");
        }
    }

    static void TestPhoneHttp()
    {
        Check(exeRelay == "" || System.Text.RegularExpressions.Regex.IsMatch(exeRelay, @"^https://[a-z0-9-]+(\.[a-z0-9-]+)+$"), "phone http: the relay's address is none, or https and a host, no slash after it: " + exeRelay);
        const string own = "Access-Control-Allow-Origin: https://manassiak.github.io";
        var body = new byte[200000];
        new Random(1).NextBytes(body);
        var put = new PhoneRequest { Method = "PUT", Path = "/v1/f/00ff/m-2026-12", Token = "abc-_123", Body = body };
        var take = new PhoneRequest { Method = "POST", Path = "/v1/p/00ff/take" };
        var delete = new PhoneRequest { Method = "DELETE", Path = "/v1/f/00ff", Token = "abc-_123" };
        string address;
        using (var relay = new CannedRelay())
        {
            address = relay.Url;
            PhoneReply r = relay.Ask(put, "200 OK", own + "|Content-Type: application/json", "{\"every\":300}");
            Check(r.Status == 200 && r.FromRelay && r.RetryAfter == 0 && Encoding.ASCII.GetString(r.Body) == "{\"every\":300}", "phone http: an upload's answer");
            Check(relay.Head.StartsWith("PUT /v1/f/00ff/m-2026-12 HTTP/1.1\r\n") && relay.Head.Contains("\r\nAuthorization: Bearer abc-_123\r\n") && relay.Head.Contains("\r\nContent-Type: application/octet-stream\r\n") && relay.Head.Contains("\r\nContent-Length: 200000\r\n"), "phone http: what an upload says: " + relay.Head);
            Check(relay.Head.Contains("\r\nUser-Agent: TimeTracker/") && relay.Head.IndexOf("\r\nOrigin:", StringComparison.OrdinalIgnoreCase) < 0 && relay.Head.IndexOf("\r\nExpect:", StringComparison.OrdinalIgnoreCase) < 0, "phone http: a name, no origin, no question first");
            Check(PhoneCrypto.Hex(relay.Body) == PhoneCrypto.Hex(body), "phone http: the body arrives whole");
            Eq(201, relay.Ask(put, "201 Created", own, "{}").Status, "phone http: 201");

            r = relay.Ask(delete, "204 No Content", own, "");
            Check(r.Status == 204 && r.FromRelay && r.Body.Length == 0 && relay.Head.StartsWith("DELETE /v1/f/00ff HTTP/1.1\r\n") && relay.Body.Length == 0, "phone http: a delete, and an answer without a body");
            r = relay.Ask(take, "200 OK", own, "TT01");
            Check(r.Status == 200 && relay.Head.StartsWith("POST /v1/p/00ff/take HTTP/1.1\r\n") && relay.Head.Contains("\r\nContent-Length: 0\r\n") && !relay.Head.Contains("Authorization"), "phone http: a request without a body or a token: " + relay.Head);

            r = relay.Ask(put, "401 Unauthorized", own, "{}");
            Check(r.Status == 401 && r.FromRelay, "phone http: a 401 is an answer, not an error");
            r = relay.Ask(put, "429 Too Many Requests", own + "|Retry-After: 7200", "{}");
            Check(r.Status == 429 && r.RetryAfter == 7200, "phone http: how long to wait");
            r = relay.Ask(put, "503 Service Unavailable", own + "|Retry-After: Thu, 24 Dec 2026 10:00:00 GMT", "");
            Check(r.Status == 503 && r.RetryAfter == 0, "phone http: a wait that isn't in seconds is none");

            r = relay.Ask(put, "200 OK", "Content-Type: text/html", "<html>Sign in</html>");
            Check(r.Status == 200 && !r.FromRelay, "phone http: a page of somebody else's");
            r = relay.Ask(put, "407 Proxy Authentication Required", "Access-Control-Allow-Origin: *", "");
            Check(!r.FromRelay, "phone http: nor is this the relay");
            r = relay.Ask(put, "302 Found", "Location: " + relay.Url + "/elsewhere", "");
            Check(r.Status == 302 && !r.FromRelay && relay.Head.StartsWith("PUT /v1/f/"), "phone http: it follows nobody");

            relay.WaitMs = 700;
            Eq(200, relay.Ask(put, "200 OK", own, "{}").Status, "phone http: a slow answer");
            relay.WaitMs = 0;
            Eq(0, relay.Ask(put, "", "", "").Status, "phone http: cut off without an answer");
            r = relay.Ask(put, "200 OK", own, new string('x', 100000));
            Check(r.Status == 200 && r.Body.Length < 80000, "phone http: an endless answer isn't read to its end");
        }
        PhoneReply none = PhoneLink.Http(address, put);
        Check(none.Status == 0 && !none.FromRelay, "phone http: nobody there");
    }

    // ------------------------------------------------------------------ the page
    /// <summary>What lies on a made-up relay, as far as the page can tell: codes (false: used) and what was asked, in order.</summary>
    sealed class PageRelay
    {
        public readonly Dictionary<string, bool> Codes = new Dictionary<string, bool>();
        public readonly List<string> Asked = new List<string>();
        public bool Down;

        public PhoneReply Answer(PhoneRequest q)
        {
            if (Down) return new PhoneReply();
            string[] p = q.Path.Split('/');
            Asked.Add(q.Method + " " + (p.Length > 4 ? p[4] : p[2]));
            int status = q.Method == "DELETE" ? 204 : 200;
            if (p[2] == "p" && p.Length == 4) { Codes[p[3]] = true; status = 201; }
            else if (p[2] == "p") { status = Codes[p[3]] ? 200 : 410; Codes[p[3]] = false; }
            return new PhoneReply { Status = status, FromRelay = true };
        }

        /// <summary>Whether a phone that has this link would still get the key.</summary>
        public bool Good(string link) { bool there; return Codes.TryGetValue(IdOf(link), out there) && there; }
        public void Use(string link) { Codes[IdOf(link)] = false; }
        static string IdOf(string link) { return PhoneCrypto.Hex(PhoneCrypto.Derive(PhoneCrypto.FromB64Url(link.Substring(Service.PhoneLinkStart.Length))).Id); }
    }

    /// <summary>Tools > Phone, on the window of AllPages, which was made while there was a relay's address.</summary>
    static void PhonePage(MainForm form, Service svc)
    {
        var relay = new PageRelay();
        DateTime now = DateTime.Now;
        string copied = null;
        Action<string> copy = PhoneDialog.Copy;
        Action run = () => svc.PhoneSync(now, relay.Answer);
        try
        {
            svc.Clock = () => now;
            svc.PhoneProtect = WinPlatform.Protect; svc.PhoneUnprotect = WinPlatform.Unprotect;
            PhoneDialog.Copy = link => copied = link;
            PhoneLink.Now = run;

            ToolStripItem item = null;
            foreach (ToolStripItem it in form.ToolsMenu.Items) if (it.Text == "Phone") item = it;
            Check(item != null, "phone page: it is in Tools, with a relay");
            if (item == null) return;
            item.PerformClick(); Application.DoEvents();
            var p = (PhoneDialog)form.TopDialog;
            Func<string, bool> offers = text => Find<Button>(p).Exists(b => b.Text == text && b.Visible);
            Check(p.State.Title == "Not available" && !offers("Set up") && !p.Pair.Visible, "phone page: a copy that may not send offers nothing: " + p.State.Says);
            svc.PhoneMaySend = true;
            p.Look();
            Check(p.State.Title == "Off" && p.State.Says.StartsWith("Nothing is sent.") && !p.Pair.Visible, "phone page: off: " + p.State.Says);
            CheckPhoneBlocks(form, p, "off");
            Eq(0, relay.Asked.Count, "phone page: looking at it asks nothing");

            Press(p, "Set up");
            Check(p.State.Title == "On" && p.State.Says == "Sending older months\u2026" && p.Pair.Visible && !offers("Set up"), "phone page: Set up: " + p.State.Title + ", " + p.State.Says);
            Eq("PUT names, PUT head", string.Join(", ", relay.Asked.ToArray()), "phone page: which sends at once");
            CheckPhoneBlocks(form, p, "on");

            relay.Down = true;
            Press(p, "Show code");
            Check(p.ShownLink == null && p.Pair.Says.StartsWith("No connection") && offers("Show code"), "phone page: no code without the internet: " + p.Pair.Says);
            relay.Down = false;
            PhoneLink.Now = delegate { };   // it takes its time
            Press(p, "Show code");
            Check(p.Pair.Title == "Getting a code ready\u2026" && p.ShownLink == null && !Find<Button>(p).Find(b => b.Text == "Show code").Enabled, "phone page: a code on its way: " + p.Pair.Title);
            PhoneLink.Now = run;
            run(); p.Look();
            string first = p.ShownLink;
            Check(first != null && first.Length == 70 && relay.Good(first) && !offers("Show code") && offers("Hide code"), "phone page: and there it is");
            CheckPhoneBlocks(form, p, "with its code");
            CheckQr(p, first);

            Press(p, "Copy link");
            Check(copied == first && offers("Copied"), "phone page: Copy link");
            PhoneDialog.Copy = link => { throw new System.Runtime.InteropServices.ExternalException(); };
            Check(Boxes(DialogResult.OK, () => Press(p, "Copied")).StartsWith("Another program is using the clipboard"), "phone page: a clipboard in use");

            Press(p, "Hide code");
            Check(p.ShownLink == null && !relay.Good(first) && p.Pair.Title == "Pair a phone" && offers("Show code"), "phone page: a hidden code is good for nobody");
            Press(p, "Show code");
            string second = p.ShownLink;
            Check(second != null && second != first && relay.Good(second) && offers("Copy link"), "phone page: every code is a new one");
            relay.Use(second);
            now = now.AddSeconds(119); p.Look();
            Eq(second, p.ShownLink, "phone page: it stays for two minutes");
            now = now.AddSeconds(1); p.Look();
            Check(p.ShownLink == null && p.Pair.Says == "A phone used this code.", "phone page: then it hides itself, and says what became of it: " + p.Pair.Says);
            Press(p, "Show code");
            string third = p.ShownLink;
            now = now.AddHours(-1); p.Look();
            Check(p.ShownLink == null && !relay.Good(third), "phone page: a clock that is set back can't keep it there");
            now = now.AddHours(1);

            byte[] k, w, k2;
            Service.ReadPhoneKey(svc.Store.Dir, WinPlatform.Unprotect, out k, out w);
            relay.Asked.Clear();
            string box = Boxes(DialogResult.No, () => Press(p, "Disconnect phones\u2026"));
            Check(box.StartsWith("Disconnect every phone?") && boxDefault == MessageBoxDefaultButton.Button2 && relay.Asked.Count == 0, "phone page: Disconnect asks first, and No changes nothing: " + box);
            Boxes(DialogResult.Yes, () => Press(p, "Disconnect phones\u2026"));
            Service.ReadPhoneKey(svc.Store.Dir, WinPlatform.Unprotect, out k2, out w);
            Check(p.State.Title == "On" && PhoneCrypto.Hex(k) != PhoneCrypto.Hex(k2) && relay.Asked[0] == "DELETE f" && relay.Asked.Contains("PUT head"), "phone page: Yes makes a new key: " + string.Join(", ", relay.Asked.ToArray()));

            // the page closes with a code on it, and so does the window
            Press(p, "Show code");
            string fourth = p.ShownLink;
            ClosePage(form, p);
            Check(fourth != null && !relay.Good(fourth), "phone page: leaving it takes the code back");
            form.Open("phone"); Application.DoEvents();
            p = (PhoneDialog)form.TopDialog;
            Press(p, "Show code");
            string fifth = p.ShownLink;
            form.Hide(); p.Look();
            Check(fifth != null && p.ShownLink == null && !relay.Good(fifth), "phone page: and so does closing the window");
            form.Show(); Application.DoEvents();

            relay.Asked.Clear();
            box = Boxes(DialogResult.No, () => Press(p, "Turn off\u2026"));
            Check(box.StartsWith("Turn off the phone view?") && boxDefault == MessageBoxDefaultButton.Button2 && p.State.Title == "On", "phone page: Turn off asks first: " + box);
            Boxes(DialogResult.Yes, () => Press(p, "Turn off\u2026"));
            Check(p.State.Title == "Off" && !p.Pair.Visible && string.Join(", ", relay.Asked.ToArray()) == "DELETE f" && !Service.ReadPhoneKey(svc.Store.Dir, WinPlatform.Unprotect, out k, out w), "phone page: and the online copy goes: " + string.Join(", ", relay.Asked.ToArray()));
            ClosePage(form, p);
        }
        finally
        {
            // the Service and these statics outlive the window, which must not be held (TestPages)
            svc.Clock = () => DateTime.Now; svc.PhoneMaySend = false;
            PhoneLink.Now = delegate { }; PhoneDialog.Copy = copy;
        }
    }

    /// <summary>The blocks one under the other, and everything on them inside and apart, also in the smallest window.</summary>
    static void CheckPhoneBlocks(MainForm form, PhoneDialog p, string when)
    {
        CheckPage(form, p);
        Size was = form.Size;
        foreach (Size size in new[] { was, form.MinimumSize })
        {
            form.Size = size; Application.DoEvents();
            List<PhoneBlock> blocks = Find<PhoneBlock>(p).FindAll(b => b.Visible);
            var wrong = new List<string>();
            for (int i = 0; i < blocks.Count; i++)
            {
                for (int j = 0; j < i; j++) if (blocks[i].Bounds.IntersectsWith(blocks[j].Bounds)) wrong.Add(blocks[i].Title + " over " + blocks[j].Title);
                if (blocks[i].Right > blocks[i].Parent.Width || blocks[i].Bottom > blocks[i].Parent.Height) wrong.Add(blocks[i].Title + " outside the page");
                var on = new List<Control>();
                foreach (Control c in blocks[i].Controls) if (c.Visible && c.Width > 0 && (c.Text.Length > 0 || !(c is Label))) on.Add(c);
                foreach (Control c in on)
                {
                    if (!blocks[i].ClientRectangle.Contains(c.Bounds)) wrong.Add("'" + Fmt.Clip(c.Text, 20) + "' outside " + blocks[i].Title);
                    foreach (Control o in on) if (o != c && o.Bounds.IntersectsWith(c.Bounds)) wrong.Add("'" + Fmt.Clip(c.Text, 20) + "' over '" + Fmt.Clip(o.Text, 20) + "'");
                }
            }
            Check(blocks.Count >= 3 && wrong.Count == 0, "phone page, " + when + ", " + size.Width + " wide: " + string.Join(", ", wrong.ToArray()));
        }
        form.Size = was; Application.DoEvents();
    }

    /// <summary>The code as it is painted: black where the encoder says so, white elsewhere, four modules of white around it.</summary>
    static void CheckQr(PhoneDialog p, string link)
    {
        Control view = Find<Control>(p).Find(c => c.Visible && c.Text == link);
        Check(view != null && view.Width == view.Height, "phone page: the code is square");
        if (view == null) return;
        bool[,] dark = Qr.Encode(link);
        int n = dark.GetLength(0), m = view.Width / (n + 8), bad = 0;
        Eq((n + 8) * m, view.Width, "phone page: whole pixels for every module");
        using (var b = new Bitmap(view.Width, view.Height))
        {
            view.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            for (int r = -3; r < n + 3; r++)
                for (int c = -3; c < n + 3; c++)
                {
                    bool black = r >= 0 && c >= 0 && r < n && c < n && dark[r, c];
                    foreach (int d in new[] { 0, m - 1 }) if (b.GetPixel((c + 4) * m + d, (r + 4) * m + d).ToArgb() != (black ? Color.Black : Color.White).ToArgb()) bad++;
                }
        }
        Eq(0, bad, "phone page: every module is as the encoder has it, to its corners");
    }
}
