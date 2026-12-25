using System;
using System.IO;
using System.Net;

namespace TimeTracker
{
    /// <summary>The network side of the phone view (what is sent and when is in CorePhone.cs): one request to the relay and its
    /// answer, as docs/phone/PROTOCOL.md, section 4 has it. Call from a worker thread, never the UI thread.</summary>
    public static class PhoneLink
    {
        /// <summary>The relay's address, "https://..." without a slash at the end. Final: every published exe carries it. Empty (in the
        /// tests and tools\update.cs): nothing is ever sent.</summary>
        public static string Relay = "https://time-tracker-relay.quiet-harbor-relay.workers.dev";

        /// <summary>What everything goes through; the tests put their own here. The first argument is the relay's address.</summary>
        public static Func<string, PhoneRequest, PhoneReply> Send = Http;

        /// <summary>Has a run at once: the page (DialogsPhone.cs) calls it after a change. Program sets it; in a run on a copy of the data
        /// it does nothing, and the tests put their own here.</summary>
        public static Action Now = delegate { };

        /// <summary>Every answer of the relay's own carries this, for the page; one without it is a proxy's or a login page's.</summary>
        const string Page = "https://manassiak.github.io";
        const int MaxAnswer = 64 * 1024;

        /// <summary>Asks the relay. Never throws for the network: Status 0 is "no answer". No Origin header, ever: the relay
        /// refuses one that isn't the page's.</summary>
        public static PhoneReply Http(string relay, PhoneRequest q)
        {
            HttpWebRequest r = Updater.Request(relay + q.Path);
            r.UserAgent = "TimeTracker/" + Release.Version;   // Cloudflare turns requests without one away
            r.Method = q.Method;
            r.AllowAutoRedirect = false;                      // the token goes nowhere but the relay
            r.ServicePoint.Expect100Continue = false;
            if (q.Token != null) r.Headers[HttpRequestHeader.Authorization] = "Bearer " + q.Token;
            try
            {
                if (q.Body != null)
                {
                    r.ContentType = "application/octet-stream";
                    r.ContentLength = q.Body.Length;
                    // in pieces: the time-out is per piece, so a slow line has the time it needs
                    using (Stream s = r.GetRequestStream()) new MemoryStream(q.Body, false).CopyTo(s, 16 * 1024);
                }
                else if (q.Method == "POST") r.ContentLength = 0;
                using (var a = (HttpWebResponse)r.GetResponse()) return Read(a);
            }
            catch (WebException ex)
            {
                using (var a = ex.Response as HttpWebResponse)
                    try { if (a != null) return Read(a); }   // a 401, a 503: an answer like any other
                    catch (WebException) { }
                    catch (IOException) { }
            }
            catch (IOException) { }   // cut off in the middle
            return new PhoneReply();
        }

        static PhoneReply Read(HttpWebResponse a)
        {
            var reply = new PhoneReply { Status = (int)a.StatusCode, FromRelay = a.Headers["Access-Control-Allow-Origin"] == Page };
            int wait;
            if (int.TryParse(a.Headers[HttpResponseHeader.RetryAfter], System.Globalization.NumberStyles.None, Fmt.Inv, out wait)) reply.RetryAfter = wait;
            using (Stream s = a.GetResponseStream())
            using (var all = new MemoryStream())
            {
                var buf = new byte[4096];
                int n;
                while (all.Length < MaxAnswer && (n = s.Read(buf, 0, buf.Length)) > 0) all.Write(buf, 0, n);
                reply.Body = all.ToArray();
            }
            return reply;
        }
    }
}
