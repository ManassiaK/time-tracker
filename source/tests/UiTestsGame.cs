using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using TimeTracker;

/// <summary>The game in the window: the strip in the header, the Progress page, confetti and the rewards.</summary>
static partial class UiTests
{
    static void TestGameWindow()
    {
        using (var window = new SampleWindow())
        {
            MainForm form = window.Form; Service svc = window.Svc;
            NoThrow(() => CheckStrip(form), "the strip in the header");
            NoThrow(() => CheckProgressPage(form), "Progress as a page");
            NoThrow(() =>
            {
                using (var up = new ProgressUp(form))
                {
                    CheckQuestRow(form, up.Page);
                    CheckBadgeList(up.Page);
                    CheckPlayerCard(svc, up.Page);
                    if (form.ClientSize.Height < Theme.Px(870)) Skip("Progress fits the window", "the screen is too short for the window's normal size");
                    else Check(!up.Page.ScrollsWhole && up.Page.BadgeControl.Height >= BadgeGrid.LeastHeight(), "Progress fits the window at its normal size, with a line of badges");
                    CheckQuestSwap(svc, up.Page);   // last here: it changes today's quests
                }
            }, "what Progress shows");
            NoThrow(() => CheckProgressScroll(form), "Progress scrolls");
            NoThrow(() => CheckPagesStill(form), "pages stand still once they show");
            NoThrow(() => CheckConfetti(svc), "confetti");
            NoThrow(() => CheckNews(form, svc), "news waits for the window");
            NoThrow(() => CheckRewards(form), "rewards");
        }
    }

    /// <summary>The header's strip: flame, level and quests, each with its hover text.</summary>
    static void CheckStrip(MainForm form)
    {
        form.RefreshAll(true, false); Application.DoEvents();
        GameStrip gs = form.GameStrip;
        Check(gs.State != null && gs.Width > 0 && gs.Height > 0, "the header shows the game strip");
        Check(gs.FlameZone.Right <= gs.LevelZone.Left && gs.LevelZone.Right <= gs.QuestZone.Left, "flame, level and quests sit side by side");
        Check(gs.TipAt(new Point(gs.FlameZone.Left + 2, 5)).Contains("Freezes"), "the flame's hover text has the freezes");
        Check(gs.TipAt(new Point(gs.LevelZone.Left + 2, 5)).StartsWith("Level "), "the level's hover text");
        Check(gs.TipAt(new Point(gs.QuestZone.Left + 2, 5)).StartsWith("Today's quests"), "the quests' hover text");
        using (Bitmap b = new Bitmap(gs.Width, gs.Height))
        {
            gs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            Check(HasColour(b, Theme.Accent), "the level pill is drawn in the accent colour");
        }
        CheckHeaderFits(form);
        gs.Pop(true, false);
        Check(!gs.Animating && Motion.Count == 0, "the flame stays still when Windows' animations are off");
        Moving(() => { gs.Pop(true, false); Check(gs.Animating && Motion.Count > 0, "today counting pops the flame"); });
    }

    /// <summary>Progress is a page of this window, not a second window to close.</summary>
    static void CheckProgressPage(MainForm form)
    {
        GameStrip gs = form.GameStrip;
        int windows = Application.OpenForms.Count;
        Check(!form.ProgressShowing, "Progress is closed to begin with");
        form.ShowProgress(); Application.DoEvents();
        ProgressPage pp = form.ProgressView;
        Check(form.ProgressShowing && Application.OpenForms.Count == windows, "Progress opens inside the main window");
        CheckSeeThrough(pp, "Progress");
        Rectangle pr = form.RectangleToClient(pp.RectangleToScreen(pp.ClientRectangle)), gr = form.RectangleToClient(gs.RectangleToScreen(gs.ClientRectangle));
        Check(pr.Top >= gr.Bottom && pr.Bottom <= form.ClientSize.Height && pr.Width > form.ClientSize.Width * 3 / 4 && pr.Height > form.ClientSize.Height / 2,
              "it fills the window under the header (" + pr + ")");
        Size was = form.Size;
        int cw = form.ClientSize.Width;
        form.Size = new Size(was.Width + Theme.Px(60), was.Height); Application.DoEvents();
        Rectangle pr2 = form.RectangleToClient(pp.RectangleToScreen(pp.ClientRectangle));
        Check(pr2.Width - pr.Width == form.ClientSize.Width - cw, "and follows the window's size");
        form.Size = was; Application.DoEvents();
        string mode = form.Mode;
        Check(!form.Shortcut(Keys.D2) && !form.Shortcut(Keys.C) && form.Mode == mode, "the main view's keys don't act under the page");
        Check(form.Shortcut(Keys.Escape) && !form.ProgressShowing, "Esc goes back to the tracked time");
        Check(!form.Shortcut(Keys.Escape), "Esc does nothing more once it is closed");
        Eq(null, form.RootLayoutProblem(), "closing Progress brings every row of the main view back");
        form.ToggleProgress(); Check(form.ProgressShowing, "the level pill opens it");
        form.ToggleProgress(); Check(!form.ProgressShowing, "and closes it again");
        form.ToggleProgress();
        pp.BackButton.PerformClick(); Check(!form.ProgressShowing, "Back closes it");
    }

    /// <summary>Today's quests on Progress: a box each, with its picture and hover text.</summary>
    static void CheckQuestRow(MainForm form, ProgressPage pd)
    {
        Eq(3, pd.QuestControl.Quests.Count, "Progress lists today's three quests");
        QuestList ql = pd.QuestControl;
        Rectangle q0 = ql.BoxRect(0), q1 = ql.BoxRect(1), q2 = ql.BoxRect(2);
        Check(ql.Height == QuestList.PreferredHeight() && ql.Height < Theme.Px(66), "the quests are one small row: " + ql.Height + " of " + Theme.Px(66) + " px");
        Check(q0.Left == 0 && q0.Right < q1.Left && q1.Right < q2.Left && q2.Right <= ql.Width && q2.Right > ql.Width - 5 && q0.Width == q2.Width, "a box each, side by side, across the page");
        string qt = ql.TipAt(new Point(q1.Left + 3, 3));
        Check(qt != null && qt.StartsWith(ql.Quests[1].Text) && qt.Contains(ql.Quests[1].ProgressText) && qt.Contains(" XP"), "a box's hover text has the whole quest: " + qt);
        Eq(null, ql.TipAt(new Point(q0.Right + 2, 3)), "nothing between the boxes");
        using (var four = new QuestList { Width = Theme.Px(500) })
        {
            four.SetQuests(new List<Quest> { new Quest { Text = "a" }, new Quest { Text = "b" }, new Quest { Text = "c" }, new Quest { Text = "d", Bonus = true } });
            four.FitTo(four.Width);
            Rectangle b0 = four.BoxRect(0), b3 = four.BoxRect(3);
            Check(four.BoxRect(1).Top == 0 && b3.Top > b0.Bottom && b3.Bottom <= four.Height && b3.Left == four.BoxRect(1).Left && b0.Width > Theme.Px(200), "four quests in a narrow window go in two rows of two");
            Check(four.TipAt(new Point(b3.Left + 3, b3.Top + 3)).Contains("d"), "and each still answers the mouse");
            four.Width = Theme.Px(900); four.FitTo(four.Width);
            Check(four.BoxRect(3).Top == 0 && four.Height == QuestList.PreferredHeight(), "a wide one has them in one row again");
        }
        // in the narrowest window the note beside the heading is short, or the heading would go in two lines
        Size size = form.Size;
        string whole = pd.QuestNote.Text, head = pd.QuestHead.Text;
        int line = pd.QuestHead.Height;
        pd.QuestHead.Text = "Today's quests · 2 of 3 done · bonus done";   // the longest it gets
        form.Width = form.MinimumSize.Width;   // no DoEvents here: the page's timer would write today's own heading
        Check(whole.EndsWith(" · " + pd.QuestNote.Text) && pd.QuestHead.Height == line, "narrow: only when new quests come: " + pd.QuestNote.Text + ", heading " + pd.QuestHead.Height + " of " + line + " px");
        pd.QuestHead.Text = head;
        form.Size = size; Application.DoEvents();
        Eq(whole, pd.QuestNote.Text, "wide again: what they bring, too");
        if (form.ClientSize.Height >= Theme.Px(870)) Check(pd.BadgeControl.Height >= Theme.Px(172), "the badges have room for a few lines (" + pd.BadgeControl.Height + ")");
        // a quest's box turns green once it is done; its picture's ring fills clockwise from the top as it gets done
        using (var lone = new QuestList { Width = Theme.Px(700) })
        {
            Func<double, Quest> part = p => new Quest { Id = "keys", Icon = "keyboard", Text = "Type 2,000 keys", Short = "Type 2,000 keys", Target = 2000, Progress = p, Xp = 50 };
            lone.SetQuests(new List<Quest> { part(0), part(1000), part(2000) });
            using (Bitmap b = new Bitmap(lone.Width, lone.Height))
            {
                lone.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Func<int, Color> box = i => b.GetPixel(lone.BoxRect(i).Left + lone.BoxRect(i).Width * 4 / 5, Theme.Px(3));
                Check(box(0) == box(1) && box(2) != box(0), "a quest's box turns green once it is done");
            }
        }
        using (Bitmap b = new Bitmap(64, 64))
        using (Graphics g = Graphics.FromImage(b))
        {
            Func<Color, Color, bool> near = (c1, c2) => Math.Abs(c1.R - c2.R) + Math.Abs(c1.G - c2.G) + Math.Abs(c1.B - c2.B) < 40;
            Func<Quest, Color[]> ring = q =>
            {
                g.Clear(Theme.Bg);
                GamePaint.QuestBadge(g, new RectangleF(0, 0, 64, 64), q, Theme.Bg);
                return new[] { b.GetPixel(61, 32), b.GetPixel(2, 32) };   // the ring at 3 and at 9 o'clock
            };
            Color[] none = ring(new Quest { Icon = "work", Target = 4, Progress = 0 }), half = ring(new Quest { Icon = "work", Target = 4, Progress = 2 });
            Color[] done = ring(new Quest { Icon = "work", Target = 4, Progress = 4 }), missed = ring(new Quest { Icon = "work", Target = 4, Progress = 2, Missed = true });
            Check(!near(none[0], Theme.Accent) && near(half[0], Theme.Accent) && !near(half[1], Theme.Accent), "half done: the ring is filled down the right side");
            Check(near(done[0], Theme.Good) && near(done[1], Theme.Good), "done: the whole ring is green");
            Check(!near(missed[0], Theme.Accent) && missed[0] == missed[1], "missed: the ring is grey all round");
        }
        bool icons = true;
        foreach (string icon in Game.QuestIcons()) if (!Icons.Has(icon)) { icons = false; Console.WriteLine("no icon: " + icon); }
        Check(icons, "every quest has its icon");
        Check(pd.QuestNote.Text.Contains(" XP each") || pd.QuestNote.Text.StartsWith("All three done"), "the quests' heading says what they bring: " + pd.QuestNote.Text);
        Check(pd.XpDetails.Contains("a minute") && pd.XpDetails.Contains("Badges"), "the XP note keeps its numbers in the hover text");
    }

    /// <summary>The badges on Progress: the sections, the recent and closest rows, the pictures.</summary>
    static void CheckBadgeList(ProgressPage pd)
    {
        BadgeGrid bg = pd.BadgeControl;
        Check(bg.Families.Count > 100, "Progress has a card per achievement (" + bg.Families.Count + ")");
        Check(bg.TipFor(0).Contains("Bronze") && bg.TipFor(0).Contains("Gold"), "a card's hover text lists its tiers");
        Check(bg.Height < 32000 && bg.ContentHeight == bg.HeightFor(bg.CardsWidth), "the grid is only as tall as its view and scrolls the cards");
        Check(bg.ContentHeight <= bg.ClientSize.Height || bg.CardsWidth < bg.ClientSize.Width, "a scroll bar when the cards don't fit");
        {
            string last = Game.Sections[Game.Sections.Length - 1];
            bg.ScrollOffset = int.MaxValue;
            Check(bg.ScrollOffset == bg.MaxScroll && bg.ContentHeight - bg.ScrollOffset <= bg.ClientSize.Height, "scrolls to the very end (" + bg.ContentHeight + " px of cards)");
            bg.ScrollOffset = bg.SectionTop(last);
            int top = bg.SectionTop(last) - bg.ScrollOffset;
            Check(bg.SectionTop(last) > 0 && top >= 0 && top < bg.ClientSize.Height, "the last section can be reached");
            Eq(last, bg.SectionAt(new Point(Theme.Px(30), top + Theme.Px(5))), "clicks find the heading where it's scrolled to");
            bg.ScrollOffset = -5;
            Eq(0, bg.ScrollOffset, "and back to the top");
        }
        int secret = bg.Families.FindIndex(f => f.Secret && f.Best == null);
        Check(secret >= 0 && bg.TipFor(secret).StartsWith("Secret badge"), "a secret badge hides its name until earned");
        Check(bg.Closest.Count > 0 && bg.Closest.Count <= 4, "a 'closest to unlocking' row");
        if (bg.Closest.Count > 1)
            Check(bg.Families[bg.Closest[0]].Next.Fraction >= bg.Families[bg.Closest[1]].Next.Fraction, "closest first");
        // the badges earned last come first, then the closest ones
        Eq(BadgeGrid.RecentSection, bg.SectionAt(new Point(Theme.Px(30), Theme.Px(5))), "the first heading is the recently earned row");
        Check(bg.SectionTop(BadgeGrid.ClosestSection) > bg.SectionTop(BadgeGrid.RecentSection) && bg.SectionTop(BadgeGrid.ClosestSection) < bg.SectionTop("Time"), "then the closest row, then the sections");
        Check(bg.Recent.Count > 0 && bg.RecentShown > 0 && bg.RecentShown <= bg.Recent.Count, "it has badges (" + bg.RecentShown + " of " + bg.Recent.Count + ")");
        for (int i = 0; i < bg.Recent.Count; i++)
        {
            Badge b = bg.Families[bg.Recent[i]].Best;
            Check(b != null && !b.NoDate && (i == 0 || string.CompareOrdinal(bg.Families[bg.Recent[i - 1]].Best.EarnedDay, b.EarnedDay) >= 0), "recently earned: newest first (" + i + ")");
        }
        Eq(bg.Recent[0], bg.CardAt(new Point(Theme.Px(30), bg.SectionTop(BadgeGrid.ClosestSection) - bg.ScrollOffset - Theme.Px(26) - (bg.RecentRows - 1) * Theme.Px(62) - Theme.Px(20))), "its cards answer the mouse");
        Eq("1 2 2 3", string.Join(" ", Array.ConvertAll(new[] { 500, 520, 1000, 1015 }, w => BadgeGrid.Columns(Theme.Px(w)).ToString())), "a third column of cards only when each is wide");
        int unfolded = bg.HeightFor(bg.Width);
        bg.ToggleSection(BadgeGrid.RecentSection);
        Check(bg.HeightFor(bg.Width) < unfolded, "the row folds away");
        bg.ToggleSection(BadgeGrid.RecentSection);
        int full = bg.HeightFor(bg.Width);
        bg.ToggleSection("Time");
        Check(bg.IsFolded("Time") && bg.HeightFor(bg.Width) < full, "folding a section makes the list shorter");
        bg.ToggleSection("Time");
        Check(!bg.IsFolded("Time") && bg.HeightFor(bg.Width) == full, "and unfolding brings it back");
        Check(GamePaint.HasGlyph("mouse") && GamePaint.GlyphChar("nope") == "", "badge icons, with a star for an unknown one");
        var noIcon = bg.Families.FindAll(f => !GamePaint.HasGlyph(f.Glyph)).ConvertAll(f => f.Family);
        Eq("", string.Join(", ", noIcon.ToArray()), "every badge family has an icon");
        // the badges' own pictures (BadgeArt.cs, drawn in assets\badges): each belongs to a family, its prank, or is an extra
        Check(BadgeArt.Count >= 20, "badge pictures: the pack is built in: " + BadgeArt.Count);
        var famIds = new HashSet<string>();
        foreach (string[] fr in Game.FamilyRows) famIds.Add(fr[0]);
        var stray = BadgeArt.Names.FindAll(n => n != "many" && n != "question" && !famIds.Contains(n.EndsWith(".decoy") ? n.Substring(0, n.Length - 6) : n));
        Eq("", string.Join(", ", stray.ToArray()), "every badge picture belongs to a family");
        Bitmap art = BadgeArt.Get("dedicated", 40, false), grey = BadgeArt.Get("dedicated", 40, true);
        Check(art != null && art.Width == 40 && BadgeArt.Get("dedicated", 40, false) == art, "a picture at the size asked, kept for the next paint");
        Func<Bitmap, bool> colourful = bm => Array.Exists(Pixels(bm), p => ((p >> 24) & 255) > 128 && Math.Abs(((p >> 16) & 255) - (p & 255)) > 40);
        Check(grey != null && colourful(art) && !colourful(grey), "a locked badge's picture is grey");
        Check(BadgeArt.Get("no-such-family", 40, false) == null, "no picture: the medal shows the family's symbol");
        var fv = bg.Families.Find(f => f.Family == "dedicated");
        Check(fv != null && fv.Art == "dedicated", "the badge grid knows each family's picture");
        using (var m1 = new Bitmap(60, 60))
        using (var m2 = new Bitmap(60, 60))
        {
            using (Graphics g1 = Graphics.FromImage(m1)) GamePaint.DrawMedal(g1, new RectangleF(0, 0, 60, 60), "clock", 3, false, "dedicated");
            using (Graphics g2 = Graphics.FromImage(m2)) GamePaint.DrawMedal(g2, new RectangleF(0, 0, 60, 60), "clock", 3);
            int[] p1 = Pixels(m1), p2 = Pixels(m2);
            int differ = 0;
            for (int i = 0; i < p1.Length; i++) if (p1[i] != p2[i]) differ++;
            Color gold = GamePaint.TierColor(3);
            Check(differ > 300 && Array.Exists(p1, p => Math.Abs(((p >> 16) & 255) - gold.R) + Math.Abs(((p >> 8) & 255) - gold.G) + Math.Abs((p & 255) - gold.B) < 12), "a medal with its picture in a gold rim: " + differ + " pixels differ");
        }
    }

    /// <summary>The player card: its picture, and what hovering its parts says.</summary>
    static void CheckPlayerCard(Service svc, ProgressPage pd)
    {
        BadgeGrid bg = pd.BadgeControl;
        Check(pd.CardPanel.Card != null && pd.CardPanel.Card.TopApp == "Eldenring", "the player card knows the all-time top app");
        using (Bitmap c = pd.CardPanel.Render())
            Check(c.Width > Theme.Px(400) && HasColour(c, Theme.Accent), "the player card renders as an image with its XP ring");
        // hovering a part of the card tells about it; a medal says what its card in the badge list says
        using (Bitmap cb = new Bitmap(pd.CardPanel.Width, pd.CardPanel.Height)) pd.CardPanel.DrawToBitmap(cb, new Rectangle(0, 0, cb.Width, cb.Height));
        var zones = pd.CardPanel.Zones;
        Func<string, string> tipOf = key =>
        {
            foreach (var z in zones) if (z.Value == key) return pd.CardPanel.TipAt(new Point(z.Key.Left + 2, z.Key.Top + 2)) ?? "";
            return "(no " + key + ")";
        };
        Check(tipOf("level").StartsWith("Level "), "the card's level ring has the level's hover text");
        Check(tipOf("streak").Contains("Freezes"), "the card's streak has the streak's hover text");
        Check(tipOf("top").Contains("Eldenring"), "the card's top app has hover text: " + tipOf("top"));
        Check(tipOf("tracked").Contains(" tracked in all"), "the card's hours have hover text");
        Check(tipOf("badges").Contains(" badges earned"), "the card's badge count has hover text");
        Check(tipOf("title").StartsWith("Your title: "), "the card's title has hover text");
        bool dark = Theme.Dark;
        foreach (bool d in new[] { true, false })
        {
            Theme.Init(d, Theme.ScalePercent);
            for (int tier = 1; tier <= Game.SpecialTier; tier++)
                foreach (Color back in new[] { Theme.Surface1, BadgeGrid.RecentBack(tier) })
                    Check(GamePaint.Contrast(GamePaint.TierText(tier, back), back) >= 4.5, "tier " + tier + "'s name can be read on its card, " + (d ? "dark" : "light"));
        }
        Theme.Init(dark, Theme.ScalePercent);
        var medal = zones.Find(z => z.Value.StartsWith("badge|"));
        Check(medal.Value != null, "the card's medals have hover zones");
        if (medal.Value != null)
        {
            int fi = bg.Families.FindIndex(f => "badge|" + f.Family == medal.Value);
            Eq(bg.TipFor(fi), pd.CardPanel.TipAt(new Point(medal.Key.Left + 2, medal.Key.Top + 2)), "a medal on the card says what its card below says");
        }
        Eq(null, pd.CardPanel.TipAt(new Point(1, 1)), "no hover text in the card's corner");
        // the newest badges have a row of their own on the card, under the highest
        PlayerCard pcard = pd.CardPanel.Card;
        Func<int, Badge> made = tier => new Badge { Name = "Made", Text = "x", Glyph = "star", Tier = tier, EarnedDay = "2026-11-20" };
        Color special = GamePaint.TierText(Game.SpecialTier, PlayerCardPanel.CardTint);   // the word "Special" beside the medal
        var withNew = new PlayerCard { Title = "x", Today = new DateTime(2026, 11, 20) };
        for (int i = 0; i < 3; i++) withNew.Showcase.Add(made(3));
        pd.CardPanel.SetCard(withNew, svc.GetGame());
        using (Bitmap c = pd.CardPanel.Render()) Check(!HasColour(c, special), "a card without newest badges");
        withNew.Recent.Add(made(Game.SpecialTier));
        pd.CardPanel.SetCard(withNew, svc.GetGame());
        using (Bitmap c = pd.CardPanel.Render()) Check(HasColour(c, special), "the newest badge is on the card");
        pd.CardPanel.SetCard(pcard, svc.GetGame());
    }

    /// <summary>A click on a quest offers to swap it for another, once a day.</summary>
    static void CheckQuestSwap(Service svc, ProgressPage pd)
    {
        Func<string, bool> offers = what => { foreach (ToolStripItem it in pd.QuestMenuStrip.Items) if (it.Text.StartsWith(what)) return true; return false; };
        GameState before = svc.GetGame();
        int sw = before.Quests.FindIndex(q => q.Swappable && !q.Done);
        Check(sw >= 0 && !before.SwapUsed, "today has a quest that can be swapped");
        if (sw >= 0)
        {
            Check(pd.FillQuestMenu(sw) && offers("Swap"), "a click on a quest offers to swap it");
            string was = before.Quests[sw].Id;
            foreach (ToolStripItem it in pd.QuestMenuStrip.Items) if (it.Text.StartsWith("Swap")) { it.PerformClick(); break; }
            GameState after = svc.GetGame();
            Check(after.SwapUsed && after.Quests[sw].Swapped && after.Quests[sw].Id != was && pd.QuestControl.Quests[sw].Id == after.Quests[sw].Id, "the swap gives a new quest, on the page too");
            bool again = false;
            for (int i = 0; i < after.Quests.Count; i++) if (pd.FillQuestMenu(i) && offers("Swap")) again = true;
            Check(!again, "one swap a day");
        }
    }

    /// <summary>The burst: it ends by itself, and its card names what you earned.</summary>
    static void CheckConfetti(Service svc)
    {
        using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, 400, 300), 1))
        {
            Eq(150, cf.Pieces, "confetti pieces");
            Check(cf.Step(), "confetti runs");
            int steps = 0;
            while (cf.Step() && steps < 1000) steps++;
            Check(steps > 50 && steps < 1000, "confetti ends by itself");
        }

        // a medal's rim is shaded: its colour, give or take
        Func<Bitmap, int, bool> medal = (b, tier) => { Color c = GamePaint.TierColor(tier); return Array.Exists(Pixels(b), p => Math.Abs(((p >> 16) & 255) - c.R) + Math.Abs(((p >> 8) & 255) - c.G) + Math.Abs((p & 255) - c.B) < 12); };
        // the burst names what you earned, in a card that stays a little longer than the pieces
        var news = new List<GameEvent>
        {
            new GameEvent { Kind = "badge", Tier = 3, Title = "Badge unlocked: Night Owl (Gold)", Text = "Use the PC after midnight 25 times. +100 XP" },
            new GameEvent { Kind = "badge", Tier = 1, Title = "Badge unlocked: Early Bird (Bronze)", Text = "x" },
            new GameEvent { Kind = "badge", Tier = 1, Title = "Badge unlocked: Marathon (Bronze)", Text = "x" },
            new GameEvent { Kind = "badge", Tier = 2, Title = "Badge unlocked: Explorer (Silver)", Text = "x" },
            new GameEvent { Kind = "badge", Tier = 2, Title = "Badge unlocked: Regular (Silver)", Text = "x" },
        };
        using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(500)), 2))
        {
            cf.SetNews(news);
            List<string> lines = cf.NewsLines;
            Eq(7, lines.Count, "news card: title and text of three events, and +N more");
            Check(lines[0].Contains("Night Owl") && lines[6] == "+2 more", "news card lines: " + string.Join(" | ", lines.ToArray()));
            Rectangle nr = cf.NewsRect;
            Check(nr.Left >= 0 && nr.Right <= cf.Width && nr.Top >= 0 && nr.Bottom < cf.Height, "the news card fits in the window (" + nr + ")");
            cf.Show(); Application.DoEvents();
            using (Bitmap b = new Bitmap(cf.Width, cf.Height))
            {
                cf.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Check(medal(b, 3), "the card has the badge's medal in its tier colour");
            }
            cf.SetNews(null);
            Eq(0, cf.NewsLines.Count, "no news, no card");
        }
        // a real badge next to a level-up brings its story; a window too short for it all drops lines from the end
        GameState gst = svc.GetGame();
        GameEvent real = Game.BadgeEvent(gst.Badges.Find(b => b.Id == "marathon|2"), gst.Badges);
        var withLevel = new List<GameEvent> { new GameEvent { Kind = "level", Level = 9, Title = "Level up! You're level 9", Text = "x" }, real };
        using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(500)), 2))
        {
            cf.SetNews(withLevel);
            Check(real.Details.Count >= 3 && cf.NewsLines.Count == 4 + real.Details.Count && cf.NewsLines.Contains(real.Details[0]), "the card tells the badge's story: " + string.Join(" | ", cf.NewsLines.ToArray()));
            using (Bitmap b = new Bitmap(cf.Width, cf.Height))
            {
                cf.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                Check(medal(b, 2) && HasColour(b, GamePaint.Xp), "with the badge's medal and the level's pill");
            }
        }
        using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(700), Theme.Px(150)), 2))
        {
            cf.SetNews(withLevel);
            Check(cf.NewsRect.Height <= cf.Height && cf.NewsLines[0] != "" && cf.NewsLines.Exists(l => l == real.Title), "a short window keeps the badge's title: " + string.Join(" | ", cf.NewsLines.ToArray()));
        }
        var longNews = new List<GameEvent> { new GameEvent { Kind = "level", Level = 9, Title = "Level up! You're level 9", Text = new string('x', 400) } };
        using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, Theme.Px(400), Theme.Px(300)), 3))
        {
            cf.SetNews(longNews);
            Check(cf.NewsRect.Width <= cf.Width, "a long line is cut to fit the window");
            int steps = 0;
            while (cf.Step() && steps < 2000) steps++;
            Check(steps * 0.016 >= ConfettiForm.NewsSeconds - 0.1 && steps < 2000, "the news card stays up for a few seconds, then it ends");
        }
    }

    /// <summary>News waits for the window to be in front, and celebrations off drops it.</summary>
    static void CheckNews(MainForm form, Service svc)
    {
        var news = new List<GameEvent> { new GameEvent { Kind = "level", Level = 3, Title = "Level up! You're level 3", Text = "x" } };
        Func<ConfettiForm> burst = () => { foreach (Form f in Application.OpenForms) if (f is ConfettiForm) return (ConfettiForm)f; return null; };
        form.WindowState = FormWindowState.Minimized;
        form.Celebrate(news);
        Check(form.PendingNews == 1 && burst() == null, "news waits while the window is minimised");
        form.ShowWindow(); form.Activate();
        // it shows a short beat after the window is in front (on a visible desktop another program can keep it from that)
        for (int i = 0; i < 30 && form.PendingNews > 0; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
        // no window is ever in front on the hidden desktop the tests run on: then what being in front sets off is called here
        if (Form.ActiveForm == null && form.PendingNews > 0)
            typeof(MainForm).GetMethod("ShowNews", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(form, null);
        ConfettiForm cf = burst();
        Check(form.PendingNews == 0 && cf != null && cf.NewsLines.Contains(news[0].Title), "and shows once you are back at the window");
        Check(cf != null && cf.Pieces == 0, "only the card: nothing flies when Windows' animations are off");
        if (cf != null) { cf.Close(); Application.DoEvents(); }
        svc.SetCelebrate(false);
        form.Celebrate(news);
        Check(form.PendingNews == 0 && burst() == null, "celebrations off: nothing shows, nothing waits");
        svc.SetCelebrate(true);
    }

    /// <summary>Level rewards: the track in Progress, the game colour, card frames, confetti styles.</summary>
    static void CheckRewards(MainForm form)
    {
        GameStrip gs = form.GameStrip;
        using (var up = new ProgressUp(form))
        {
            ProgressPage pd = up.Page;
            RewardTrack rt = pd.RewardControl;
            Eq(RewardTrack.Shown, rt.Levels.Count, "the reward track shows 4 reward levels");
            // a window so low that the page scrolls as a whole, made narrower and wider again
            Size size = form.Size;
            int down = 0, sideways = 0;
            form.Height = form.MinimumSize.Height;
            foreach (int step in new[] { -Theme.Px(30), Theme.Px(30) })
                for (int i = 0; i < 6; i++)
                {
                    form.Width += step; Application.DoEvents();
                    if (pd.VerticalScroll.Visible) down++;
                    if (pd.HorizontalScroll.Visible) sideways++;
                }
            Check(down > 0 && sideways == 0, "Progress in a low window scrolls down (" + down + " of 12), never sideways (" + sideways + ")");
            form.Size = size; Application.DoEvents();
            // on a short screen at a big size the track folds away so the badges keep some room
            Check(!pd.TrackShown || rt.Height >= RewardTrack.PreferredHeight() - 1, "the reward track has room, or is folded away");
            Check(pd.TrackShown || Theme.ScalePercent > 120, "the track is shown at normal sizes");
            Rectangle n0 = rt.NodeRect(0), n3 = rt.NodeRect(3);
            Check(n0.Left >= 0 && n3.Right <= rt.Width && n0.Right < n3.Left, "its nodes fit side by side");
            string tip = rt.TipAt(new Point(n0.Left + n0.Width / 2, n0.Top + n0.Height / 2));
            Check(tip != null && tip.StartsWith("Level " + rt.Levels[0]) && (tip.Contains("XP to go") || tip.Contains("Unlocked")), "a node's hover text: " + tip);
            Check(pd.RewardHead.Text.StartsWith("Rewards · next:"), "the rewards heading names the next one");
            pd.CardPanel.Frame = "gold";
            using (Bitmap c = pd.CardPanel.Render())
                Check(HasColour(c, GamePaint.TierColor(3)), "a gold frame on the player card");
            pd.CardPanel.Frame = "plain";
        }
        Check(gs.TipAt(new Point(gs.LevelZone.Left + 2, 5)).Contains("\nNext reward: "), "the level's hover text names the next reward");
        using (Bitmap b = new Bitmap(200, 20))
        using (Graphics g = Graphics.FromImage(b))
        {
            Func<double, string> bar = f => { g.Clear(Theme.Bg); GamePaint.BarXp(g, new RectangleF(0, 0, 200, 20), f); return string.Join(" ", Array.ConvertAll(new[] { 20, 100 + GamePaint.TrackGap / 2, 180 }, x => b.GetPixel(x, 10).ToArgb() == Theme.Bg.ToArgb() ? "none" : b.GetPixel(x, 10).ToArgb() == Theme.Accent.ToArgb() ? "full" : "track")); };
            Eq("track track track | full none track | full full full", bar(0) + " | " + bar(0.5) + " | " + bar(1), "an XP bar: filled, a gap, then the track");
        }
        foreach (Reward r in Game.Rewards) if (!Icons.Has(GamePaint.RewardIcon(r.Kind))) Check(false, "no icon for a reward of the kind " + r.Kind);
        foreach (Reward r in Game.RewardsOf("color")) Check(GamePaint.HasColor(r.Key), "a palette entry for " + r.Key);
        foreach (Reward r in Game.RewardsOf("frame")) Check(r.Key == "plain" || GamePaint.FrameTier(r.Key) > 0, "a frame drawing for " + r.Key);
        foreach (Reward r in Game.RewardsOf("confetti")) Check(Array.IndexOf(ConfettiForm.Styles, r.Key) >= 0, "a confetti style for " + r.Key);
        for (int i = 0; i < 200 && gs.Animating; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }   // the glow of the news shown before
        GamePaint.ColorKey = "rose";
        using (Bitmap b = new Bitmap(gs.Width, gs.Height))
        {
            gs.Invalidate();
            gs.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            // the pill's own part: a quest under way beside it is a blue ring, and which one is depends on the time of day
            using (Bitmap pill = b.Clone(gs.LevelZone, b.PixelFormat))
                Check(HasColour(pill, GamePaint.Stops("rose")[0]) && !HasColour(pill, Theme.Accent), "the level pill takes the chosen colour");
        }
        GamePaint.ColorKey = "prism";
        Check(GamePaint.Stops("prism").Length == 3 && GamePaint.Xp == GamePaint.Stops("prism")[1], "a gradient colour's middle stop");
        GamePaint.ColorKey = "default";
        Check(GamePaint.Xp == Theme.Accent && GamePaint.XpText == Theme.AccentText, "the default colour is the accent");
        foreach (string style in ConfettiForm.Styles)
            using (var cf = new ConfettiForm(new Rectangle(-30000, -30000, 400, 300), 3, style, Color.FromArgb(255, 0, 255)))
            {
                Check(cf.Style == style && cf.Pieces > 0 && cf.Pieces <= 150, style + " confetti has pieces");
                Check(!cf.Colors.Exists(c => c.ToArgb() == Color.FromArgb(255, 0, 255).ToArgb()), style + " confetti never uses the see-through colour");
                int steps = 0;
                while (cf.Step() && steps < 1000) steps++;
                Check(steps > 50 && steps < 1000, style + " confetti ends by itself");
            }
    }

    /// <summary>Customise scrolls to its last line and no further.</summary>
    static void CheckRewardsScroll(RewardsDialog rd)
    {
        Panel page = rd.Scroller;
        Control grid = page.Controls[0], last = null;
        foreach (Control c in grid.Controls) if (c.Visible && (last == null || c.Bottom > last.Bottom)) last = c;
        int spare = page.DisplayRectangle.Height - grid.Height;
        Check(page.VerticalScroll.Visible ? spare >= 0 && spare <= page.Padding.Vertical : grid.Height <= page.ClientSize.Height, "Customise is as tall as what is on it (" + spare + " px more)");
        page.AutoScrollPosition = new Point(0, int.MaxValue / 2);
        int end = page.PointToClient(grid.PointToScreen(new Point(0, last.Bottom))).Y;
        Check(end <= page.ClientSize.Height && end > page.ClientSize.Height / 2, "scrolled to its end, its last line is there: " + end + " of " + page.ClientSize.Height);
        page.AutoScrollPosition = Point.Empty;
    }

    /// <summary>A page has its size, and the keyboard its place, before the page is painted: what comes later (Shown is a posted
    /// message) is seen as a jump.</summary>
    static void CheckPagesStill(MainForm form)
    {
        form.Open("calendar");
        int tall = form.TopDialog.Height;
        Application.DoEvents();
        Eq(tall, form.TopDialog.Height, "the calendar page has its height at once");
        form.Open("search");
        Check(form.TopDialog.ActiveControl is TextBox, "search opens with the keyboard in its box");
        Application.DoEvents();
        Func<Point> arrow = () => { Button b = Find<Button>(form).Find(x => x.AccessibleName == "Back" && x.Visible); return b == null ? Point.Empty : form.PointToClient(b.PointToScreen(Point.Empty)); };
        Point page = arrow();
        form.ClosePages(); Application.DoEvents();
        using (new ProgressUp(form)) Check(page != Point.Empty && arrow() == page, "the back arrow is where it was from page to page (" + page + ", on Progress " + arrow() + ")");
    }

    /// <summary>The main window with its Progress page up, for as long as the using block lasts.</summary>
    sealed class ProgressUp : IDisposable
    {
        public readonly ProgressPage Page;
        readonly MainForm _form;
        public ProgressUp(MainForm form) { _form = form; form.ShowProgress(); Application.DoEvents(); Page = form.ProgressView; }
        public void Dispose() { _form.HideProgress(); Application.DoEvents(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr SendTo(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    /// <summary>Progress: the rewards and quests slide away under the card as you scroll into the badges, and come back.</summary>
    static void CheckProgressScroll(MainForm form)
    {
        const int WHEEL = 0x20A, DOWN = 0x201, MOVE = 0x200, UP = 0x202;
        using (var up = new ProgressUp(form))
        {
            ProgressPage pd = up.Page;
            BadgeGrid bg = pd.BadgeControl;
            Action<Control, int> wheel = (c, notches) => { SendTo(c.Handle, WHEEL, (IntPtr)(notches * 120 << 16), IntPtr.Zero); Application.DoEvents(); };
            // where a heading of the list is on the page: a scroll moves it, the sections going away must not
            Func<int> timeAt = () => bg.Parent.Top + bg.Top + bg.SectionTop("Time") - bg.ScrollOffset;
            bool roomy = !pd.ScrollsWhole;
            int full = pd.FoldHeight, tall = bg.Height, at = timeAt();
            Check(full > Theme.Px(80) && pd.FoldHidden == 0 && bg.ScrollOffset == 0, "Progress opens with the rewards and quests (" + full + " px)");
            Check(!pd.ScrollPage(-50) && pd.FoldHidden == 0, "nothing above the top");
            int bit = Theme.Px(30);
            Check(pd.ScrollPage(bit) && pd.FoldHidden == bit && bg.ScrollOffset == 0, "a little scroll slides them a little");
            if (roomy) Check(bg.Height == tall + bit && timeAt() == at - bit, "the badges move up by as much and take the room");
            pd.ScrollPage(full);
            Check(pd.FoldHidden == full && (!roomy || bg.ScrollOffset == bit), "further down they are gone and the badges scroll (" + bg.ScrollOffset + ")");
            if (roomy) Check(bg.Height == tall + full && timeAt() == at - bit - full, "all of their room is the badges'");
            pd.Fill(); Application.DoEvents();
            Check(pd.FoldHidden == full, "a refresh leaves them away");
            pd.ScrollPage(-int.MaxValue / 2);
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0 && bg.Height == tall, "back at the top they are back");

            // the real wheel: over the badges, and over the rest of the page
            wheel(bg, -1);
            Check(pd.FoldHidden > 0 && pd.FoldHidden < full && bg.ScrollOffset == 0, "one notch over the badges starts it (" + pd.FoldHidden + " of " + full + ")");
            for (int i = 0; i < 12; i++) wheel(pd.CardPanel, -1);
            Check(pd.FoldHidden == full && bg.ScrollOffset > 0, "the wheel over the card does the same");
            for (int i = 0; i < 14; i++) wheel(pd.QuestControl, 1);
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0, "and up again");

            // the scroll bar: nothing else moves while the thumb is held, and the cards stay put when it is let go
            Control bar = bg.Controls[0];
            Func<int, IntPtr> y = v => (IntPtr)((v << 16) | 3);
            SendTo(bar.Handle, DOWN, (IntPtr)1, y(3)); SendTo(bar.Handle, MOVE, (IntPtr)1, y(bar.Height / 3));
            int held = bg.ScrollOffset, was = timeAt();
            Check(held > full && pd.FoldHidden == 0, "dragging the thumb scrolls only the badges");
            SendTo(bar.Handle, UP, IntPtr.Zero, y(bar.Height / 3)); Application.DoEvents();
            Check(pd.FoldHidden == full && bg.ScrollOffset == held - full && (!roomy || timeAt() == was), "let go: the sections are away, the cards where they were");
            SendTo(bar.Handle, DOWN, (IntPtr)1, y(3)); SendTo(bar.Handle, MOVE, (IntPtr)1, y(-bar.Height)); SendTo(bar.Handle, UP, IntPtr.Zero, y(-bar.Height)); Application.DoEvents();
            Check(pd.FoldHidden == 0 && bg.ScrollOffset == 0, "dragged to the top: they are back");

            // too few badges to scroll: the sections come back into the empty space instead of staying lost
            pd.ScrollPage(full);
            var open = new List<string>();
            foreach (string s in new List<string>(Game.Sections) { BadgeGrid.RecentSection, BadgeGrid.ClosestSection }) if (bg.SectionTop(s) >= 0 && !bg.IsFolded(s)) { open.Add(s); bg.ToggleSection(s); }
            Check(pd.FoldHidden < full || bg.ContentHeight >= bg.Height, "with every section folded the quests don't stay away (" + pd.FoldHidden + ")");
            foreach (string s in open) bg.ToggleSection(s);

            // a window too short for the page scrolls as a whole until they are away, with no scroll bar left behind
            Size size = form.Size;
            pd.ToTop();
            form.Height = form.Height - form.ClientSize.Height + Theme.Px(640); Application.DoEvents();
            pd.ScrollPage(pd.FoldHeight); Application.DoEvents();
            Check(!pd.HorizontalScroll.Visible && pd.VerticalScroll.Visible == pd.ScrollsWhole, "a short window: no stray scroll bars");
            pd.ToTop(); Application.DoEvents();
            Check(!(pd.ScrollsWhole && bg.Controls[0].Visible), "a short window: one scrollbar, not the page's and the badges' side by side");
            form.Size = size; Application.DoEvents();

            pd.ScrollPage(full * 2);
        }
        using (var up = new ProgressUp(form)) Check(up.Page.FoldHidden == 0 && up.Page.BadgeControl.ScrollOffset == 0, "opened again, it starts at the top");
    }
}
