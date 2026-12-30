// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The eggshell quest ql006 headless (docs/research/dove-quest.md, docs/mechanics/doves.md): Melissa in southsq,
    // the dove leading across emoors and opening dobelisk, circling and landing on the statue in obelisk, the eggshell,
    // the ApproachObelisk vignette (FX_Obelisk) and the reward.
    public class DoveQuestTests
    {
        readonly ITestOutputHelper output;

        public DoveQuestTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Ticks with the dialogue clock running; an open menu is answered with the next tag of `picks` (0 = leave).
        // With picks, stops once no vignette runs.
        static void Play(PlaySession s, ScriptWorld scripts, int maxTicks, Queue<int> picks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (picks != null && i > 2 && !scripts.Engine.Busy())
                    break;
                if (scripts.Dialogue.Choosing)
                {
                    List<int> tags = scripts.Dialogue.Choices.ConvertAll(c => c.Tag);
                    int want = picks != null && picks.Count > 0 ? picks.Dequeue() : 0;
                    scripts.Dialogue.Pick(tags.IndexOf(want));
                }
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
        }

        static void Enter(PlaySession s, ScriptWorld scripts, string level, string point, int ticks = 300)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), point);
            scripts.EnterLevel();
            Play(s, scripts, ticks, null);
        }

        static AreaRecord Area(PlaySession s, string name)
        {
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
            Assert.Fail("no area " + name);
            return null;
        }

        static void StandIn(PlaySession s, string area)
        {
            int[] q = Area(s, area).Rects[0];
            s.Teleport((q[0] + q[2]) * 0.5f, (q[1] + q[3]) * 0.5f, 0);
        }

        static PointRecord Point(PlaySession s, string name)
        {
            PointRecord p = s.FindPoint(name);
            Assert.NotNull(p);
            return p;
        }

        static double DistTo(Dove d, PointRecord p)
        {
            double dx = d.X - (p.X + p.W / 2), dy = d.Y - (p.Y + p.H / 2);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static int Gold(PlaySession s)
        {
            int g = 0;
            foreach (Item it in s.World.Player.Backpack)
                if (it != null && it.Def.Name == Inventory.GoldName) g += it.Quantity;
            return g + s.World.Player.Gold;
        }

        // The perch each emoors stage waits at and the area that sends the dove on (emoors.s DoveControlLogic).
        static readonly Dictionary<int, string[]> Stages = new Dictionary<int, string[]>
        {
            { 1, new[] { "pDOVE_LAND_1A", "edove1A" } },
            { 2, new[] { "pDOVE_LAND_1B", "edove1B" } },
            { 3, new[] { "pDOVE_LAND_2A", "edove2A" } },
            { 4, new[] { "pDOVE_LAND_2B", "edove2B" } },
            { 5, new[] { "pDOVE_LAND_3A", "edove3A" } },
            { 6, new[] { "pDOVE_LAND_3B", "edove3B" } },
            { 8, new[] { "pDOVE_LAND_4B", "edove4B" } },
            { 9, new[] { "pDOVE_LAND_5", "edove5" } },
            { 11, new[] { "pDOVE_HEX_EXIT", "edove_end" } },
        };

        [GameDataFact]
        public void DoveQuestFromMelissaToTheStatueAndBack()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "southsq"), LevelObjects.Load(fs, "southsq", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            Play(s, scripts, 300, null);

            // 1. Melissa: Work -> my0014, f_DOVE, ql006.
            Assert.NotNull(s.Combat.Find("MEL"));
            scripts.Engine.Messages.Post("iMEL");
            Play(s, scripts, 100000, new Queue<int>(new[] { 1, 0 }));
            Assert.True(s.World.Flags.Has("f_DOVE"));
            Assert.True(s.World.Flags.Has("gt_MEL_SAID_DOVE"));
            Assert.Equal(1, s.World.Quests.Find("ql006").Active);

            // 2. emoors: the dove sits at pDOVE_START, cooing.
            Enter(s, scripts, "emoors", null);
            Dove dove = s.Doves.Find("DOVE");
            Assert.NotNull(dove);
            Assert.True(DistTo(dove, Point(s, "pDOVE_START")) < 300);
            Assert.False(s.Doves.IsFlying("DOVE"));
            Assert.Equal(0, s.World.Flags.Get("gd_DOVE_FLIGHT"));

            // 3. Approach: it flies perch to perch, leading the hero.
            foreach (Soulbringer.Combat.Fighter f in s.Combat.Npcs)
                f.Ai = Soulbringer.Combat.FighterAi.None;   // no fight may hold the dove (!INCOMBAT-P)
            StandIn(s, "edove1");
            bool sawFlight = false;
            List<int> visited = new List<int>();
            for (int guard = 0; guard < 40 && !s.World.Flags.Has("f_REMOVED_DOVE"); guard++)
            {
                for (int i = 0; i < 4000; i++)
                {
                    Play(s, scripts, 1, null);
                    if (s.Doves.IsFlying("DOVE"))
                        sawFlight = true;
                    int st = s.World.Flags.Get("gd_DOVE_FLIGHT");
                    if (s.World.Flags.Has("f_REMOVED_DOVE") || (Stages.ContainsKey(st) && !s.Doves.IsFlying("DOVE") && i > 40))
                        break;
                }
                if (s.World.Flags.Has("f_REMOVED_DOVE"))
                    break;
                int stage = s.World.Flags.Get("gd_DOVE_FLIGHT");
                Assert.True(Stages.ContainsKey(stage), "stage " + stage);
                Dove d = s.Doves.Find("DOVE");
                output.WriteLine("stage {0}: dove at {1},{2},{3} state {4}", stage, d.X, d.Y, d.Z, d.State);
                Assert.True(DistTo(d, Point(s, Stages[stage][0])) < 300, "dove perched at " + Stages[stage][0]);
                if (stage == 11)
                    Assert.NotEqual(Soulbringer.Interaction.DoorState.Locked, s.Doors.Find("dobelisk").State);
                visited.Add(stage);
                StandIn(s, Stages[stage][1]);
            }
            Assert.True(sawFlight);
            Assert.True(s.World.Flags.Has("f_REMOVED_DOVE"));
            Assert.Null(s.Doves.Find("DOVE"));
            Assert.Contains(9, visited);
            Assert.Contains(11, visited);
            output.WriteLine("stages " + string.Join(",", visited));

            // 4. obelisk: the dove circles over the grove entrance (for the second DoveStartLogic waits), flies to the
            // cave and lands on the statue.
            Enter(s, scripts, "obelisk", "HS_EAST_PATH", 0);
            Assert.True(s.World.Flags.Has("gd_DOVE_CONTROL"));
            bool circled = false;
            for (int i = 0; i < 20000 && !s.World.Flags.Has("gt_KILL_THE_DAMN_DOVE"); i++)
            {
                Play(s, scripts, 1, null);
                Dove d = s.Doves.Find("DOVE");
                if (d != null && d.State == 5)
                    circled = true;
            }
            Assert.True(circled);
            Assert.True(s.World.Flags.Has("gt_KILL_THE_DAMN_DOVE"));
            Assert.False(s.World.Flags.Has("f_DOVE"));
            Dove landed = s.Doves.Find("DOVE");
            Assert.NotNull(landed);
            Assert.True(DistTo(landed, Point(s, "pDOVE_LAND")) < 300);

            // 5. The statue (rtr.dat c_r_eggshell) gives the eggshell.
            ItemActions.Search(s, "eggshell");
            Item shell = null;
            foreach (Item it in s.LevelItems())
                if (it.Def.Name == "eggshell") shell = it;
            Assert.NotNull(shell);
            ItemActions.PickUp(s, shell, false);
            Assert.True(s.World.Player.Has("eggshell"));

            // 6. ApproachObelisk: the strike at pEFFECT, then xp_OBELISK.
            uint xp = s.World.Experience;
            StandIn(s, "obelisk_zone");
            bool struck = false;
            for (int i = 0; i < 100000 && !(s.World.Flags.Has("gd_APPROACHED_OBELISK") && i > 2 && !scripts.Engine.Busy()); i++)
            {
                if (scripts.Dialogue.Choosing)
                    scripts.Dialogue.Pick(0);
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (s.Strikes.Count > 0)
                {
                    struck = true;
                    LightningStrike st = s.Strikes[0];
                    PointRecord fx = Point(s, "pEFFECT");
                    Assert.Equal(fx.X + fx.W * 0.5f, st.Points[10].X);
                    Assert.True(st.Points[0].Z - st.Points[10].Z > 2500);
                    Assert.True(st.Sparks.Count > 40);
                }
            }
            Assert.True(struck);
            Assert.Equal(xp + (uint)s.World.Flags.Get("xp_OBELISK"), s.World.Experience);

            // 7. Back to Melissa: the eggshell for 25 gold and xp_MEL_EGGSHELL; ql006 completed.
            Enter(s, scripts, "southsq", null);
            xp = s.World.Experience;
            int gold = Gold(s);
            scripts.Engine.Messages.Post("iMEL");
            Play(s, scripts, 100000, new Queue<int>(new[] { 1, 0 }));
            Assert.True(s.World.Flags.Has("gt_MEL_GOT_EGGSHELL"));
            Assert.False(s.World.Player.Has("eggshell"));
            Assert.Equal(0, s.World.Quests.Find("ql006").Active);
            Assert.Equal(gold + 25, Gold(s));
            Assert.Equal(xp + (uint)s.World.Flags.Get("xp_MEL_EGGSHELL"), s.World.Experience);
        }

        // The flight model: 16 units a tick toward the target, landing within 25; CircleDove circles at radius 256
        // around its point (not flying, so FLYING- is false); a missing dove counts as flying.
        [Fact]
        public void FlightAndCircling()
        {
            DoveFlock f = new DoveFlock(null, 200, 200);
            Assert.True(f.IsFlying("DOVE"));
            Dove d = f.Place("DOVE", 1000, 1000);
            Assert.Equal(3, d.State);
            Assert.False(f.IsFlying("dove"));
            Assert.Equal(10, d.Z);
            f.Move("DOVE", 1000, 2600);
            Assert.True(f.IsFlying("DOVE"));
            f.Update(1);
            Assert.Equal(1016, d.Y);
            int ticks = 1;
            while (f.IsFlying("DOVE") && ticks < 1000)
            {
                f.Update(1);
                ticks++;
            }
            Assert.InRange(ticks, 95, 101);   // 1600 / 16
            Assert.Equal(2600, d.Y);
            Assert.InRange((int)d.State, 1, 4);

            f.Circle("DOVE", 3000, 3000, 256);
            Assert.True(f.IsFlying("DOVE"));
            for (int i = 0; i < 1000 && d.State != 5; i++)
                f.Update(1);
            Assert.Equal(5, d.State);
            Assert.False(f.IsFlying("DOVE"));
            f.Update(200);
            double r = Math.Sqrt((d.X - 3000.0) * (d.X - 3000.0) + (d.Y - 3000.0) * (d.Y - 3000.0));
            Assert.InRange(r, 254, 257);
            Assert.Equal(266, d.Z);
            Assert.True(f.Remove("dove"));
            Assert.Empty(f.Doves);
        }

        // The art: BODY + two WINGs while flapping, the sitting DOVE otherwise, from the level's story-state Dove
        // directory (doves.md C).
        [GameDataFact]
        public void DoveCardsFromTheLevelModel()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Assert.Equal("levels/obelisk/HS1/Dove", Soulbringer.Character.DovePoser.ModelDir(fs, "obelisk"));
            string path = Soulbringer.Character.DovePoser.ModelDir(fs, "emoors");
            Assert.Equal("levels/emoors/WM1/Dove", path);
            Soulbringer.Formats.Character.CharacterDir dir = Soulbringer.Formats.Character.CharacterDir.Load(fs, path, null);
            Soulbringer.Character.CharacterAsset asset = Soulbringer.Character.CharacterAtlasBuilder.Build(dir,
                new Soulbringer.Formats.Character.CharacterPageSource(fs, path)).Asset;
            Assert.Empty(asset.MissingPages);
            DoveFlock f = new DoveFlock(null, 200, 200);
            Dove d = f.Place("DOVE", 5000, 5000);
            Soulbringer.Maths.Vec3 cam = new Soulbringer.Maths.Vec3(5600, 400, 5000);
            List<Soulbringer.Character.PartQuad> flap = Soulbringer.Character.DovePoser.Pose(asset, d, cam);
            Assert.Equal(3, flap.Count);
            Assert.Equal("BODY", asset.Parts[flap[0].Part].Name, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("WING", asset.Parts[flap[1].Part].Name, StringComparer.OrdinalIgnoreCase);
            d.State = 2;
            List<Soulbringer.Character.PartQuad> sit = Soulbringer.Character.DovePoser.Pose(asset, d, cam);
            Assert.Single(sit);
            Assert.Equal("DOVE", asset.Parts[sit[0].Part].Name, StringComparer.OrdinalIgnoreCase);
        }
    }
}
