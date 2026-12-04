using System;
using System.Collections.Generic;
using System.IO;
using TimeTracker;

/// <summary>The app's sounds as WAV files, to listen to after changing a recipe in CoreSounds.cs (SoundBank): the level-up,
/// the badge at every tier, the quest tap, and all.wav playing them in a row. Prints each one's length and loudness.
/// Usage: sounds.exe outDir</summary>
static class Sounds
{
    static int Main(string[] args)
    {
        string dir = args[0];
        foreach (string old in Directory.GetFiles(dir, "*.wav")) File.Delete(old);
        var all = new List<short>();
        Action<string, byte[], double> add = (name, wav, gap) =>
        {
            File.WriteAllBytes(Path.Combine(dir, name + ".wav"), wav);
            var pcm = new short[(wav.Length - 44) / 2];
            Buffer.BlockCopy(wav, 44, pcm, 0, pcm.Length * 2);
            Report(name, pcm);
            all.AddRange(pcm);
            all.AddRange(new short[(int)(gap * Synth.Rate)]);
        };
        add("level", SoundBank.Get(SoundBank.Level), 0.9);
        for (int tier = 1; tier <= Game.TopTier; tier++) add("badge-" + tier, SoundBank.Get(SoundBank.Badge, tier), 0.6);
        add("quest", SoundBank.Get(SoundBank.Quest), 0.6);
        File.WriteAllBytes(Path.Combine(dir, "all.wav"), Synth.Wav(all.ToArray()));
        Console.WriteLine("Sounds in " + Path.GetFullPath(dir) + " (all.wav plays them in a row)");
        return 0;
    }

    static void Report(string name, short[] pcm)
    {
        double peak = 0, sum = 0;
        foreach (short v in pcm) { peak = Math.Max(peak, Math.Abs((double)v)); sum += (double)v * v; }
        Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0,-8} {1,5:0} ms  peak {2,6:0.0} dB  rms {3,6:0.0} dB", name, pcm.Length * 1000.0 / Synth.Rate,
            Db(peak), Db(Math.Sqrt(sum / pcm.Length))));
    }

    static double Db(double v) { return v > 0 ? 20 * Math.Log10(v / short.MaxValue) : -999; }
}
