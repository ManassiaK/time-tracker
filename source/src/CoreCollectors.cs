using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>What a collector may know about the sample in front, besides the sample itself.</summary>
    public sealed class CollectInfo
    {
        public bool Private;                 // a private / incognito window: no page or document names
        public bool TrackSites, TrackDocs;   // the Settings switches
        public bool Spicy;                   // Settings: spicy content (off: no "spicy" title flag)
        public HashSet<string> Ignored;      // apps you chose not to track
        public SiteNames Names;              // the site names already in your data
    }

    /// <summary>
    /// One extra thing the tracker counts per day, as stats keys (<see cref="StatKeys"/>). Each second the tracker asks every
    /// collector which keys the coming interval belongs to (only while you're active), and when that interval ends it adds its
    /// length to each key. Usage rows, the timeline and PC-on time stay inline in <c>Tracker.Tick</c> (the hot path).
    /// A new tracked thing is a collector, added to <see cref="Tracker.Collectors"/>: <c>Tick</c> and <c>Sample</c> stay
    /// as they are. Something only Windows can tell (a call, a song) comes in as a probe, a <c>Func</c> that
    /// <c>WinPlatform</c> passes in and that runs only while you're active (see <see cref="ProbeCollector"/>).
    /// A collector that throws is logged and skipped for that second; the others still count.
    /// </summary>
    public abstract class Collector
    {
        public readonly string Name;   // for the log

        protected Collector(string name) { Name = name; }

        /// <summary>Add the stats keys for this sample to <paramref name="keys"/> (none is fine).</summary>
        public abstract void Capture(Sample sample, CollectInfo info, List<string> keys);

        /// <summary>The ones every tracker has, in the order they were counted before collectors (the stats file keeps it).</summary>
        public static List<Collector> Standard()
        {
            return new List<Collector> { new SiteCollector(), new DocCollector(), new TitleFlagCollector(), new ScreenCollector(), new ProjectCollector() };
        }
    }

    /// <summary>Websites (Settings: track websites), from the address bar, or the tab title where that can't be read.</summary>
    public sealed class SiteCollector : Collector
    {
        public SiteCollector() : base("sites") { }
        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            if (!info.TrackSites || info.Private) return;
            string site = s.Host != null ? Sites.NameOf(s.Host, s.Exe, s.Title, info.Names) : Extract.SiteOf(s.Exe, s.Title);
            if (site != null) keys.Add(StatKeys.Of(StatKeys.Site, s.Exe, site));
        }
    }

    /// <summary>Documents, from editor and Office titles (Settings: track documents).</summary>
    public sealed class DocCollector : Collector
    {
        public DocCollector() : base("docs") { }
        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            if (!info.TrackDocs || info.Private) return;
            string doc = Extract.DocOf(s.Exe, s.Title);
            if (doc != null) keys.Add(StatKeys.Of(StatKeys.Doc, s.Exe, doc));
        }
    }

    /// <summary>Title flags for the badges (Extract.TitleFlags: a video call, a film...), with websites on.</summary>
    public sealed class TitleFlagCollector : Collector
    {
        public TitleFlagCollector() : base("title flags") { }
        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            if (!info.TrackSites || info.Private) return;
            string[] flags = Extract.TitleFlags(s.Exe, s.Title);
            if (flags != null)
                foreach (string f in flags)
                    if (info.Spicy || f != Spicy.Flag) keys.Add(StatKeys.Of(StatKeys.TitleFlag, s.Exe, f));
        }
    }

    /// <summary>Projects: the workspace or folder in an editor's title (Settings: track documents), across apps.</summary>
    public sealed class ProjectCollector : Collector
    {
        public ProjectCollector() : base("projects") { }
        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            if (!info.TrackDocs || info.Private) return;
            string project = Extract.ProjectOf(s.Exe, s.Title);
            if (project != null) keys.Add(StatKeys.Of(StatKeys.Project, s.Exe, project));
        }
    }

    /// <summary>Apps showing on the other screens (Sample.Others), ignored ones and repeats left out: Insights > Other screens.</summary>
    public sealed class ScreenCollector : Collector
    {
        public ScreenCollector() : base("other screens") { }
        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            if (s.Others == null) return;
            var seen = new List<string>();
            foreach (string o in s.Others)
                if (!string.IsNullOrEmpty(o) && !info.Ignored.Contains(o) && !seen.Contains(o))
                {
                    seen.Add(o);
                    keys.Add(StatKeys.Of(StatKeys.Screen, o));
                }
        }
    }

    /// <summary>
    /// Apps that Windows says are doing something (using the microphone, playing sound), from a probe that returns exe
    /// names: each is credited as <c>StatKeys.Of(kind, exe)</c>, ignored apps and repeats left out. With
    /// <paramref name="skipFront"/>, the app in front is left out too (listening counts only what plays behind it).
    /// </summary>
    public sealed class AppProbeCollector : Collector
    {
        readonly string _kind;
        readonly Func<string[]> _probe;
        readonly bool _skipFront;

        public AppProbeCollector(string kind, Func<string[]> probe, bool skipFront) : base(kind)
        {
            _kind = kind; _probe = probe; _skipFront = skipFront;
        }

        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            string[] apps = _probe();
            if (apps == null) return;
            var seen = new List<string>();
            foreach (string a in apps)
            {
                string exe = (a ?? "").ToLowerInvariant();
                if (exe.Length == 0 || seen.Contains(exe) || (info.Ignored != null && info.Ignored.Contains(exe))) continue;
                if (_skipFront && exe == AppNames.FileOf(s.Exe)) continue;   // probes give file names, the sample a key
                seen.Add(exe);
                keys.Add(StatKeys.Of(_kind, exe));
            }
        }
    }

    /// <summary>
    /// A collector fed by a probe:<paramref name="probe"/> returns names (or null) for the sample in front, and each name is
    /// credited as <c>StatKeys.Of(kind, name)</c>. The probe runs once a second while you're active, on the tracker thread:
    /// keep it fast.
    /// </summary>
    public sealed class ProbeCollector : Collector
    {
        readonly string _kind;
        readonly Func<Sample, string[]> _probe;

        public ProbeCollector(string kind, Func<Sample, string[]> probe) : base(kind) { _kind = kind; _probe = probe; }

        public override void Capture(Sample s, CollectInfo info, List<string> keys)
        {
            string[] names = _probe(s);
            if (names != null) foreach (string n in names) if (!string.IsNullOrEmpty(n)) keys.Add(StatKeys.Of(_kind, n));
        }
    }
}
