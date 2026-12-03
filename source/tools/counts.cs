using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TimeTracker;

/// <summary>Badge numbers straight from the badge table (the README and docs/GAME.md quote some; TestDocs checks them).
/// Usage: counts.exe outDir</summary>
static class Counts
{
    static int Main(string[] args)
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var families = (IEnumerable)typeof(Game).GetField("Families", Any).GetValue(null);
        int special = 0, input = 0, env = 0, meta = 0, hidden = 0;
        var perSection = new Dictionary<string, int[]>();   // families, badges
        foreach (object f in families)
        {
            Type t = f.GetType();
            Func<string, object> get = n => { FieldInfo fi = t.GetField(n, Any); return fi == null ? null : fi.GetValue(f); };
            Func<string, bool> flag = n => { object v = get(n); return v is bool && (bool)v; };
            if (flag("Special")) special++;
            if (flag("Input")) input++;
            if (flag("Env")) env++;
            if (flag("Meta")) meta++;
            if (get("Hidden") != null) hidden++;
            string sec = (string)get("Section") ?? "?";
            int[] c;
            if (!perSection.TryGetValue(sec, out c)) perSection[sec] = c = new int[2];
            c[0]++; c[1] += ((Array)get("Tiers")).Length;
        }
        Console.WriteLine(Game.BadgeCount + " badges in " + Game.FamilyCount + " families: " + Game.SecretFamilyCount + " secret, " + special + " one-off, "
            + input + " keyboard & mouse, " + env + " setup, " + meta + " about badges, " + hidden + " hidden where they can't be earned");
        foreach (string s in Game.Sections)
        {
            int[] c;
            if (perSection.TryGetValue(s, out c)) Console.WriteLine("  " + s + ": " + c[0] + " families, " + c[1] + " badges");
        }
        return 0;
    }
}
