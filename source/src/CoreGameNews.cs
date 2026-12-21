using System;
using System.Collections.Generic;
using System.Globalization;

namespace TimeTracker
{
    // What the game says about a badge you earned: the notification and the window's card (BadgeEvent), and the
    // "Recently earned" row of the Progress page (RecentBadges). Nothing is stored: it all comes from the badges.
    public static partial class Game
    {
        /// <summary>A day as "Today", "Yesterday", "5 days ago", else "Dec 2" (with the year when it's another one).</summary>
        public static string WhenText(string day, DateTime today)
        {
            DateTime d;
            if (!Fmt.TryParseDay(day, out d)) return "";
            int ago = (int)Math.Round((today.Date - d).TotalDays);
            if (ago <= 0) return "Today";
            if (ago == 1) return "Yesterday";
            if (ago < 7) return ago + " days ago";
            return d.Year == today.Year ? Fmt.ShortDay(d) : d.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
        }

        /// <summary>The badges earned last, newest first (the better tier first within a day), one per family: the
        /// highest tier stands for the ones under it. Setup badges have no day of their own, so they aren't here.</summary>
        public static List<Badge> RecentBadges(List<Badge> badges, int max)
        {
            var best = new Dictionary<string, int>();   // family -> index of its highest earned tier (tiers are in order)
            for (int i = 0; i < badges.Count; i++)
                if (badges[i].Earned && !badges[i].NoDate) best[badges[i].Family] = i;
            var order = new List<int>(best.Values);
            order.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(badges[b].EarnedDay, badges[a].EarnedDay);
                if (c == 0) c = TierWeight(badges[b].Tier).CompareTo(TierWeight(badges[a].Tier));
                return c != 0 ? c : a.CompareTo(b);
            });
            return order.GetRange(0, Math.Min(Math.Max(0, max), order.Count)).ConvertAll(i => badges[i]);
        }

        /// <summary>How many badges (every tier counts) were earned in the last so many days, today included.</summary>
        public static int EarnedInLast(List<Badge> badges, int days, DateTime today)
        {
            string from = Fmt.Iso(today.AddDays(1 - days));
            int n = 0;
            foreach (Badge b in badges) if (b.Earned && !b.NoDate && string.CompareOrdinal(b.EarnedDay, from) >= 0) n++;
            return n;
        }

        /// <summary>The news about one badge: what you did for it, and its story as detail lines.</summary>
        public static GameEvent BadgeEvent(Badge b, List<Badge> all)
        {
            string name = b.Name + (b.Tier == SpecialTier ? "" : " (" + b.TierName + ")");
            return new GameEvent
            {
                Kind = "badge", Tier = b.Tier, Glyph = b.Glyph, Art = b.Art, Name = name, Xp = b.Xp,
                Title = "Badge unlocked: " + name, Text = b.Text + ". +" + Num(b.Xp) + " XP", Details = BadgeStory(b, all)
            };
        }

        /// <summary>Several badges at once as one piece of news, so a big day isn't a pile of notifications.</summary>
        public static GameEvent BadgesEvent(List<GameEvent> events, List<Badge> all)
        {
            int best = 0, xp = 0, earned = 0;
            foreach (GameEvent e in events) { xp += e.Xp; if (TierWeight(e.Tier) > TierWeight(best)) best = e.Tier; }
            foreach (Badge b in all) if (b.Earned) earned++;
            const int named = 3;
            string list = string.Join(", ", events.GetRange(0, Math.Min(named, events.Count)).ConvertAll(e => e.Name).ToArray());
            return new GameEvent
            {
                Kind = "badge", Tier = best, Glyph = "ribbon", Art = "many", Xp = xp, Title = events.Count + " badges unlocked!", Name = events.Count + " badges",
                Text = list + (events.Count > named ? " and " + (events.Count - named) + " more" : ""),
                Details = new List<string> { "+" + Num(xp) + " XP in all", Num(earned) + " of " + Num(all.Count) + " badges" }
            };
        }

        /// <summary>The lines under a new badge, most telling first: where the tier sits and how long it took, what the hours
        /// come to, the next tier's goal, and the collection. The badge counts as earned even if it isn't yet.</summary>
        static List<string> BadgeStory(Badge b, List<Badge> all)
        {
            int earned = 0, section = 0, inSection = 0, kind = 0, inKind = 0, tiers = 0, index = 0;
            Badge before = null, next = null;
            foreach (Badge x in all)
            {
                bool self = x.Id == b.Id, got = x.Earned || self;
                if (got) earned++;
                if (x.Section == b.Section) { section++; if (got) inSection++; }
                if (x.Tier == b.Tier && x.Secret == b.Secret) { kind++; if (got) inKind++; }   // the same medal: golds, secrets...
                if (x.Family != b.Family) continue;
                tiers++;
                if (self) index = tiers;
                else if (index == 0) before = x;
                else if (next == null && !x.Earned) next = x;
            }

            var lines = new List<string>();
            if (b.Secret) lines.Add("Secret badge: " + inKind + " of " + kind + " found");
            else if (b.Tier == SpecialTier) lines.Add("One-off badge: " + inKind + " of " + kind + " earned");
            else
            {
                string s = "Tier " + index + " of " + tiers;
                int days = before == null || before.EarnedDay == null || b.EarnedDay == null ? 0
                    : (int)Math.Round((Fmt.ParseDay(b.EarnedDay) - Fmt.ParseDay(before.EarnedDay)).TotalDays);
                if (days > 0) s += " · " + Times(days, "day") + " after " + before.TierName;
                if (inKind == 1) s += " · your first " + b.TierName + " badge!";
                lines.Add(s);
            }
            if (b.IsTime && b.Target >= 100 * 3600) lines.Add("That's " + Times(Math.Floor(b.Target / 86400), "day") + " around the clock");
            if (next != null) lines.Add("Next, " + next.TierName + ": " + next.Text);
            else if (tiers > 1) lines.Add("That was the last tier: " + b.Name + " is complete!");
            lines.Add(Num(earned) + " of " + Num(all.Count) + " badges" + (b.Secret ? "" : " · " + inSection + " of " + section + " in " + b.Section));
            return lines;
        }
    }
}
