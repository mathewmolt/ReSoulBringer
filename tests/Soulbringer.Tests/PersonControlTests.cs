// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The level's people (docs/mechanics/person-control.md): every PlaceC'd person with a cinfo model is placed, runs
    // its ai.dll-style controller (sequences, switches, filters, wander) and talks through its MSG-i vignette.
    public class PersonControlTests
    {
        readonly ITestOutputHelper output;

        public PersonControlTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // A session in `level` with the given flags set before its SETUP runs.
        public static PlaySession Enter(string level, out ScriptWorld scripts, params string[] flags)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            foreach (string f in flags)
                s.World.Flags.Set(f, 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            return s;
        }

        // Ticks with the dialogue clock running; menus answered with `pick` (0: leave). Returns the spoken line ids.
        public static List<string> Play(PlaySession s, ScriptWorld scripts, int ticks, int pick = 0, bool untilIdle = false)
        {
            List<string> said = new List<string>();
            for (int i = 0; i < ticks; i++)
            {
                if (untilIdle && i > 2 && !scripts.Engine.Busy())
                    break;
                if (scripts.Dialogue.Choosing)
                {
                    List<int> tags = scripts.Dialogue.Choices.ConvertAll(c => c.Tag);
                    scripts.Dialogue.Pick(Math.Max(0, tags.IndexOf(pick)));
                    pick = 0;
                }
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                if (scripts.Dialogue.Speaking && scripts.Dialogue.LineId != null && (said.Count == 0 || said[said.Count - 1] != scripts.Dialogue.LineId))
                    said.Add(scripts.Dialogue.LineId);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
            return said;
        }

        // Skips the entry vignettes until no vignette runs.
        public static void Settle(PlaySession s, ScriptWorld scripts)
        {
            for (int i = 0; i < 3000 && scripts.Engine.Busy(); i++)
            {
                scripts.Skip();
                Play(s, scripts, 1);
            }
            Assert.False(scripts.Engine.Busy());
        }

        static void Far(PlaySession s, Fighter f)
        {
            // the hero stands well out of the persons' sight (corner of the map)
            s.Teleport(f.Mover.X + 4000 < s.Level.Map.Width * 256 ? f.Mover.X + 4000 : f.Mover.X - 4000, f.Mover.Y, 0);
        }

        static Fighter Person(PlaySession s, string name)
        {
            Fighter f = s.Combat.Find(name);
            Assert.True(f != null, name + " is not placed");
            return f;
        }

        // Madrigal (faith): the patrol guard walks his four points and fidgets (SequenceRandomlySelects), turns to the
        // hero on sight (SwitchOnSightOfPlayer LookAtTurnFollow P) and talks: mg0001 before the night at Andrus's,
        // mg0008 after, then RunS MadGuardPatrolAOrders puts the patrol back.
        [GameDataFact]
        public void MadrigalGuardsPatrolAndTalk()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Play(s, scripts, 10);
            Fighter pat = Person(s, "MG_PATA");
            Fighter capt = Person(s, "MG_CAPT");
            Assert.True(pat.Good && capt.Good);
            output.WriteLine("MG_PATA " + pat.Actor.Control.Describe());
            Assert.IsType<SwitchControl>(pat.Actor.Control);
            SequenceControl seq = Assert.IsType<SequenceControl>(((SwitchControl)pat.Actor.Control).Normal);
            Assert.Equal(2, seq.Mode);
            Assert.Equal(7, seq.Items.Count);
            Far(s, pat);
            float x0 = pat.Mover.X, y0 = pat.Mover.Y;
            float walked = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                float px = pat.Mover.X, py = pat.Mover.Y;
                Play(s, scripts, 1);
                walked += (float)Math.Sqrt((pat.Mover.X - px) * (pat.Mover.X - px) + (pat.Mover.Y - py) * (pat.Mover.Y - py));
            }
            output.WriteLine("MG_PATA walked " + walked + " from " + x0 + "," + y0 + " to " + pat.Mover.X + "," + pat.Mover.Y);
            Assert.True(walked > 500, "the patrol walks");

            // in sight: he turns to the hero
            s.Teleport(pat.Mover.X + 600, pat.Mover.Y, 0);
            Play(s, scripts, 120);
            Assert.True(((SwitchControl)pat.Actor.Control).OnSub);
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(s.Hero.X - pat.Mover.X, s.Hero.Y - pat.Mover.Y);
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, pat.Mover.Heading)) < 0.2f);

            scripts.Engine.Messages.Post("iMG_PATA");
            List<string> said = Play(s, scripts, 3000, 0, true);
            output.WriteLine("before: " + string.Join(" ", said));
            Assert.Contains("mg0001", said);
            Assert.IsType<SwitchControl>(pat.Actor.Control);   // the orders again

            s.World.Flags.Set("mj_SLEPT_AT_ANDRUS", 1);
            scripts.Engine.Messages.Post("iMG_PATA");
            said = Play(s, scripts, 3000, 0, true);
            output.WriteLine("after: " + string.Join(" ", said));
            Assert.Contains("mg0008", said);
        }

        // Striking a Madrigal guard provokes both (MG_PATA_Attacked: gt_MG_CAPT_FIGHT, GiveSightOfPlayerTo MG_CAPT,
        // the orders re-run with SwitchOnSightOfPlayer AttackDemo2): the captain comes for the hero.
        [GameDataFact]
        public void StruckGuardProvokesTheCaptain()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Play(s, scripts, 10);
            Fighter pat = Person(s, "MG_PATA");
            Fighter capt = Person(s, "MG_CAPT");
            // the entry vignette still runs here; skipping it now finishes its hero moves (534de7f), so settle it
            // before placing the hero by the captain
            Settle(s, scripts);
            s.Teleport(capt.Mover.X + 700, capt.Mover.Y, 0);
            Settle(s, scripts);
            s.Combat.Damage(pat, 1, s.Combat.Hero);
            Play(s, scripts, 120);
            foreach (string l in scripts.Engine.Log) if (l.Contains("vig") || l.Contains("VIG") || l.Contains("run")) output.WriteLine(l);
            bool k;
            output.WriteLine("damaged " + scripts.Query("DAMAGED-MG_PATA", out k) + " busy " + scripts.Engine.Busy() + " hp " + pat.Hp + " dmg " + pat.Damaged);
            Assert.True(s.World.Flags.Has("gt_MG_CAPT_FIGHT"));
            Assert.True(capt.Hostile);
            Assert.Equal(FighterAi.Attack, capt.Ai);
        }

        // nforest: Andrus is placed and, after the night, runs AndrusActions (his work routine).
        [GameDataFact]
        public void AndrusRunsHisActions()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("nforest", out scripts, "f_PLAYED_INTRO_PUB_VIG", "mj_SLEPT_AT_ANDRUS");
            Play(s, scripts, 60);
            Fighter an = Person(s, "ANDRUS");
            Assert.True(an.Good);
            // the end of a talk after the night: RunS AndrusActions
            scripts.Engine.Messages.Post("iANDRUS");
            Play(s, scripts, 6000, 0, true);
            Assert.NotNull(an.Actor);
            SwitchControl sw = Assert.IsType<SwitchControl>(an.Actor.Control);
            Assert.Equal(2, Assert.IsType<SequenceControl>(sw.Normal).Mode);
            output.WriteLine("ANDRUS " + an.Actor.Control.Describe() + " at " + an.Mover.X + "," + an.Mover.Y);
            Far(s, an);
            float walked = 0;
            for (int i = 0; i < 60 * 60; i++)
            {
                float px = an.Mover.X, py = an.Mover.Y;
                Play(s, scripts, 1);
                walked += (float)Math.Sqrt((an.Mover.X - px) * (an.Mover.X - px) + (an.Mover.Y - py) * (an.Mover.Y - py));
            }
            output.WriteLine("ANDRUS walked " + walked + ": " + an.Actor.Control.Describe());
            Assert.True(walked > 100 || an.Actor.Task == ScriptTask.Capture);
        }

        static float Dist(Fighter f, PointRecord p)
        {
            float dx = f.Mover.X - (p.X + p.W * 0.5f), dy = f.Mover.Y - (p.Y + p.H * 0.5f);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // market1 (the Madrigal inn), the first night: SETUP places Will, Emma, Alph and Barthelago at the bar and
        // PubIntro plays with all four (they turn to the hero, Emma walks off to pEMMA_PAUSE / pEMMA_LEAVE).
        [GameDataFact]
        public void PubIntroHasAllFourAtTheBar()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", out scripts);
            foreach (string n in new[] { "WILL", "EMMA", "ALPH", "BARTH" })
            {
                Fighter f = Person(s, n);
                Assert.True(Dist(f, s.FindPoint("p" + n + "_BAR")) < 2, n + " at the bar");
            }
            Fighter emma = s.Combat.Find("EMMA");
            float ex = emma.Mover.X, ey = emma.Mover.Y;
            Play(s, scripts, 60 * 60);
            Assert.True(scripts.Engine.Busy() || s.World.Flags.Has("f_PLAYED_INTRO_PUB_VIG"));
            float moved = (float)Math.Sqrt((emma.Mover.X - ex) * (emma.Mover.X - ex) + (emma.Mover.Y - ey) * (emma.Mover.Y - ey));
            output.WriteLine("Emma moved " + moved);
            Assert.True(moved > 100, "Emma walks off during the intro");
            foreach (string n in new[] { "WILL", "ALPH", "BARTH" })
                Assert.NotNull(s.Combat.Find(n).Actor);   // driven by the vignette
        }

        // market1 after Andrus: Will and Emma behind the bar run WillActions / EmmaActions; TalkToEmma speaks; Will's
        // and Emma's trade choices open their shops (ShopPanel WILL_SHOP / EMMA_SHOP).
        [GameDataFact]
        public void InnKeepersWorkTalkAndTrade()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG", "gg_EMMA_DISCOUNT");
            s.HasShopUi = true;
            scripts.Engine.ExecuteNow("LoadScript shops.s");
            scripts.Engine.ExecuteNow("RunS InitShops");
            Settle(s, scripts);
            Fighter emma = Person(s, "EMMA"), will = Person(s, "WILL");
            Assert.Null(s.Combat.Find("ALPH"));
            Assert.True(Dist(emma, s.FindPoint("pEMMA_BAR")) < 300);
            SequenceControl seq = Assert.IsType<SequenceControl>(emma.Actor.Control);
            Assert.Equal(2, seq.Mode);
            Assert.Equal(7, seq.Items.Count);
            Assert.Equal(2, Assert.IsType<SequenceControl>(will.Actor.Control).Mode);
            Play(s, scripts, 60 * 30);

            scripts.Engine.Messages.Post("iEMMA");
            List<string> said = Play(s, scripts, 2000, 1, false);
            output.WriteLine("Emma: " + string.Join(" ", said));
            Assert.Contains("em0002", said);
            Assert.NotNull(s.PendingShop);
            Assert.Equal("EMMA_SHOP", s.PendingShop.Name, true);
            s.PendingShop = null;
            Play(s, scripts, 3000, 0, true);

            scripts.Engine.Messages.Post("iWILL");
            said = Play(s, scripts, 3000, 1, false);
            output.WriteLine("Will: " + string.Join(" ", said));
            Assert.NotNull(s.PendingShop);
            Assert.Equal("WILL_SHOP", s.PendingShop.Name, true);
            Assert.NotEmpty(s.PendingShop.Items);
            s.PendingShop = null;
            Play(s, scripts, 3000, 0, true);
            Assert.False(scripts.Engine.Busy());
        }

        // faith, MeetBartIntro: Barthelago walks from pBARTH_INTRO toward pBART_OFF until the talk turns him to the
        // hero. A guard standing on his path does not stop him: a scripted walk passes through people, so he gets as
        // far as with the path clear (seen in play: he bumped into a soldier and stuck).
        [GameDataFact]
        public void BarthelagoIsNotBlockedByAGuard()
        {
            float clear = BarthWalk(false), blocked = BarthWalk(true);
            output.WriteLine("Barth came within " + clear + " of pBART_OFF (clear path), " + blocked + " (guard in the way)");
            Assert.True(blocked < clear + 30);
        }

        float BarthWalk(bool guardInTheWay)
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Settle(s, scripts);
            PointRecord off = s.FindPoint("pBART_OFF");
            PointRecord start = s.FindPoint("pBARTH_INTRO");
            Fighter g = Person(s, "MG_PATA");
            g.Actor.SetControl(null);
            if (guardInTheWay)
            {
                g.Mover.X = (start.X + off.X) * 0.5f;
                g.Mover.Y = (start.Y + off.Y) * 0.5f;
            }
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, "BART", StringComparison.OrdinalIgnoreCase))
                    s.Teleport((r.Rects[0][0] + r.Rects[0][2]) * 0.5f, (r.Rects[0][1] + r.Rects[0][3]) * 0.5f, 0);
            }
            float best = float.MaxValue;
            for (int i = 0; i < 60 * 20; i++)
            {
                Play(s, scripts, 1);
                Fighter b = s.Combat.Find("BARTH");
                if (b != null)
                    best = Math.Min(best, Dist(b, off));
            }
            Assert.True(s.World.Flags.Has("f_PLAYED_BART"));
            return best;
        }

        // Saving keeps the controllers (rebuild choice, s_rebuild.sav): the Madrigal patrol saved mid-walk is still a
        // random patrol after a load into a fresh session and walks again; the original three files do not change
        // with the controllers (they are only in the sidecar).
        [GameDataFact]
        public void PatrolSurvivesSaveAndLoad()
        {
            string lib = System.IO.Path.Combine(SampleSaves.Dir(), "before-dove-quest", "save");
            if (!System.IO.Directory.Exists(lib)) return;
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sb-ctl-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                ScriptWorld scripts;
                PlaySession s = Enter("faith", out scripts);
                Settle(s, scripts);
                Fighter pat = Person(s, "MG_PATA");
                Far(s, pat);
                Play(s, scripts, 300);
                SequenceControl seq0 = (SequenceControl)((SwitchControl)pat.Actor.Control).Normal;
                output.WriteLine("saved: " + pat.Actor.Control.Describe() + " at entry " + seq0.Current + ", lines " + pat.Actor.Journal.Count);
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
                string err;
                Assert.True(svc.Save(s, 3, "patrol", out err), err);
                Assert.True(System.IO.File.Exists(System.IO.Path.Combine(tmp, "save3", ControlSaveFile.Name)));

                GameFileSystem fs = GameFileSystem.FromEnvironment();
                PlaySession f = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
                ScriptWorld fscripts = new ScriptWorld(f);
                fscripts.Dialogue = new DialogueSystem();
                f.LoadWorld(svc.Load(fs, f.Items, 3, out err));
                Assert.Null(err);
                f.EnterLevel(LevelLoader.Load(fs, f.PendingLevel), LevelObjects.Load(fs, f.PendingLevel, null), f.PendingPoint);
                Fighter lp = Person(f, "MG_PATA");
                Assert.NotNull(lp.Actor);
                output.WriteLine("loaded: " + lp.Actor.Control.Describe());
                SwitchControl sw = Assert.IsType<SwitchControl>(lp.Actor.Control);
                SequenceControl seq = Assert.IsType<SequenceControl>(sw.Normal);
                Assert.Equal(2, seq.Mode);
                Assert.Equal(7, seq.Items.Count);
                Assert.Equal(seq0.Current, seq.Current);
                Far(f, lp);
                float walked = 0;
                for (int i = 0; i < 60 * 60; i++)
                {
                    float px = lp.Mover.X, py = lp.Mover.Y;
                    Play(f, fscripts, 1);
                    walked += (float)Math.Sqrt((lp.Mover.X - px) * (lp.Mover.X - px) + (lp.Mover.Y - py) * (lp.Mover.Y - py));
                }
                output.WriteLine("walked after load " + walked);
                Assert.True(walked > 500, "the patrol walks again after the load");

                // the controllers live in the sidecar only: the original three files are the same with or without them
                string a = System.IO.Path.Combine(tmp, "save1"), b = System.IO.Path.Combine(tmp, "save2");
                Assert.True(svc.Save(f, 1, "with", out err), err);
                Assert.True(System.IO.File.Exists(System.IO.Path.Combine(a, ControlSaveFile.Name)));
                foreach (SavedPerson p in f.World.Persons.Persons)
                    p.Control = null;
                foreach (Fighter n in f.Combat.Npcs)
                    n.Actor = null;
                Assert.True(svc.Save(f, 2, "without", out err), err);
                // no controllers left in the sidecar (it may still hold persons the original files lack: "body" lines)
                string side = System.IO.Path.Combine(b, ControlSaveFile.Name);
                Assert.True(!System.IO.File.Exists(side) || ControlSaveFile.Read(System.IO.File.ReadAllText(side)).Count == 0);
                foreach (string n in new[] { "s_main.sav", "s_script.sav", "s_ai.sav" })
                    Assert.Equal(System.IO.File.ReadAllBytes(System.IO.Path.Combine(a, n)), System.IO.File.ReadAllBytes(System.IO.Path.Combine(b, n)));
            }
            finally
            {
                if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true);
            }
        }

        // pathfind.tyy / .tyz of every level parse to the end; faith has 88 corner vertices (N 274), edges are
        // symmetric and every positioned vertex lies on the map.
        [GameDataFact]
        public void PathfindGraphsParse()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int levels = 0;
            foreach (string dir in System.IO.Directory.GetDirectories(System.IO.Path.Combine(fs.GameDir, "levels")))
            {
                string lv = System.IO.Path.GetFileName(dir);
                if (!fs.Exists("levels/" + lv + "/pathfind.tyy") || !fs.Exists("levels/" + lv + "/pathfind.tyz"))
                    continue;
                Soulbringer.Formats.Level.PathfindGraph g = Soulbringer.Formats.Level.PathfindGraph.Parse(
                    fs.ReadAllBytes("levels/" + lv + "/pathfind.tyy"), fs.ReadAllBytes("levels/" + lv + "/pathfind.tyz"));
                for (int v = 2; v < g.VertexCount; v++)
                {
                    if (!g.Has(v)) continue;
                    Assert.InRange(g.X[v], -256, g.Width * 256 + 256);
                    foreach (int u in g.Neighbours[v])
                        Assert.Contains(v, g.Neighbours[u]);
                }
                if (lv == "faith")
                {
                    Assert.Equal(274, g.VertexCount);
                    Assert.Equal(88, g.StaticCount);
                }
                levels++;
            }
            Assert.True(levels > 40, "levels " + levels);
        }

        // Wander follows the graph: every path is 1..10 graph vertices, consecutive ones graph neighbours.
        // WanderInRectangle CALDOR pCALDOR_A pCALDOR_B (newhex.s:508) is ONE rectangle from A's centre to B's centre (the
        // lab), not two 64x64 squares at its corners: Caldor walks the whole lab instead of pinning himself in corner B
        // (playtest 2026-11-03: he spun there and PotionFromCaldor's Engage never finished).
        [GameDataFact]
        public void CaldorWandersTheWholeLab()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("newhex", out scripts, "ce_MALKUTH", "gt_PLACED_CALDOR_IN_HEX");
            Settle(s, scripts);
            scripts.Engine.ExecuteNow("PlaceC CALDOR pCALDOR_IN_LAB");   // as the skull summoning (newhex.s:389-390)
            scripts.Engine.ExecuteNow("RunS CaldorActions");
            Fighter caldor = Person(s, "CALDOR");
            PointRecord a = s.FindPoint("pCALDOR_A"), b = s.FindPoint("pCALDOR_B");
            float x0 = a.X + a.W / 2, y0 = a.Y + a.H / 2, x1 = b.X + b.W / 2, y1 = b.Y + b.H / 2;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 4000; i++)
            {
                Play(s, scripts, 1);
                minX = Math.Min(minX, caldor.Mover.X); maxX = Math.Max(maxX, caldor.Mover.X);
                minY = Math.Min(minY, caldor.Mover.Y); maxY = Math.Max(maxY, caldor.Mover.Y);
            }
            output.WriteLine("Caldor x " + minX + ".." + maxX + " y " + minY + ".." + maxY);
            Assert.True(maxX - minX > 600 && maxY - minY > 600, "Caldor walks about the lab, not off to one corner");
            // he stays (about) inside the rectangle: leg ends are inside it, the route between them may bulge a little
            Assert.InRange(minX, x0 - 300, x1 + 300);
            Assert.InRange(maxX, x0 - 300, x1 + 300);
            Assert.InRange(minY, y0 - 300, y1 + 300);
            Assert.InRange(maxY, y0 - 300, y1 + 300);

            // then the potion scene (experience changed, the hero in the lab) runs to its end by itself
            s.Teleport(20232, 23924, 0);
            s.World.Experience = s.World.RememberedExperience + 50;   // EPCHANGED, as after the summoning's AwardEP
            scripts.Engine.ExecuteNow("PostMsg iCALDOR");   // a click on Caldor (MSG-iCALDOR)
            List<string> said = Play(s, scripts, 20, 0);
            // well inside one UUComplete timeout (30 s = 1000 ticks): no wait may run into it
            said.AddRange(Play(s, scripts, 900, 0, true));
            ScriptWait waiting = scripts.Engine.CurrentWait();
            output.WriteLine("said " + string.Join(" ", said) + "; waiting on " + (waiting != null ? waiting.Describe() : "-"));
            Assert.Contains("ct0001", said);
            Assert.False(scripts.Engine.Busy(), "PotionFromCaldor finished without a skip");
        }

        // Hammer's anvil TDCapture (eriv.s:1130, after he examines Powder's metal): the stand point the clip gives lies
        // inside the anvil's collision box, so the walk slides along it without ever arriving or being Blocked. It
        // waited out the 20 s stuck timeout before the first strike (playtest 2026-11-03). Near the target with no
        // headway the walk now ends, and the strike follows within a couple of seconds.
        [GameDataTheory]
        [InlineData(2369, 27804)]
        [InlineData(2480, 27879)]
        public void HammerReachesTheAnvilFromBesideIt(int x, int y)
        {
            ScriptWorld scripts;
            PlaySession s = Enter("eriv", out scripts);
            Settle(s, scripts);
            scripts.Engine.ExecuteNow("PlaceC HAMMER pANVIL");
            Fighter hammer = Person(s, "HAMMER");
            hammer.Mover.X = x;   // where the examine clip's root motion left him (two runs)
            hammer.Mover.Y = y;
            scripts.Engine.ExecuteNow("TDCapture HAMMER cM_HAMMER_ANVIL pANVIL 220 9 notifies 3 220 HammerAnvilDing 350 HammerAnvilDing 500 HammerAnvilDing");
            int ticks = 0;
            while (ticks < 1000 && hammer.Actor.Task != ScriptTask.Capture)
            {
                Play(s, scripts, 1);
                ticks++;
            }
            output.WriteLine("strike after " + ticks + " ticks at " + hammer.Mover.X + "," + hammer.Mover.Y);
            Assert.True(ticks < 100, "the strike starts within 3 s, not after the stuck timeout");
        }

        // A hit does not end a scripted capture pose (Laen and Candice in gthor, Capture LAEN cM_CLUTCH_NECK_TOPPLE):
        // the capture controller's slot +0x34, the one the hit call (ai 0x10006e50) pokes, is the no-op ai 0x1000d220.
        // Before, the rebuild played its NPC reaction clip over the pose and the person got up.
        [GameDataFact]
        public void AHitDoesNotEndACapturePose()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("eriv", out scripts);
            Settle(s, scripts);
            scripts.Engine.ExecuteNow("PlaceC HAMMER pANVIL");
            Fighter hammer = Person(s, "HAMMER");
            scripts.Engine.ExecuteNow("Capture HAMMER cM_HAMMER_ANVIL");
            Play(s, scripts, 2);
            Assert.Equal(ScriptTask.Capture, hammer.Actor.Task);
            Soulbringer.Animation.ClipRef clip = hammer.Actor.Capture;
            Assert.NotNull(clip);
            bool hostile = hammer.Hostile;
            s.Combat.Damage(hammer, 3, s.Combat.Hero);
            Assert.False(hammer.Reacting);
            Assert.Equal(hostile, hammer.Hostile);
            Assert.Same(clip, hammer.Anim.Player.Current);
            Play(s, scripts, 5);
            Assert.Equal(ScriptTask.Capture, hammer.Actor.Task);
            Assert.Same(clip, hammer.Anim.Player.Current);
        }

        // Engage toward a living person follows that person: the walk ends within the distance of where he is now, not
        // where he stood when the command ran (blands EnterTowerOfBlood: Engage P BANE 500 while Bane walks to the
        // door; the hero ran to Bane's old spot and they crossed, playtest 2026-11-03).
        [GameDataFact]
        public void EngageFollowsAMovingPerson()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("eriv", out scripts);
            Settle(s, scripts);
            scripts.Engine.ExecuteNow("PlaceC HAMMER pANVIL");
            Fighter hammer = Person(s, "HAMMER");
            float hx = hammer.Mover.X, hy = hammer.Mover.Y;
            s.Teleport(hx + 1200, hy, 0);
            scripts.Engine.ExecuteNow("Engage P HAMMER 300");
            Play(s, scripts, 10);
            // he moves on, past the hero's first goal
            hammer.Mover.X = hx + 600;
            hammer.Mover.Y = hy - 500;
            ScriptActor hero = scripts.Actor("P");
            for (int i = 0; i < 600 && hero.Task != ScriptTask.None; i++)
                Play(s, scripts, 1);
            float dx = hammer.Mover.X - s.Hero.X, dy = hammer.Mover.Y - s.Hero.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            output.WriteLine("hero at " + s.Hero.X + "," + s.Hero.Y + ", " + d + " from Hammer");
            Assert.Equal(ScriptTask.None, hero.Task);
            Assert.InRange(d, 200, 360);
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(Soulbringer.Actors.PlayerMover.HeadingOf(dx, dy), s.Hero.Heading)) < 0.3f, "faces him");
        }

        // MoveC_1tel through a level exit: the assassins in the Flock of Seagulls walk out of the inn door (SG_INN_IN,
        // t_NS_INN_OUT) to pC_3A in the town (shadow1.s:176/185). They leave the inn's map for newshad, where its
        // SETUP removes them (IF ONMAP-FOS_ASSN_F RemoveC). Before, the unknown point made the command a no-op and
        // they stood in the inn doing nothing (playtest 2026-11-03).
        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void InnAssassinsLeaveForTheTown(bool skip)
        {
            ScriptWorld scripts;
            PlaySession s = Enter("shadow1", out scripts);
            Settle(s, scripts);
            Assert.NotNull(s.Combat.Find("FOS_ASSN_F"));
            Assert.NotNull(s.Combat.Find("FOS_ASSN_M"));
            scripts.Engine.ExecuteNow("RunS AssassinsInFlockOfSeagulls");
            if (skip)
                Settle(s, scripts);
            else
                Play(s, scripts, 3000, 0, true);
            Play(s, scripts, 600);   // the walk to the door ends after the scene
            Assert.Null(s.Combat.Find("FOS_ASSN_F"));
            Assert.Null(s.Combat.Find("FOS_ASSN_M"));
            Assert.False(scripts.PersonOnMap("FOS_ASSN_F"));
            Assert.Null(s.SavedPersonHere("FOS_ASSN_M"));
            SavedPerson there = s.World.Persons.Find("newshad", "FOS_ASSN_F");
            PointRecord c3 = s.FindPointIn("newshad", "pC_3A");
            Assert.NotNull(there);
            Assert.Equal(c3.X + c3.W / 2, there.X, 1);
            Assert.Equal(c3.Y + c3.H / 2, there.Y, 1);
            // LooseOb FOS_ASSN_M contract (obj_loose_item_attach_by_name 0x546d68): the drunk one leaves his contract
            // on the inn floor, for Ash (ash.s POS-P-contract)
            Assert.Contains(s.World.MapItems, it => it.Def.Name == "contract" && it.Level == "shadow1");
        }

        [GameDataFact]
        public void WanderWalksTheVertexGraph()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Settle(s, scripts);
            Fighter pat = Person(s, "MG_PATA");
            ScriptActor a = ScriptWorld.ActorOf(pat);
            Soulbringer.Formats.Level.PathfindGraph g = scripts.Graph();
            Assert.NotNull(g);
            int built = 0;
            for (int t = 0; t < 20; t++)
            {
                List<float[]> path = WanderControl.GraphPath(scripts, a);
                if (path == null) continue;
                built++;
                Assert.InRange(path.Count, 1, WanderControl.MaxHops);
                int prev = -1;
                foreach (float[] p in path)
                {
                    int v = -1;
                    for (int k = 2; k < g.VertexCount; k++)
                        if (g.Has(k) && g.X[k] == p[0] && g.Y[k] == p[1]) { v = k; break; }
                    Assert.True(v >= 0, "path point is a vertex");
                    if (prev >= 0) Assert.Contains(v, g.Neighbours[prev]);
                    prev = v;
                }
            }
            Assert.True(built > 0, "a vertex is in sight");
        }

        // Sight (ai 0x1005a010): 2000 units in the 180-degree cone, 1000 all round, then a 15 s memory.
        [GameDataFact]
        public void SightHasConeRangeAndMemory()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Settle(s, scripts);
            Fighter pat = Person(s, "MG_PATA");
            ScriptActor a = ScriptWorld.ActorOf(pat);
            s.Sight = new Soulbringer.Physics.SightMap();   // open ground: nothing blocks the view
            a.Mover.Heading = 0;   // facing +y
            float x = a.Mover.X, y = a.Mover.Y;
            s.Hero.X = x; s.Hero.Y = y + 1800; a.SightGiven = 0;
            Assert.True(scripts.Sees(a));                         // ahead, in range
            s.Hero.Y = y + 2200; a.SightGiven = 0;
            Assert.False(scripts.Sees(a));                        // out of range
            s.Hero.Y = y - 1500; a.SightGiven = 0;
            Assert.False(scripts.Sees(a));                        // behind, beyond the near radius
            s.Hero.Y = y - 800; a.SightGiven = 0;
            Assert.True(scripts.Sees(a));                         // behind but near
            s.Hero.Y = y - 1500;
            Assert.True(scripts.Sees(a));                         // remembered
            Assert.Equal(ScriptWorld.GivenSightSeconds, 15.0f);
        }

        // Talking stops the person (the original deletes its controller: EngageAndFace P EMMA -> ai +0x1a8), the
        // hero walks up, both face each other, she stays put while the conversation runs, and the vignette's
        // closing RunS EmmaActions starts her routine again (from its start, as the original).
        [GameDataFact]
        public void EmmaStopsAndFacesTheHeroWhileTalking()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG");
            Settle(s, scripts);
            Fighter emma = Person(s, "EMMA");
            Play(s, scripts, 60 * 20);
            Assert.IsType<SequenceControl>(emma.Actor.Control);
            s.Teleport(emma.Mover.X + 900, emma.Mover.Y, 0);
            scripts.Engine.Messages.Post("iEMMA");
            Play(s, scripts, 5);
            Assert.Null(emma.Actor.Control);   // deleted while the hero walks up
            bool talked = false;
            float ex = 0, ey = 0;
            for (int i = 0; i < 3000 && !scripts.Dialogue.Choosing; i++)
            {
                Play(s, scripts, 1);
                if (scripts.Dialogue.Speaking && !talked)
                {
                    talked = true;
                    Assert.False(emma.Actor.Control is SequenceControl, "her routine is gone");
                    ex = emma.Mover.X; ey = emma.Mover.Y;
                }
            }
            output.WriteLine("emma " + (emma.Actor.Control == null ? "-" : emma.Actor.Control.Describe()) + " talked " + talked);
            Assert.True(talked, "she speaks");
            Assert.True(scripts.Dialogue.Choosing, "the menu is up");
            // standing where she was when the talk began, facing the hero
            Assert.InRange(emma.Mover.X, ex - 1, ex + 1);
            Assert.InRange(emma.Mover.Y, ey - 1, ey + 1);
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(s.Hero.X - emma.Mover.X, s.Hero.Y - emma.Mover.Y);
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, emma.Mover.Heading)) < 0.2f);
            float hw = Soulbringer.Actors.PlayerMover.HeadingOf(emma.Mover.X - s.Hero.X, emma.Mover.Y - s.Hero.Y);
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(hw, s.Hero.Heading)) < 0.2f);
            // leave: the routine is back
            Play(s, scripts, 3000, 0, true);
            Assert.False(scripts.Engine.Busy());
            SequenceControl seq = Assert.IsType<SequenceControl>(emma.Actor.Control);
            Assert.Equal(2, seq.Mode);
        }

        // MG_PATA: TalkToMadGuardPatrolA turns him (LookAtTurn MG_PATA P replaces his patrol), he stays put during the
        // talk, and RunS MadGuardPatrolAOrders gives the patrol back.
        [GameDataFact]
        public void PatrolGuardStopsWhileTalking()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("faith", out scripts);
            Settle(s, scripts);
            Fighter pat = Person(s, "MG_PATA");
            s.Teleport(pat.Mover.X + 400, pat.Mover.Y, 0);
            scripts.Engine.Messages.Post("iMG_PATA");
            float px = float.NaN, py = 0;
            bool spoke = false;
            for (int i = 0; i < 3000; i++)
            {
                Play(s, scripts, 1);
                if (scripts.Dialogue.Speaking)
                {
                    if (!spoke) { spoke = true; px = pat.Mover.X; py = pat.Mover.Y; }
                    Assert.IsType<TurnControl>(pat.Actor.Control);
                    Assert.InRange(pat.Mover.X, px - 1, px + 1);
                    Assert.InRange(pat.Mover.Y, py - 1, py + 1);
                }
                else if (spoke && !scripts.Engine.Busy())
                    break;
            }
            Assert.True(spoke);
            Assert.IsType<SwitchControl>(pat.Actor.Control);
        }

        // A click on Will behind the inn counter talks at once (the original's click only queues the name, 0x58a820;
        // TalkToWill walks the hero to pP_TALK_WILL itself), from the far side of the counter and from across the room.
        [GameDataFact]
        public void WillTalksAcrossTheCounter()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG");
            Settle(s, scripts);
            Fighter will = Person(s, "WILL");
            PointRecord p = s.FindPoint("pP_TALK_WILL");
            Assert.NotNull(p);
            s.Teleport(p.X + p.W * 0.5f, p.Y + p.H * 0.5f, 0);
            float dx = s.Hero.X - will.Mover.X, dy = s.Hero.Y - will.Mover.Y;
            output.WriteLine("hero to Will " + Math.Sqrt(dx * dx + dy * dy) + ", reach " + Soulbringer.Interaction.Interactor.Reach(s));
            Soulbringer.Interaction.InteractTarget t = new Soulbringer.Interaction.InteractTarget();
            t.Kind = Soulbringer.Interaction.InteractKind.Character;
            t.Fighter = will;
            t.Name = will.Name;
            Soulbringer.Interaction.Interactor.Activate(s, t);
            Assert.False(s.WalkingTo);
            List<string> said = Play(s, scripts, 600);
            output.WriteLine(string.Join(" ", said));
            Assert.Contains(scripts.Engine.Log, l => l.Contains("TalkToWill"));
            Assert.NotEmpty(said);
        }

        // Every Face / LookAtTurn(Follow) P <target> line of the shipped level scripts, run in its level: the
        // hero ends up facing the target (person, point or object record) within 0.1 rad.
        [GameDataFact]
        public void HeroFacingCommandsFaceTheirTarget()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var re = new System.Text.RegularExpressions.Regex(@"^\s*(Face|LookAtTurn|LookAtTurnFollow)\s+P\s+(\S+)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            int run = 0, skipped = 0;
            List<string> bad = new List<string>();
            foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(fs.GameDir, "data", "script"), "*.s"))
            {
                string level = System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (!fs.Exists("levels/" + level + "/pathfind.tyy"))
                    continue;
                List<string[]> cmds = new List<string[]>();
                foreach (string line in System.IO.File.ReadAllLines(f))
                {
                    var m = re.Match(line);
                    if (m.Success)
                        cmds.Add(new[] { m.Groups[1].Value, m.Groups[2].Value });
                }
                if (cmds.Count == 0)
                    continue;
                ScriptWorld scripts;
                PlaySession s = Enter(level, out scripts);
                Settle(s, scripts);
                foreach (string[] c in cmds)
                {
                    float tx, ty, th;
                    if (!scripts.WhereIs(c[1], out tx, out ty, out th))
                    {
                        skipped++;
                        continue;
                    }
                    s.Teleport(tx + 300, ty + 200, 0);   // some way off, facing away
                    scripts.Engine.ExecuteNow(c[0] + " P " + c[1]);
                    ScriptControl mine = scripts.Hero.Control;
                    float err = -1;
                    for (int k = 0; k < 150; k++)
                    {
                        Play(s, scripts, 1);
                        if (scripts.Hero.Control != mine)
                            break;   // a level vignette took the hero over
                        bool turned = c[0].EndsWith("Follow", StringComparison.OrdinalIgnoreCase) ? k > 100 : scripts.Hero.Task == ScriptTask.None;
                        if (k > 0 && turned)
                        {
                            float nx, ny;
                            scripts.WhereIs(c[1], out nx, out ny, out th);
                            // toward the target where it is now, or where it was when the turn began (a walking person)
                            float h0 = s.Hero.Heading;
                            err = Math.Min(
                                Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(Soulbringer.Actors.PlayerMover.HeadingOf(nx - s.Hero.X, ny - s.Hero.Y), h0)),
                                Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(Soulbringer.Actors.PlayerMover.HeadingOf(tx - s.Hero.X, ty - s.Hero.Y), h0)));
                            Play(s, scripts, 10);
                            if (scripts.Hero.Control == mine && !c[0].EndsWith("Follow", StringComparison.OrdinalIgnoreCase))
                                err = Math.Max(err, Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(h0, s.Hero.Heading)));
                            break;
                        }
                    }
                    if (err < 0)
                    {
                        skipped++;
                        scripts.Engine.ExecuteNow("StopC P");
                        continue;
                    }
                    run++;
                    if (err > 0.1f)
                        bad.Add(level + ": " + c[0] + " P " + c[1] + " err " + err);
                    scripts.Engine.ExecuteNow("StopC P");
                }
            }
            output.WriteLine("ran " + run + ", target not on the level " + skipped);
            foreach (string b in bad) output.WriteLine(b);
            Assert.True(run > 10);
            Assert.Empty(bad);
        }

        // newshad.s TalkToMourner: LookAtFollow SHAD_CIT_6 P turns only her upper body, half the way to the hero and at
        // most 30 degrees; hips and feet stay toward the grave, and after the scene she is straight again (her whole
        // body stayed turned to the hero until 2026-12-13).
        [GameDataFact]
        public void MournerOnlyGlancesAtTheHero()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("newshad", out scripts);
            Settle(s, scripts);
            s.Teleport(13594, 24500, 0);
            ScriptActor her = scripts.Actor("SHAD_CIT_6");
            float facing = her.Mover.Heading;
            scripts.Engine.Messages.Post("iSHAD_CIT_6");
            float most = 0;
            bool began = false;
            for (int i = 0; i < 1500 && (!began || scripts.Widescreen); i++)
            {
                Play(s, scripts, 1);
                began |= scripts.Widescreen;
                Assert.Equal(facing, her.Mover.Heading, 2);
                if (her.Anim.Glance > most)
                {
                    most = her.Anim.Glance;
                    her.Anim.Pose(null);
                    Vec3 hip = her.Anim.World[4], crown = her.Anim.World[1], foot = her.Anim.World[19], hero = new Vec3(s.Hero.X, 0, s.Hero.Y);
                    her.Anim.Glance = 0;
                    her.Anim.Pose(null);
                    Assert.Equal(foot.X, her.Anim.World[19].X, 3);
                    Assert.Equal(foot.Z, her.Anim.World[19].Z, 3);
                    Vec3 plain = her.Anim.World[1];
                    her.Anim.Glance = most;
                    if (most > 0.2f)   // the face went toward the hero
                        Assert.True((crown.X - plain.X) * (hero.X - hip.X) + (crown.Z - plain.Z) * (hero.Z - hip.Z) > 0);
                }
            }
            Assert.True(began);
            Assert.InRange(most, 0.35f, HeroAnimator.GlanceLimit);
            Play(s, scripts, 60);
            Assert.Equal(0, her.Anim.Glance);
            Assert.Equal(facing, her.Mover.Heading, 1);
        }

        // LookAt lets go once the rest of the glance is under 15 degrees, or at once when the target is too far round; the
        // person's heading never changes. LookAtFollow holds it until the controller goes, then the body straightens.
        [GameDataTheory]
        [InlineData("LookAt", 0.4f, 0f, 0.02f)]         // half of it is inside the tolerance
        [InlineData("LookAt", 0.9f, 0.1f, 0.25f)]
        [InlineData("LookAt", 2.5f, 0f, 0.02f)]         // beyond the limit: done on the first tick
        [InlineData("LookAtFollow", 0.4f, 0.19f, 0.21f)]
        [InlineData("LookAtFollow", -0.9f, 0.44f, 0.46f)]
        [InlineData("LookAtFollow", 2.5f, 0.52f, 0.53f)]
        public void LookAtTurnsTheUpperBodyOnly(string command, float angle, float least, float greatest)
        {
            ScriptWorld scripts;
            PlaySession s = Enter("newshad", out scripts);
            Settle(s, scripts);
            ScriptActor her = scripts.Actor("SHAD_CIT_6");
            scripts.Engine.ExecuteNow("StopC SHAD_CIT_6");
            Play(s, scripts, 60);
            float facing = her.Mover.Heading, to = facing + angle;
            s.Teleport(her.Mover.X + 400 * (float)Math.Sin(to), her.Mover.Y + 400 * (float)Math.Cos(to), 0);
            scripts.Engine.ExecuteNow(command + " SHAD_CIT_6 P");
            float most = 0;
            for (int i = 0; i < 240; i++)
            {
                Play(s, scripts, 1);
                if (Math.Abs(her.Anim.Glance) > Math.Abs(most))
                    most = her.Anim.Glance;
            }
            Assert.InRange(Math.Abs(most), least, greatest);
            if (most != 0)
                Assert.Equal(Math.Sign(angle), Math.Sign(most));
            Assert.Equal(command == "LookAtFollow", her.Busy());
            scripts.Engine.ExecuteNow("StopC SHAD_CIT_6");
            Play(s, scripts, 60);
            Assert.Equal(0, her.Anim.Glance);
            Assert.Equal(facing, her.Mover.Heading, 3);
        }

        // PlaceC takes a person parked on another level (obj_place_or_spawn_by_name 0x5c9640): Bane, mustered in
        // shadpass, is taken into blood by its SETUP and is no longer at the pass on return. The five Blood Kin that
        // blood ResetStats are gone from the pass too; the other seven stay, as in the original (playtest 2026-11-04:
        // Bane stood at the muster again after dying in the tower).
        [GameDataFact]
        public void PlaceCTakesBaneFromTheMuster()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("shadpass", out scripts, "mj_BLOODMASTER_BANE");
            for (int i = 0; i < 300 && !scripts.Engine.Flags.Has("gt_BLOODLAND_MUSTER"); i++)
                Play(s, scripts, 1);   // the rally (BaneRalliesTroops) starts on a later tick
            Settle(s, scripts);
            Assert.True(scripts.Engine.Flags.Has("gt_BLOODLAND_MUSTER"));
            Fighter bane = s.Combat.Find("BANE");
            Assert.NotNull(bane);
            Assert.NotNull(s.Combat.Find("BLAND_BKIN_A1"));
            Assert.NotNull(s.Combat.Find("BLAND_BKIN_B1"));
            GameFileSystem fs = GameFileSystem.FromEnvironment();

            s.EnterLevel(LevelLoader.Load(fs, "blood"), LevelObjects.Load(fs, "blood", null), null);
            Settle(s, scripts);
            Assert.Same(bane, s.Combat.Find("BANE"));
            Assert.Single(s.Combat.Npcs.FindAll(f => f.Name == "BANE"));
            SavedPerson atPass = s.World.Persons.Find("shadpass", "BANE");
            Assert.True(atPass == null || atPass.Removed);

            s.EnterLevel(LevelLoader.Load(fs, "shadpass"), LevelObjects.Load(fs, "shadpass", null), null);
            Settle(s, scripts);
            Assert.Null(s.Combat.Find("BANE"));
            Assert.Null(s.Combat.Find("BLAND_BKIN_A1"));
            Assert.NotNull(s.Combat.Find("BLAND_BKIN_B1"));
        }

        // gfx_draw_actor_item_and_run_effect_lists (0x4f9790): a person is drawn only in the current region and not
        // when MakeInvisible. hadesrim: the eight statue persons (Necronom model) are invisible, so no Necronom
        // stands at each statue; Dragor in his house is drawn only from inside it (playtest 2026-11-04).
        [GameDataFact]
        public void HadesRimStatuesAndDragorFollowTheDrawRules()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("hadesrim", out scripts);
            Settle(s, scripts);
            for (int i = 1; i <= 8; i++)
            {
                Fighter statue = s.Combat.Find("BKSTAT_" + i);
                Assert.NotNull(statue);
                Assert.False(s.PersonDrawn(statue));
            }
            // NecronomDead's final branch: AwardOb then LooseOb drops the ghost cloak at his feet
            scripts.Engine.ExecuteNow("AwardOb NECRONOM ar_ltr_cl_ghst finally");
            scripts.Engine.ExecuteNow("LooseOb NECRONOM ar_ltr_cl_ghst");
            Assert.Contains(s.World.MapItems, it => it.Def.Name == "ar_ltr_cl_ghst" && it.Level == "hadesrim");
            Fighter dragor = s.Combat.Find("DRAGOR");
            Assert.NotNull(dragor);
            byte house = s.Level.RegionAt((int)dragor.Mover.X, (int)dragor.Mover.Y);
            s.CurrentRegion = house;
            Assert.True(s.PersonDrawn(dragor));
            s.CurrentRegion = (byte)(house == 0 ? 1 : 0);
            Assert.False(s.PersonDrawn(dragor));
            output.WriteLine("Dragor's region " + house + "; hero's " + s.Level.RegionAt((int)s.Hero.X, (int)s.Hero.Y));
        }
}
}
