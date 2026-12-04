using System;
using System.Diagnostics;

namespace TimeTracker
{
    /// <summary>
    /// Plays the app's sounds (<see cref="SoundBank"/>). Callers check the <c>sounds</c> setting and that the window is in
    /// front; this stays quiet during a call (microphone or camera in use) and never cuts a bigger sound short with a
    /// smaller one. Never throws.
    /// </summary>
    public static class SoundFx
    {
        /// <summary>Plays a sound (its kind and WAV bytes). Tests swap it for a recorder, so they never make a sound.</summary>
        public static Action<string, byte[]> Player = delegate(string kind, byte[] wav) { WinPlatform.PlayWav(wav); };
        /// <summary>A call is on: an app has the microphone or camera (the same check as Insights > Calls &amp; sound).</summary>
        public static Func<bool> InCall = delegate { return WinPlatform.CallApps().Length > 0; };

        const long StillPlaying = 1500;   // ms a sound counts as still playing, for the rank rule
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static long _lastAt = long.MinValue;
        static int _lastRank;

        /// <summary>Play <paramref name="kind"/> (a badge with its tier); false when it stayed quiet.</summary>
        public static bool Play(string kind, int tier = 0)
        {
            try
            {
                if (InCall()) return false;
                long now = Clock.ElapsedMilliseconds;
                int rank = SoundBank.Rank(kind);
                if (_lastAt != long.MinValue && now - _lastAt < StillPlaying && rank < _lastRank) return false;
                byte[] wav = SoundBank.Get(kind, tier);
                _lastAt = now;
                _lastRank = rank;
                Player(kind, wav);
                return true;
            }
            catch (Exception ex) { Log.Error("sound failed", ex); return false; }
        }

        /// <summary>Forget the last sound (for tests: the next one plays whatever it is).</summary>
        public static void Forget() { _lastAt = long.MinValue; _lastRank = 0; }
    }
}
