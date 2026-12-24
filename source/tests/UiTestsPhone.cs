using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using TimeTracker;

/// <summary>The phone view's network side (Phone.cs), the real thing, against a listener on this PC only.</summary>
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

    static void TestPhoneHttp()
    {
        Eq("", PhoneLink.Relay, "phone http: this exe has no relay");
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
}
