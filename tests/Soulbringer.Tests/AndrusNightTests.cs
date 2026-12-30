// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // nforest, Uncle Andrus's house (nforest.s): arriving at his doorway runs MeetAndrus, which ends with
    // gt_JUST_MET_ANDRUS and so straight into TalkToAndrus's menu (also MSG-iANDRUS, clicking him). Choice 5 "Sleep"
    // (txt906, only while !mj_SLEPT_AT_ANDRUS) is the bedtime scene: both walk to the beds, PalFadeBLACK, Andrus to
    // pAN_WORK1, HealCharacter P, SetUpDoors-MetAndrus, "next day" MessagePumpLongGreen 223, PalFadeRPG, then
    // mj_SLEPT_AT_ANDRUS, AwardEP xp_SLEPT_AT_ANDRUS, SetChoiceToExit, the brigands killed. Reading the craft book
    // plays no part in it.
    public class AndrusNightTests
    {
        readonly ITestOutputHelper output;

        public AndrusNightTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // nforest after the intro pub vignette (the SETUP places Andrus in bed and the brigands).
        static PlaySession ArriveNforest(out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null));
            s.World.Flags.Add("f_PLAYED_INTRO_PUB_VIG", 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            Play(s, scripts, 600, null);
            return s;
        }

        // Ticks with the dialogue clock running (speech pages time out); an open menu is answered with the next
        // tag of `picks` (0 = leave once they run out). With picks, stops when no vignette runs. Returns the menus.
        static List<List<int>> Play(PlaySession s, ScriptWorld scripts, int maxTicks, Queue<int> picks, Action onMenu = null)
        {
            List<List<int>> menus = new List<List<int>>();
            for (int i = 0; i < maxTicks; i++)
            {
                if (picks != null && i > 2 && !scripts.Engine.Busy())
                    break;
                if (scripts.Dialogue.Choosing)
                {
                    List<int> tags = scripts.Dialogue.Choices.ConvertAll(c => c.Tag);
                    menus.Add(tags);
                    if (onMenu != null)
                        onMenu();
                    int want = picks != null && picks.Count > 0 ? picks.Dequeue() : 0;
                    scripts.Dialogue.Pick(tags.IndexOf(want));
                }
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
            return menus;
        }

        static void StandIn(PlaySession s, string area)
        {
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, area, StringComparison.OrdinalIgnoreCase))
                {
                    int[] q = r.Rects[0];
                    s.Teleport((q[0] + q[2]) * 0.5f, (q[1] + q[3]) * 0.5f, 0);
                    return;
                }
            }
            Assert.Fail("no area " + area);
        }

        [GameDataFact]
        public void SleepingAtAndrusEndsTheNight()
        {
            ScriptWorld scripts;
            PlaySession s = ArriveNforest(out scripts);
            Assert.True(s.World.Flags.Has("gt_PLACED_ANDRUS"));
            Assert.NotNull(s.Combat.Find("ANDRUS"));
            Assert.NotNull(s.Combat.Find("NF_BRIG_1"));

            // MeetAndrus, then TalkToAndrus at once: the menu offers Sleep (5). Leave it.
            StandIn(s, "IN_ANDRUS_DOORWAY");
            float faceErr = float.NaN;
            List<List<int>> menus = Play(s, scripts, 200000, new Queue<int>(new[] { 0 }), () =>
            {
                // at the table, during the talk: the hero faces Andrus (EngageAndFace P Andrus)
                Fighter an = s.Combat.Find("ANDRUS");
                float want = Soulbringer.Actors.PlayerMover.HeadingOf(an.Mover.X - s.Hero.X, an.Mover.Y - s.Hero.Y);
                faceErr = Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, s.Hero.Heading));
            });
            output.WriteLine("hero facing error at the first menu: " + faceErr);
            Assert.InRange(faceErr, 0f, 0.15f);
            Assert.True(s.World.Flags.Has("ce_ANDRUS"));
            Assert.Single(menus);
            Assert.Contains(5, menus[0]);
            Assert.False(s.World.Flags.Has("mj_SLEPT_AT_ANDRUS"));

            // Talk again (a click on Andrus) and choose Sleep.
            s.World.Hp = 10;
            uint xp = s.World.Experience;
            s.Messages.Entries.Clear();
            scripts.Engine.Messages.Post("iANDRUS");
            menus = Play(s, scripts, 200000, new Queue<int>(new[] { 5 }));
            foreach (string l in scripts.Engine.Log)
                output.WriteLine(l);
            Assert.Single(menus);   // SetChoiceToExit ends the loop after the scene
            Assert.True(s.World.Flags.Has("mj_SLEPT_AT_ANDRUS"));
            Assert.Equal(s.World.HpMax, s.World.Hp);
            Assert.Equal(xp + (uint)s.World.Flags.Get("xp_SLEPT_AT_ANDRUS"), s.World.Experience);
            Assert.False(s.World.Flags.Has("gt_PLACED_NF_BRIG"));
            Fighter brig = s.Combat.Find("NF_BRIG_1");
            Assert.True(brig == null || !brig.Alive());
            Assert.Equal(0f, scripts.FadeAlpha);
            Assert.False(scripts.Widescreen);
            string nextDay = s.PanelString("pan223");
            Assert.NotNull(nextDay);
            Assert.Contains(s.Messages.Entries, e => e.Text == nextDay && e.Green);
            Assert.NotNull(s.Combat.Find("ANDRUS"));

            // The next morning's menu has no Sleep.
            scripts.Engine.Messages.Post("iANDRUS");
            menus = Play(s, scripts, 200000, new Queue<int>(new[] { 0 }));
            Assert.Single(menus);
            Assert.DoesNotContain(5, menus[0]);
        }

        // Choice 2 "The Rune": Andrus hands his Dreams rune over (AwardOb P, then DeleteObjectsInBackpackWithID ANDRUS,
        // nforest.s:454). He kept a copy, which the hero found on his body (playtest 2026-12-12).
        [GameDataFact]
        public void AndrusGivesHisOnlyRune()
        {
            ScriptWorld scripts;
            PlaySession s = ArriveNforest(out scripts);
            Fighter andrus = s.Combat.Find("ANDRUS");
            Assert.Equal(1, RangedActions.Count(andrus.Carried, "dreams_rune"));
            int others = andrus.Carried.Count - 1;

            StandIn(s, "IN_ANDRUS_DOORWAY");
            Play(s, scripts, 200000, new Queue<int>(new[] { 2, 0 }));
            Assert.True(s.World.Flags.Has("gt_ANDRUS_GIVEN_RUNE"));
            Assert.Equal(1, RangedActions.Count(s.World.Player, "dreams_rune"));
            Assert.Same(andrus, s.Combat.Find("ANDRUS"));
            Assert.False(andrus.Has("dreams_rune"));
            Assert.Equal(others, andrus.Carried.Count);   // the note, the book and the gold stay
            Assert.DoesNotContain(null, andrus.Carried);

            // The night removes and places him again (RemoveC, PlaceC pAN_WORK1), the last scene at pANDRUS_DYING too.
            scripts.Engine.Messages.Post("iANDRUS");
            Play(s, scripts, 200000, new Queue<int>(new[] { 5 }));
            Assert.True(s.World.Flags.Has("mj_SLEPT_AT_ANDRUS"));
            Assert.False(s.Combat.Find("ANDRUS").Has("dreams_rune"));
            scripts.Engine.ExecuteNow("PlaceC ANDRUS pANDRUS_DYING");
            Assert.False(s.Combat.Find("ANDRUS").Has("dreams_rune"));
            Assert.True(s.Combat.Find("ANDRUS").Has("andrusnotes"));
        }

        // The counted form, bags and the item in hand, on a person.
        [GameDataFact]
        public void RemovingItemsFromAPerson()
        {
            ScriptWorld scripts;
            PlaySession s = ArriveNforest(out scripts);
            Fighter f = s.Combat.Find("ANDRUS");
            f.Carried.Clear();
            f.Weapon = null;
            f.Stowed = null;
            Item bag = Item.Create(s.Items.Find("sack5"), "", 1);
            bag.Contents.Add(Item.Create(s.Items.Find("diingot"), "", 1));
            f.Carried.Add(Item.Create(s.Items.Find("diingot"), "", 3));
            f.Carried.Add(bag);

            Assert.Equal(2, f.Remove("DIINGOT", 2));
            Assert.Equal(2, RangedActions.Count(f.Carried, "diingot"));
            Assert.Equal(2, f.Remove("diingot", 0));
            Assert.False(f.Has("diingot"));
            Assert.Same(bag, Assert.Single(f.Carried));

            Item club = Item.Create(s.Items.Find("club"), "", 1);
            f.Weapon = club;
            f.Carried.Add(club);   // in hand and listed: one item
            Assert.Equal(1, f.Remove("club", 0));
            Assert.Null(f.Weapon);
            Assert.False(f.Has("club"));

            f.Weapon = Item.Create(s.Items.Find("staff"), "", 1);   // in hand only
            Assert.Equal(0, f.Remove("club", 0));
            Assert.Equal("staff", f.Weapon.Def.Name);
            Assert.Equal(1, f.Remove("staff", 1));
            Assert.Null(f.Weapon);
        }

        // The skip key in MeetAndrus: the engine ends the vignette, TalkToAndrus starts in the same pass and its menu
        // must still open (the dialogue kept the skip flag until the next tick: CHOICE 0 at once, no Sleep).
        [GameDataFact]
        public void SkippingTheMeetingStillOpensTheMenu()
        {
            ScriptWorld scripts;
            PlaySession s = ArriveNforest(out scripts);
            StandIn(s, "IN_ANDRUS_DOORWAY");
            Play(s, scripts, 30, null);
            Assert.True(scripts.Engine.Busy());
            scripts.Skip();
            List<List<int>> menus = Play(s, scripts, 200000, new Queue<int>(new[] { 5 }));
            Assert.True(s.World.Flags.Has("ce_ANDRUS"));
            Assert.Single(menus);
            Assert.True(s.World.Flags.Has("mj_SLEPT_AT_ANDRUS"));
        }

        // The craft book's info screen word-wraps a ~1300-character description every frame; the line fit grows
        // the prefix from the front (it measured the whole remaining text ~1300 times per line: ~200 ms frames).
        [GameDataFact]
        public void BookTextFitsQuickly()
        {
            string d = AppContext.BaseDirectory;
            while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d, "Soulbringer.sln")))
                d = System.IO.Path.GetDirectoryName(d);
            string path = System.IO.Path.Combine(d ?? ".", "assets", "ui", "fonts", "5pxy.json");
            if (!System.IO.File.Exists(path))
                return;   // imported assets missing (run the asset import)
            UiFont font = UiFont.Load(path);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            Item it = Item.Create(cat.Find("craftbook"), "b", 1);
            it.Flags |= Item.FlagIdentified;
            ItemInfoScreen scr = new ItemInfoScreen(it, cat);
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Hud, font);
            UiText text = new UiText();
            Assert.True(scr.Lines(text)[2].Length > 1000);
            scr.Build(new UiDrawList(), fonts, text);
            // Fastest of 20 builds: a slow layout is slow every time, while parallel tests only delay some builds.
            double ms = double.MaxValue;
            for (int i = 0; i < 20; i++)
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                scr.Build(new UiDrawList(), fonts, text);
                ms = Math.Min(ms, sw.Elapsed.TotalMilliseconds);
            }
            output.WriteLine("ItemInfoScreen.Build: " + ms.ToString("F2") + " ms");
            Assert.True(ms < 20, "book screen build " + ms + " ms");
        }
    
        // UsePedestal (nforest, MSG-iPED_ANDRUS): with the dreams rune the hero walks to pLOOK_AT_EASEL and faces its
        // angle, plays cM_TOSS_GENTLE with FX_Sprinkle (sound 0x2e0), the rune leaves the backpack, f_ATTUNED_DREAMS
        // and its xp are given and SpellPanel DREAMS asks for the magic screen on school 4. Using it again opens the
        // panel at once.
        [GameDataFact]
        public void PedestalAttunesTheDreamsRune()
        {
            ScriptWorld scripts;
            PlaySession s = ArriveNforest(out scripts);
            s.World.Player.Give(Item.Create(s.Items.Find("dreams_rune"), "", 1));
            Assert.True(s.World.Player.Has("dreams_rune"));
            uint xp = s.World.Experience;
            scripts.Engine.Messages.Post("iPED_ANDRUS");
            bool tossed = false;
            Soulbringer.Animation.ClipRef toss = scripts.CaptureClip("cM_TOSS_GENTLE");   // vigmcap.dat: RNMEdl1
            Assert.NotNull(toss);
            for (int i = 0; i < 6000 && s.PendingSpellPanel < 0; i++)
            {
                Play(s, scripts, 1, null);
                if (toss != null && s.HeroAnim.Player.Current == toss)
                    tossed = true;
            }
            Assert.True(tossed, "cM_TOSS_GENTLE played");
            Assert.Contains(scripts.Engine.Log, l => l.Contains("FX_Sprinkle at P"));
            Assert.Equal(4, s.PendingSpellPanel);
            Assert.False(s.World.Player.Has("dreams_rune"));
            Assert.True(s.World.Flags.Has("f_ATTUNED_DREAMS"));
            Assert.Equal(xp + (uint)s.World.Flags.Get("xp_DREAMS"), s.World.Experience);
            PointRecord p = s.FindPoint("pLOOK_AT_EASEL");
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(p.Angle, s.Hero.Heading)) < 0.2f, "faces the easel");

            s.PendingSpellPanel = -1;
            Play(s, scripts, 3000, new Queue<int>());
            scripts.Engine.Messages.Post("iPED_ANDRUS");
            for (int i = 0; i < 3000 && s.PendingSpellPanel < 0; i++)
                Play(s, scripts, 1, null);
            Assert.Equal(4, s.PendingSpellPanel);
        }
}
}
