using System;
using System.Collections.Generic;
using System.IO;

namespace TimeTracker
{
    public sealed partial class Service
    {
        /// <summary>Sound effects on (settings.ini <c>sounds</c>).</summary>
        public bool Sounds { get { return _store.GetSettings().Sounds; } }

        public void SetSounds(bool on)
        {
            _store.EditSettings(s => s.Sounds = on);
            _store.Save();
        }
    }

    /// <summary>The app's sounds (marimba-like, the user's pick of three sample sets) and which one goes with what.
    /// Made once each, then cached. Playing them is the UI's job (<c>SoundFx</c>), only with the window in front.</summary>
    public static class SoundBank
    {
        public const string Level = "level", Badge = "badge", Quest = "quest";

        // a soft knock, then a warm tone that dies away quickly
        static readonly Timbre Wood = new Timbre { Ratios = new[] { 1, 3.93, 9.2 }, Amps = new[] { 1, 0.28, 0.05 }, Decays = new[] { 0.32, 0.06, 0.02 }, Attack = 0.0025 };
        static readonly Timbre Tap = new Timbre { Ratios = new[] { 1, 3.93 }, Amps = new[] { 1, 0.22 }, Decays = new[] { 0.09, 0.03 }, Attack = 0.002 };
        // a badge rings higher the better its tier (bronze .. legend, a pentatonic run; a one-off rings like gold)
        static readonly string[] BadgeNotes = { "G5", "A5", "C6", "D6", "E6", "G6", "A6" };
        public const double LevelPeak = 0.25, BadgePeak = 0.22, QuestPeak = 0.15;   // of full scale: -12, -13, -16.5 dB

        static readonly Dictionary<string, byte[]> Cache = new Dictionary<string, byte[]>();

        /// <summary>A sound as a WAV file: <see cref="Level"/>, <see cref="Quest"/>, or <see cref="Badge"/> for a tier.</summary>
        public static byte[] Get(string kind, int tier = 0)
        {
            string key = kind == Badge ? kind + Game.TierWeight(tier) : kind;
            lock (Cache)
            {
                byte[] wav;
                if (!Cache.TryGetValue(key, out wav)) Cache[key] = wav = Synth.Wav(Make(kind, tier));
                return wav;
            }
        }

        static short[] Make(string kind, int tier)
        {
            if (kind == Level)
                return Synth.ToPcm(Synth.Render(Wood,
                    new Note(0.000, Synth.Hz("E5"), 0.75, 0.5),
                    new Note(0.085, Synth.Hz("G5"), 0.85, 0.5),
                    new Note(0.170, Synth.Hz("C6"), 1.00, 0.9)), LevelPeak);
            if (kind == Badge)
            {
                double hz = Synth.Hz(BadgeNotes[Math.Max(1, Math.Min(BadgeNotes.Length, Game.TierWeight(tier))) - 1]);
                return Synth.ToPcm(Synth.Render(Wood, new Note(0, hz, 1.0, 0.9), new Note(0, hz * 1.5, 0.3, 0.63)), BadgePeak);
            }
            if (kind == Quest) return Synth.ToPcm(Synth.Render(Tap, new Note(0, Synth.Hz("A5"), 1.0, 0.2)), QuestPeak);
            throw new ArgumentException("no sound " + kind);
        }

        /// <summary>How much a sound matters: a bigger one is never cut short by a smaller one.</summary>
        public static int Rank(string kind) { return kind == Level ? 3 : kind == Badge ? 2 : 1; }

        /// <summary>The one sound for news from <c>NewGameEvents</c>: the level-up if there is one, else the best badge
        /// (its tier in <paramref name="tier"/>); null when there's nothing to hear.</summary>
        public static string ForNews(List<GameEvent> news, out int tier)
        {
            tier = 0;
            string kind = null;
            if (news == null) return null;
            foreach (GameEvent e in news)
            {
                if (e.Kind == "level") { tier = 0; return Level; }
                if (e.Kind == "badge" && (kind == null || Game.TierWeight(e.Tier) > Game.TierWeight(tier))) { kind = Badge; tier = e.Tier; }
            }
            return kind;
        }

        /// <summary>True when a quest that was open in <paramref name="before"/> is done in <paramref name="after"/> (the
        /// quest tap). A new day's quests start open, so a rollover never sounds.</summary>
        public static bool QuestDone(GameState before, GameState after)
        {
            if (before == null || after == null) return false;
            foreach (Quest q in after.Quests)
                if (q.Done)
                    foreach (Quest b in before.Quests)
                        if (b.Id == q.Id && !b.Done) return true;
            return false;
        }
    }

    /// <summary>How a note sounds: a few partials (sine waves at multiples of the note's pitch), each fading on its own.
    /// One fixed recipe per sound, so the app needs no sound files.</summary>
    public sealed class Timbre
    {
        public double[] Ratios = { 1 };        // partial pitch / note pitch
        public double[] Amps = { 1 };          // partial loudness
        public double[] Decays = { 0.3 };      // seconds for each partial to fall to 1/e
        public double Attack = 0.004;          // seconds to fade in (no click at the start)
        public double Drop = 1, DropTime = 0.03;   // the pitch starts Drop times higher and settles within DropTime (a "pop")
    }

    /// <summary>One note: when it starts, its pitch, how loud, and how long it may ring (it fades out by then).</summary>
    public struct Note
    {
        public double At, Hz, Gain, Length;
        public Note(double at, double hz, double gain, double length) { At = at; Hz = hz; Gain = gain; Length = length; }
    }

    /// <summary>Makes short sounds in memory: notes into samples, samples into a WAV file (16-bit mono).</summary>
    public static class Synth
    {
        public const int Rate = 44100;
        const double Fade = 0.03;   // seconds of fade at the end of every note

        /// <summary>The notes mixed together, at full scale (use <see cref="ToPcm"/> to set the loudness).</summary>
        public static double[] Render(Timbre t, params Note[] notes)
        {
            double end = 0;
            foreach (Note n in notes) end = Math.Max(end, n.At + n.Length);
            var mix = new double[(int)Math.Ceiling(end * Rate) + 1];
            foreach (Note n in notes) Add(mix, t, n);
            return mix;
        }

        static void Add(double[] mix, Timbre t, Note n)
        {
            int start = (int)Math.Round(n.At * Rate), count = (int)(n.Length * Rate);
            double fade = Math.Min(Fade, n.Length / 2);
            for (int p = 0; p < t.Ratios.Length; p++)
            {
                double phase = 0, hz = n.Hz * t.Ratios[p];
                if (hz >= Rate / 2.0) continue;
                for (int i = 0; i < count && start + i < mix.Length; i++)
                {
                    double s = (double)i / Rate;
                    double env = t.Amps[p] * Math.Exp(-s / t.Decays[p]);
                    if (s < t.Attack) env *= 0.5 - 0.5 * Math.Cos(Math.PI * s / t.Attack);
                    if (s > n.Length - fade) env *= 0.5 + 0.5 * Math.Cos(Math.PI * Math.Min(1, (s - (n.Length - fade)) / fade));
                    mix[start + i] += n.Gain * env * Math.Sin(phase);
                    double f = t.Drop == 1 ? hz : hz * (1 + (t.Drop - 1) * Math.Exp(-s / t.DropTime));
                    phase += 2 * Math.PI * f / Rate;
                }
            }
        }

        /// <summary>16-bit samples whose loudest point is <paramref name="peak"/> of full scale (0.25 is -12 dB).</summary>
        public static short[] ToPcm(double[] mix, double peak)
        {
            double max = 0;
            foreach (double v in mix) max = Math.Max(max, Math.Abs(v));
            double k = max > 0 ? peak * short.MaxValue / max : 0;
            var pcm = new short[mix.Length];
            for (int i = 0; i < mix.Length; i++) pcm[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(mix[i] * k)));
            return pcm;
        }

        /// <summary>A complete WAV file (PCM, 44.1 kHz, 16-bit, mono).</summary>
        public static byte[] Wav(short[] pcm)
        {
            using (var ms = new MemoryStream(44 + pcm.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + pcm.Length * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E' });
                w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(pcm.Length * 2);
                foreach (short s in pcm) w.Write(s);
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>A note's pitch in Hz from its name ("C6", "F#5", "Bb4"), equal temperament with A4 = 440 Hz.</summary>
        public static double Hz(string name)
        {
            int semi = "C D EF G A B".IndexOf(char.ToUpperInvariant(name[0]));
            int i = 1;
            if (name[i] == '#') { semi++; i++; } else if (name[i] == 'b') { semi--; i++; }
            int octave = int.Parse(name.Substring(i), System.Globalization.CultureInfo.InvariantCulture);
            return 440 * Math.Pow(2, (semi - 9 + 12 * (octave - 4)) / 12.0);
        }
    }
}
