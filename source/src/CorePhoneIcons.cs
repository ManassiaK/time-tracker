using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace TimeTracker
{
    /// <summary>An icon for the phone: a PNG of 64 x 64 at most. Plate: 0 = it shows on any ground, 1 = it is dark and needs a pale plate
    /// behind it in the dark look, 2 = it is pale and needs a dark one in the light look.</summary>
    public sealed class PhoneIcon { public byte[] Png; public int Plate; }

    // The icons of the most used apps and websites, for the phone (docs/phone/PROTOCOL.md, section 3): up to 16 blobs, "i-0" to
    // "i-f", so that one new app sends a small part again and not all. Drawing them reads files, so it is done seldom: when the
    // list of who gets one is another, and once a month for an app that has a new icon. No picture is made in here.
    public sealed partial class Service
    {
        public const int PhoneIconApps = 100, PhoneIconSites = 60, PhoneIconBytes = 14000, PhoneIconsBlob = 60000;
        const int PhoneIconsLook = 3600;   // seconds between two looks at the list

        /// <summary>The icon of an app (its key) or, with true, of a well-known website; null when there is none. PhoneIcons.cs has the
        /// real one. Without it, as in most tests, no icon is ever sent.</summary>
        public Func<string, bool, PhoneIcon> PhoneIconOf;

        /// <summary>Who gets an icon, the most used first: Name is the app's key or the site, Id how the phone looks it up.</summary>
        sealed class PhoneFace { public string Name, Id; public bool Site; public long Ms; }

        List<PhoneFace> PhoneFaces(byte[] appKey)
        {
            _tracker.Commit();
            var apps = new List<PhoneFace>();
            foreach (var kv in _store.SecondsByApp())
                if (UsageStore.StoredMs(kv.Value) > 0) apps.Add(new PhoneFace { Name = kv.Key, Ms = UsageStore.StoredMs(kv.Value) });

            var sums = new Dictionary<string, long>(StringComparer.Ordinal);   // the site in all browsers together
            foreach (var kv in _store.StatSums(null, null, StatKeys.Prefix(StatKeys.Site)))
            {
                string[] p = kv.Key.Split(Sep);
                if (p.Length < 3 || !PhoneNames.SiteOk(p[2]) || Sites.KnownName(p[2]) == null) continue;
                string site = PhoneNames.Site(p[2]);
                long ms;
                sums.TryGetValue(site, out ms);
                sums[site] = ms + UsageStore.StoredMs(kv.Value);
            }
            var sites = new List<PhoneFace>();
            foreach (var kv in sums) sites.Add(new PhoneFace { Name = kv.Key, Id = kv.Key, Site = true, Ms = kv.Value });

            foreach (List<PhoneFace> list in new[] { apps, sites })
            {
                list.Sort((a, b) => a.Ms != b.Ms ? b.Ms.CompareTo(a.Ms) : string.CompareOrdinal(a.Name, b.Name));
                int most = list == apps ? PhoneIconApps : PhoneIconSites;
                if (list.Count > most) list.RemoveRange(most, list.Count - most);
            }
            foreach (PhoneFace f in apps) f.Id = PhoneCrypto.AppId(appKey, f.Name);
            apps.AddRange(sites);
            return apps;
        }

        /// <summary>What says whether the icons have to be made again: who gets one, whatever the order, and the month.</summary>
        string PhoneFacesKey(List<PhoneFace> faces)
        {
            List<string> ids = faces.ConvertAll(f => (f.Site ? "s" : "a") + f.Id);
            ids.Sort(string.CompareOrdinal);
            return PhoneHash("1 " + Fmt.Iso(Today).Substring(0, 7) + "\n" + string.Join("\n", ids.ToArray()));
        }

        /// <summary>The last digit of the blob an icon is in: an app's id is as good as random, a site's name is made so.</summary>
        static string PhoneShelf(PhoneFace f)
        {
            if (!f.Site) return f.Id.Substring(0, 1);
            using (var sha = SHA256.Create()) return PhoneCrypto.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(f.Id))).Substring(0, 1);
        }

        /// <summary>The icon blobs (last digit -> JSON), only those with an icon in them.</summary>
        public SortedDictionary<string, string> PhoneIconBlobs(byte[] appKey) { return PhoneIconBlobs(PhoneFaces(appKey)); }

        SortedDictionary<string, string> PhoneIconBlobs(List<PhoneFace> faces)
        {
            var shelves = new SortedDictionary<string, SortedDictionary<string, PhoneIcon>[]>(StringComparer.Ordinal);
            var bytes = new Dictionary<string, int>();
            foreach (PhoneFace f in faces.FindAll(x => !x.Site)) PhoneShelve(shelves, bytes, f);
            foreach (PhoneFace f in faces.FindAll(x => x.Site)) PhoneShelve(shelves, bytes, f);

            var blobs = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var shelf in shelves)
            {
                PhoneJson j = new PhoneJson().Obj().Key("v").Whole(1);
                for (int site = 0; site < 2; site++)
                {
                    j.Key(site == 0 ? "apps" : "sites").Obj();
                    foreach (var kv in shelf.Value[site]) j.Key(kv.Key).Arr().Whole(kv.Value.Plate).Text(PhoneCrypto.B64Url(kv.Value.Png)).EndArr();
                    j.EndObj();
                }
                blobs[shelf.Key] = j.EndObj().ToString();
            }
            return blobs;
        }

        void PhoneShelve(SortedDictionary<string, SortedDictionary<string, PhoneIcon>[]> shelves, Dictionary<string, int> bytes, PhoneFace f)
        {
            PhoneIcon icon = PhoneIconOf != null ? PhoneIconOf(f.Name, f.Site) : null;
            if (icon == null || icon.Png == null || icon.Png.Length > PhoneIconBytes) return;
            string shelf = PhoneShelf(f);
            int had, more = icon.Png.Length + Encoding.UTF8.GetByteCount(f.Id) + 12;
            bytes.TryGetValue(shelf, out had);
            if (had + more > PhoneIconsBlob) return;   // the more used ones are in already
            bytes[shelf] = had + more;
            SortedDictionary<string, PhoneIcon>[] two;
            if (!shelves.TryGetValue(shelf, out two))
                shelves[shelf] = two = new[] { new SortedDictionary<string, PhoneIcon>(StringComparer.Ordinal), new SortedDictionary<string, PhoneIcon>(StringComparer.Ordinal) };
            two[f.Site ? 1 : 0][f.Id] = icon;
        }

        /// <summary>The icons in a run: once the phone has every month, looked at once an hour and when the names changed. False: the
        /// run ends here.</summary>
        bool PhoneIconsUp(PhoneRun run, bool named)
        {
            PhoneFeed f = run.Feed;
            if (PhoneIconOf == null) return true;
            lock (_phoneGate) f.IconsWait = run.Sent.All == 0 || run.Sent.Head == null;
            if (f.IconsWait || (!named && run.Sent.IconsKey != null && f.IconsLooked > 0 && run.U >= f.IconsLooked && run.U - f.IconsLooked < PhoneIconsLook)) return true;

            lock (_phoneGate) f.IconsLooked = 0;   // cut off on the way, the next run looks again
            List<PhoneFace> faces = PhoneFaces(f.AppKey);
            string key = PhoneFacesKey(faces);
            if (key != run.Sent.IconsKey)
            {
                SortedDictionary<string, string> blobs = PhoneIconBlobs(faces);
                foreach (char c in "0123456789abcdef")
                {
                    string shelf = c.ToString(), name = "i-" + shelf, json, had;
                    blobs.TryGetValue(shelf, out json);
                    run.Sent.Icons.TryGetValue(shelf, out had);
                    if (json != null)
                    {
                        string hash = PhoneHash(json);
                        if (hash == had ? !PhoneFits(run, name) : !PhonePut(run, name, json, hash, s => s.Icons[shelf] = hash)) return false;
                    }
                    else if (had != null && !PhoneGone(run, name, s => s.Icons.Remove(shelf))) return false;
                }
                if (!PhoneNote(run, s => s.IconsKey = key)) return false;
            }
            lock (_phoneGate) f.IconsLooked = run.U;
            return true;
        }
    }
}
