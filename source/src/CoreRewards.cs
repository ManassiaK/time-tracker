using System;
using System.Collections.Generic;

namespace TimeTracker
{
    /// <summary>Something a level unlocks: a look (colour, confetti, card frame, title) or a small perk. Immutable and
    /// shared: whether it's unlocked is just level >= Level, so it never drifts from the replayed history.</summary>
    public sealed class Reward
    {
        public readonly string Kind, Key, Name, Text;   // Kind: color | confetti | frame | title | perk
        public readonly int Level;

        public Reward(string kind, string key, int level, string name, string text)
        {
            Kind = kind; Key = key; Level = level; Name = name; Text = text;
        }

        public string Id { get { return Kind + "|" + Key; } }
        public bool IsDefault { get { return Level <= 1; } }
    }

    // The rewards for levelling up. Only the user's choices are stored (settings.ini game_color, game_confetti,
    // game_frame, game_title); everything else follows from the level. Colours, confetti shapes and frames are drawn
    // by the UI (GamePaint, ConfettiForm), keyed by Reward.Key; this file only knows names, levels and title words.
    public static partial class Game
    {
        public static readonly string[] LookKinds = { "color", "confetti", "frame", "title" };

        public static readonly Reward[] Rewards =
        {
            new Reward("color", "default", 1, "Default colour", "The standard blue"),
            new Reward("confetti", "classic", 1, "Classic confetti", "Paper confetti from both corners"),
            new Reward("frame", "plain", 1, "Plain frame", "A thin border round your player card"),
            new Reward("title", "auto", 1, "Automatic title", "Your title follows your habits"),

            new Reward("color", "teal", 5, "Lagoon colour", "A teal level pill, XP bar and card"),
            new Reward("frame", "bronze", 5, "Bronze frame", "A bronze border round your player card"),
            new Reward("color", "violet", 10, "Amethyst colour", "A violet level pill, XP bar and card"),
            new Reward("title", "timekeeper", 12, "Timekeeper title", "Call yourself a Timekeeper"),
            new Reward("confetti", "stars", 15, "Stars confetti", "A burst of stars"),
            new Reward("frame", "silver", 15, "Silver frame", "A silver border round your player card"),
            new Reward("color", "rose", 20, "Rose colour", "A rose level pill, XP bar and card"),
            new Reward("confetti", "yours", 25, "Confetti in your colour", "Confetti in shades of your colour"),
            new Reward("title", "taskmaster", 25, "Taskmaster title", "Call yourself a Taskmaster"),
            new Reward("perk", "freeze3", 25, "A third freeze slot", "Hold up to 3 streak freezes"),
            new Reward("frame", "gold", 30, "Gold frame", "A double gold border round your player card"),
            new Reward("perk", "bonusquest", 30, "Bonus quest", "A fourth, optional quest each day"),
            new Reward("color", "obsidian", 35, "Obsidian colour", "A graphite level pill, XP bar and card"),
            new Reward("title", "focusmonk", 35, "Focus Monk title", "Call yourself a Focus Monk"),
            new Reward("confetti", "fireworks", 40, "Fireworks", "Three bursts of fireworks"),
            new Reward("title", "chronomancer", 45, "Chronomancer title", "Call yourself a Chronomancer"),
            new Reward("color", "gold", 50, "Gold colour", "A gold level pill, XP bar and card"),
            new Reward("frame", "platinum", 50, "Platinum frame", "A double platinum border round your player card"),
            new Reward("confetti", "goldshower", 60, "Gold shower", "Gold falling from the top"),
            new Reward("title", "grandmaster", 60, "Grandmaster title", "Call yourself a Grandmaster"),
            new Reward("perk", "freeze4", 60, "A fourth freeze slot", "Hold up to 4 streak freezes"),
            new Reward("color", "aurora", 70, "Aurora colour", "A teal-to-violet gradient"),
            new Reward("frame", "diamond", 80, "Diamond frame", "A diamond border with corner gems"),
            new Reward("title", "luminary", 80, "Luminary title", "Call yourself a Luminary"),
            new Reward("title", "timelord", 90, "Time Lord title", "Call yourself a Time Lord"),
            new Reward("color", "prism", 100, "Prism colour", "A rainbow gradient"),
            // past 100: a Regular user (~8 h a day) gets here at ~9 months; these last until ~2 years (tools.bat sim prints the levels)
            new Reward("title", "archivist", 110, "Archivist title", "Call yourself an Archivist"),
            new Reward("color", "sapphire", 120, "Sapphire colour", "A deep indigo level pill, XP bar and card"),
            new Reward("frame", "master", 130, "Master frame", "An emerald border with corner gems"),
            new Reward("confetti", "snow", 140, "Snowfall", "Soft flakes drifting down"),
            new Reward("title", "chronarch", 150, "Chronarch title", "Call yourself a Chronarch"),
            new Reward("color", "nebula", 160, "Nebula colour", "An indigo-to-magenta gradient"),
            new Reward("frame", "legend", 170, "Legend frame", "A crimson border with a gold inner ring and gems"),
        };

        static readonly Dictionary<string, string> TitleWords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "timekeeper", "Timekeeper" }, { "taskmaster", "Taskmaster" }, { "focusmonk", "Focus Monk" }, { "chronomancer", "Chronomancer" },
            { "grandmaster", "Grandmaster" }, { "luminary", "Luminary" }, { "timelord", "Time Lord" },
            { "archivist", "Archivist" }, { "chronarch", "Chronarch" }
        };

        public const int FreezeBase = 2;              // freeze slots before the perks
        public const int BonusQuestLevel = 30, BonusQuestXp = 25;

        /// <summary>How many streak freezes you can hold at a level: 2, 3 from level 25, 4 from level 60.</summary>
        public static int FreezeMaxFor(int level) { return level >= 60 ? 4 : level >= 25 ? 3 : FreezeBase; }

        /// <summary>The next reward above a level (the first one listed if several share it), or null past the last.</summary>
        public static Reward NextReward(int level)
        {
            foreach (Reward r in Rewards) if (r.Level > level) return r;
            return null;
        }

        /// <summary>Everything unlocked at that reward's level (several rewards can share a level).</summary>
        public static List<Reward> RewardsAt(int level)
        {
            var list = new List<Reward>();
            foreach (Reward r in Rewards) if (r.Level == level) list.Add(r);
            return list;
        }

        /// <summary>Rewards unlocked by going from one level to another: after &lt; Level &lt;= upTo, in level order.</summary>
        public static List<Reward> RewardsBetween(int after, int upTo)
        {
            var list = new List<Reward>();
            foreach (Reward r in Rewards) if (r.Level > after && r.Level <= upTo) list.Add(r);
            return list;
        }

        /// <summary>The distinct levels that unlock something (above 1), in order.</summary>
        public static List<int> RewardLevels()
        {
            var list = new List<int>();
            foreach (Reward r in Rewards) if (r.Level > 1 && (list.Count == 0 || list[list.Count - 1] != r.Level)) list.Add(r.Level);
            return list;
        }

        public static List<Reward> RewardsOf(string kind)
        {
            var list = new List<Reward>();
            foreach (Reward r in Rewards) if (r.Kind == kind) list.Add(r);
            return list;
        }

        public static Reward FindReward(string kind, string key)
        {
            if (key == null) return null;
            foreach (Reward r in Rewards) if (r.Kind == kind && r.Key == key) return r;
            return null;
        }

        public static string DefaultKey(string kind)
        {
            foreach (Reward r in Rewards) if (r.Kind == kind && r.IsDefault) return r.Key;
            return "";
        }

        /// <summary>The key to draw with: the chosen one if it exists and is unlocked at this level, else the default.</summary>
        public static string Equipped(string kind, string chosen, int level)
        {
            Reward r = FindReward(kind, chosen);
            return r != null && r.Level <= level ? r.Key : DefaultKey(kind);
        }

        /// <summary>The word a title reward puts after your rank ("Timekeeper"), or null for the automatic title.</summary>
        public static string TitleWord(string key)
        {
            string w;
            return key != null && TitleWords.TryGetValue(key, out w) ? w : null;
        }

        /// <summary>"Rose colour, Stars confetti and 2 more", for the level-up notification.</summary>
        public static string RewardList(List<Reward> list, int show)
        {
            var names = new List<string>();
            for (int i = 0; i < list.Count && i < show; i++) names.Add(list[i].Name);
            string s = string.Join(", ", names.ToArray());
            if (list.Count > show) s += " and " + (list.Count - show) + " more";
            return s;
        }
    }

    /// <summary>What to draw the game with: the chosen keys, each already checked against the level.</summary>
    public sealed class Look
    {
        public string Color = "default", Confetti = "classic", Frame = "plain", Title = "auto";

        public string Of(string kind)
        {
            switch (kind)
            {
                case "color": return Color;
                case "confetti": return Confetti;
                case "frame": return Frame;
                case "title": return Title;
            }
            return null;
        }
    }

    public sealed partial class Service
    {
        /// <summary>The looks to draw with for a game state: your choices, each falling back to the default while
        /// it's locked (the choice itself is kept, so it comes back with the level).</summary>
        public Look GetLook(GameState g)
        {
            Settings s = _store.GetSettings();
            int lv = g != null ? g.Level : 1;
            return new Look
            {
                Color = Game.Equipped("color", s.GameColor, lv), Confetti = Game.Equipped("confetti", s.GameConfetti, lv),
                Frame = Game.Equipped("frame", s.GameFrame, lv), Title = Game.Equipped("title", s.GameTitle, lv)
            };
        }

        /// <summary>Choose a look: kind is color, confetti, frame or title; key "" (or the default's) goes back to the default.</summary>
        public void SetLook(string kind, string key)
        {
            if (Array.IndexOf(Game.LookKinds, kind) < 0) throw new UserException("Unknown kind of reward: " + kind);
            key = key ?? "";
            if (key.Length > 0)
            {
                Reward r = Game.FindReward(kind, key);
                if (r == null) throw new UserException("Unknown reward: " + key);
                int lv = GetGame().Level;
                if (r.Level > lv) throw new UserException("Reach level " + r.Level + " to use " + r.Name + ".");
                if (r.IsDefault) key = "";
            }
            string k = key;
            _store.EditSettings(s =>
            {
                if (kind == "color") s.GameColor = k;
                else if (kind == "confetti") s.GameConfetti = k;
                else if (kind == "frame") s.GameFrame = k;
                else s.GameTitle = k;
            });
            if (k.Length > 0) _store.AddMilestone("look|" + kind + "|" + k);   // looks tried, for the "Fashion Week" badge
            _store.Save();
        }
    }
}
