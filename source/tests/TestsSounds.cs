using System;
using System.Collections.Generic;
using TimeTracker;

static partial class T
{
    /// <summary>A WAV's samples (checks the header on the way).</summary>
    static short[] WavSamples(byte[] wav, string what)
    {
        Check(wav.Length > 44 && wav[0] == 'R' && wav[1] == 'I' && wav[2] == 'F' && wav[3] == 'F' && wav[8] == 'W' && wav[12] == 'f', what + ": a RIFF/WAVE file");
        Eq(Synth.Rate, BitConverter.ToInt32(wav, 24), what + ": 44.1 kHz");
        Eq((short)16, BitConverter.ToInt16(wav, 34), what + ": 16-bit");
        int data = BitConverter.ToInt32(wav, 40);
        Eq(wav.Length - 44, data, what + ": the data size matches");
        Eq(wav.Length - 8, BitConverter.ToInt32(wav, 4), what + ": the RIFF size matches");
        var pcm = new short[data / 2];
        Buffer.BlockCopy(wav, 44, pcm, 0, data);
        return pcm;
    }

    static void TestSounds()
    {
        Near(440, Synth.Hz("A4"), "A4 is 440 Hz");
        Check(Math.Abs(Synth.Hz("C6") - 1046.502) < 0.01 && Math.Abs(Synth.Hz("F#5") - 739.989) < 0.01 && Math.Abs(Synth.Hz("Bb4") - 466.164) < 0.01, "note names");

        var cases = new[] { new object[] { SoundBank.Level, 0, SoundBank.LevelPeak, 1.2 }, new object[] { SoundBank.Badge, 1, SoundBank.BadgePeak, 1.0 },
            new object[] { SoundBank.Badge, Game.TopTier, SoundBank.BadgePeak, 1.0 }, new object[] { SoundBank.Quest, 0, SoundBank.QuestPeak, 0.3 } };
        foreach (object[] c in cases)
        {
            string what = c[0] + " " + c[1];
            short[] pcm = WavSamples(SoundBank.Get((string)c[0], (int)c[1]), what);
            double seconds = (double)pcm.Length / Synth.Rate, peak = 0;
            foreach (short v in pcm) peak = Math.Max(peak, Math.Abs((double)v) / short.MaxValue);
            Check(seconds > 0.1 && seconds <= (double)c[3], what + ": short (" + seconds + " s)");
            Check(Math.Abs(peak - (double)c[2]) < 0.002, what + ": as loud as set, no louder (" + peak + ")");
            Check(pcm[0] == 0 && Math.Abs((int)pcm[pcm.Length - 1]) <= 1, what + ": starts and ends silent (no click)");
        }
        Check(SoundBank.Get(SoundBank.Quest) == SoundBank.Get(SoundBank.Quest), "a sound is made once, then reused");
        Check(SoundBank.Get(SoundBank.Badge, Game.SpecialTier) == SoundBank.Get(SoundBank.Badge, 3), "a one-off badge rings like gold");
        Check(SoundBank.Get(SoundBank.Badge, 1) != SoundBank.Get(SoundBank.Badge, 2), "each tier has its own pitch");
        Check(SoundBank.Rank(SoundBank.Level) > SoundBank.Rank(SoundBank.Badge) && SoundBank.Rank(SoundBank.Badge) > SoundBank.Rank(SoundBank.Quest), "level > badge > quest");

        // which sound goes with news
        int tier;
        Eq(null, SoundBank.ForNews(null, out tier), "no news, no sound");
        Eq(null, SoundBank.ForNews(new List<GameEvent>(), out tier), "empty news, no sound");
        var badges = new List<GameEvent> { new GameEvent { Kind = "badge", Tier = 2 }, new GameEvent { Kind = "badge", Tier = Game.SpecialTier }, new GameEvent { Kind = "badge", Tier = 5 } };
        Eq(SoundBank.Badge, SoundBank.ForNews(badges, out tier), "badges: the badge sound");
        Eq(5, tier, "for the best tier");
        badges.Add(new GameEvent { Kind = "level", Level = 7 });
        Eq(SoundBank.Level, SoundBank.ForNews(badges, out tier), "a level-up wins over badges");

        // the quest tap: a quest that was open is done
        Func<bool[], GameState> state = done =>
        {
            var g = new GameState();
            for (int i = 0; i < done.Length; i++) g.Quests.Add(new Quest { Id = "q" + i, Target = 1, Progress = done[i] ? 1 : 0.5 });
            return g;
        };
        Check(SoundBank.QuestDone(state(new[] { false, false }), state(new[] { true, false })), "a quest done: tap");
        Check(!SoundBank.QuestDone(state(new[] { true, false }), state(new[] { true, false })), "nothing new: quiet");
        Check(!SoundBank.QuestDone(null, state(new[] { true, true })), "the first look: quiet");
        Check(!SoundBank.QuestDone(state(new[] { true, true }), state(new[] { false, false })), "a new day: quiet");

        // the setting: on by default, saved
        string dir = NewDir();
        var svc = Svc(new UsageStore(dir), new DateTime(2026, 12, 3));
        Check(svc.Sounds, "sounds are on by default");
        svc.SetSounds(false);
        Check(!new UsageStore(dir).GetSettings().Sounds, "sounds off is saved");
    }
}
