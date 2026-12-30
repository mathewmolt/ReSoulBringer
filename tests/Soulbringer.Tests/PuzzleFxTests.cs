// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // FX_PuzzleBurn / Freeze / Manifest, the elemental *Damage commands and OBJINAREA- (docs/mechanics/puzzle-fx.md).
    public class PuzzleFxTests
    {
        class Ground : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 100; }
        }

        [Fact]
        public void PuzzleEmitterArtTimerAndVelocity()
        {
            for (int kind = 0; kind < 3; kind++) {
                ParticleSystem fx = new ParticleSystem();
                fx.Puzzle((PuzzleJet)kind, 1000, 2000, 350, 0);
                var e = Assert.Single(fx.PuzzleEmitters);
                Assert.Equal(66, e.Remaining); Assert.Equal(3, e.Rate);
                for (int i = 0; i < 67; i++) fx.Update(1, new Ground());
                Assert.Empty(fx.PuzzleEmitters);
                // 3 per tick over 67 emissions, each living 12 ticks (+1 for the skipped first update).
                Assert.NotEmpty(fx.Particles);
                ParticleDefinition d = fx.Particles[0].Definition;
                Assert.Equal(69, d.Page); Assert.Equal(64, d.U); Assert.Equal(new[] { 160, 128, 96 }[kind], d.V);
                Assert.Equal(6, d.Frames); Assert.Equal(0.5f, d.FrameRate); Assert.Equal(12, d.Lifetime);
                Assert.Equal(0, d.Gravity); Assert.False(d.GroundKill);
                FxParticle last = fx.Particles[fx.Particles.Count - 1];
                Assert.Equal(1000, last.X); Assert.Equal(2000, last.Y); Assert.Equal(350, last.Height);
                // angle 0: sin 0, cos 1 -> vx in [-3, 3], vy in [12, 18], vz in [-3, 3], size 10..24
                Assert.InRange(last.Vx, -3, 3); Assert.InRange(last.Vy, 12, 18); Assert.InRange(last.Vz, -3, 3);
                Assert.InRange(last.Size, 10, 24);
                for (int i = 0; i < 14; i++) fx.Update(1, new Ground());
                Assert.Empty(fx.Particles);
            }
        }

        [Fact]
        public void PuzzleEmitterDirectionFollowsRectAngle()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.Puzzle(PuzzleJet.Burn, 0, 0, 0, (float)(System.Math.PI / 2));
            fx.Update(1, new Ground());
            Assert.Equal(3, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.InRange(p.Vx, 12, 18); Assert.InRange(p.Vy, -3.01, 3.01);
            }
        }

        [Fact]
        public void PuzzleEmitterSurvivesEmstartRoundTrip()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.Puzzle(PuzzleJet.Freeze, 100, 200, 300, 1.5f);
            fx.Update(1, new Ground());
            List<SavedFxEmitter> saved = fx.ExportSaved();
            byte[] b = Assert.Single(saved).Raw;
            Assert.Equal(0, b[0x1c]); Assert.Equal(0xff, b[0x1d]);
            Assert.Equal(FxEmitterSave.TimerId, SaveBytes.GetInt(b, 0x28));
            Assert.Equal(0x10, SaveBytes.GetInt(b, 0x2c));
            Assert.Equal(0x6a, SaveBytes.GetInt(b, 0x30));
            Assert.Equal(1.5f, SaveBytes.GetFloat(b, 0xc));
            Assert.Equal(65, SaveBytes.GetFloat(b, 0x18));
            Assert.Equal(1, FxEmitterSave.PuzzleKind(b));
            ParticleSystem back = new ParticleSystem();
            back.ImportSaved(saved, null, null);
            var e = Assert.Single(back.PuzzleEmitters);
            Assert.Equal(PuzzleJet.Freeze, e.Kind); Assert.Equal(65, e.Remaining); Assert.Equal(1.5f, e.Angle);
            Assert.Equal(100, e.X); Assert.Equal(300, e.Height);
            Assert.Equal(b, Assert.Single(back.ExportSaved()).Raw);
        }

        [Fact]
        public void CommandNamesMapToKindsAndElements()
        {
            Assert.Equal(PuzzleJet.Burn, ScriptWorld.PuzzleKindOf("fx_puzzleburn"));
            Assert.Equal(PuzzleJet.Freeze, ScriptWorld.PuzzleKindOf("FX_PuzzleFreeze"));
            Assert.Equal(PuzzleJet.Manifest, ScriptWorld.PuzzleKindOf("FX_PuzzleManifest"));
            Assert.Equal(0x2da, ParticleSystem.PuzzleSound(PuzzleJet.Burn));
            Assert.Equal(0x2db, ParticleSystem.PuzzleSound(PuzzleJet.Freeze));
            Assert.Equal(0x2dc, ParticleSystem.PuzzleSound(PuzzleJet.Manifest));
            Assert.Equal(SpellRules.Fire, ScriptWorld.ElementOf("FireDamageNA"));
            Assert.Equal(SpellRules.Water, ScriptWorld.ElementOf("WaterDamage"));
            Assert.Equal(SpellRules.Earth, ScriptWorld.ElementOf("EarthDamage"));
            Assert.Equal(SpellRules.Air, ScriptWorld.ElementOf("AirDamage"));
            Assert.Equal(SpellRules.Spirit, ScriptWorld.ElementOf("SpiritDamage"));
            Assert.Equal(16, ScriptWorld.StrtolAuto("0x10"));
            Assert.Equal(8, ScriptWorld.StrtolAuto("010"));
            Assert.Equal(-25, ScriptWorld.StrtolAuto("-25abc"));
        }

        [GameDataFact]
        public void TempleJetsSpawnAtRectCentreWithSound()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "stemptop");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "stemptop", null));
            ScriptWorld scripts = new ScriptWorld(play);
            string[] commands = { "FX_PuzzleFreeze pA_JET_1", "FX_PuzzleManifest pC_JET_1", "FX_PuzzleBurn pD_JET_1" };
            PuzzleJet[] kinds = { PuzzleJet.Freeze, PuzzleJet.Manifest, PuzzleJet.Burn };
            for (int i = 0; i < commands.Length; i++) {
                play.Combat.Particles.PuzzleEmitters.Clear(); play.Sounds.Clear();
                scripts.Engine.ExecuteNow(commands[i]);
                PointRecord r = play.FindPoint(commands[i].Split(' ')[1]);
                var e = Assert.Single(play.Combat.Particles.PuzzleEmitters);
                Assert.Equal(kinds[i], e.Kind);
                Assert.Equal(r.X + (r.W >> 1), e.X); Assert.Equal(r.Y + (r.H >> 1), e.Y);
                Assert.Equal(Soulbringer.World.TerrainHeight.HeightAt(level.Map, null, r.X, r.Y) + 250, e.Height);
                Assert.Equal(r.Angle, e.Angle);
                Assert.Equal(ParticleSystem.PuzzleSound(kinds[i]), Assert.Single(play.Sounds).Index);
            }
            play.Combat.Particles.PuzzleEmitters.Clear(); play.Sounds.Clear();
            scripts.Engine.ExecuteNow("FX_PuzzleBurn P");     // a person is not a rect: nothing
            scripts.Engine.ExecuteNow("FX_PuzzleBurn nowhere");
            Assert.Empty(play.Combat.Particles.PuzzleEmitters); Assert.Empty(play.Sounds);
        }

        // map_get_height_at_b (0x5d9678) ignores raised features: a trap jet whose rect corner lies on a wall
        // (stemptop's trap C, by the scroll of shielding) stays at floor height instead of floating on the wall top.
        [GameDataFact]
        public void TempleJetsIgnoreWallFeatures()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "stemptop");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "stemptop", null));
            ScriptWorld scripts = new ScriptWorld(play);
            int onWall = 0;
            var wall = new System.Collections.Generic.List<string>();
            foreach (char t in "ABCDEF")
                for (int n = 1; n <= 8; n++)
                {
                    string name = "p" + t + "_JET_" + n;
                    PointRecord r = play.FindPoint(name);
                    if (r == null) continue;
                    play.Combat.Particles.PuzzleEmitters.Clear();
                    scripts.Engine.ExecuteNow("FX_PuzzleManifest " + name);
                    var e = Assert.Single(play.Combat.Particles.PuzzleEmitters);
                    int bare = Soulbringer.World.TerrainHeight.HeightAt(level.Map, null, r.X, r.Y);
                    Assert.Equal(bare + 250, e.Height);
                    if ((int)play.Ground.GroundHeight(r.X, r.Y) != bare) { onWall++; wall.Add(name + " " + bare + "/" + (int)play.Ground.GroundHeight(r.X, r.Y)); }
                }
            System.Console.WriteLine("JETS_ON_WALL " + string.Join(", ", wall));
            Assert.True(onWall > 0);
            // Playtest 2026-10-27 ("one green trap up in the air above the wall, where the scroll of shielding is"):
            // trap C's east jets (corner on the 1040 wall top) burn at the same height as its west jets on the floor.
            int[] heights = new int[4];
            for (int n = 1; n <= 4; n++)
            {
                play.Combat.Particles.PuzzleEmitters.Clear();
                scripts.Engine.ExecuteNow("FX_PuzzleManifest pC_JET_" + n);
                heights[n - 1] = (int)Assert.Single(play.Combat.Particles.PuzzleEmitters).Height;
            }
            Assert.Equal(heights[0], heights[1]);
            Assert.Equal(heights[0], heights[3]);
            Assert.True(heights[1] < (int)play.Ground.GroundHeight(19200, 15488));
        }

        // Playtest 2026-10-27 ("get stuck on traps as the hurt animation loops"): standing in trap C's fire area,
        // stemptop's TrapTests (every 0.1 s) burns the hero (EarthDamage P 135 with the four FX_PuzzleManifest jets)
        // while he keeps walking: the original's hit call (ai 0x10006e50) plays no clip on the hero.
        [GameDataFact]
        public void HeroWalksOutOfTheTempleTrapWhileItBurns()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession play = PlaySession.Start(fs, LevelLoader.Load(fs, "stemptop"), LevelObjects.Load(fs, "stemptop", null));
            ScriptWorld scripts = new ScriptWorld(play);
            scripts.EnterLevel();
            for (int i = 0; i < 30; i++)
                play.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Fighter hero = play.Combat.Hero;
            hero.Hp = hero.HpMax = play.World.HpMax = play.World.Hp = 100000;
            // the scroll of shielding lying in TRAP_C_TRIG keeps the trap quiet (!OBJINAREA-mscroll_shield-TRAP_C_TRIG):
            // taking it arms the trap
            Soulbringer.Items.Item scroll = null;
            foreach (Soulbringer.Items.Item it in play.LevelItems())
                if (it.Def.Name == "mscroll_shield" && it.X > 18176 && it.X < 19712 && it.Y > 16384 && it.Y < 17920)
                    scroll = it;
            Assert.NotNull(scroll);
            Soulbringer.Interaction.ItemActions.PickUp(play, scroll, false);
            Assert.True(play.World.Player.Has("mscroll_shield"));
            play.Teleport(18944, 15616, 0);
            float x0 = play.Hero.X, y0 = play.Hero.Y;
            int burnt = 0;
            float moved = 0;
            for (int i = 0; i < 160; i++)
            {
                int hp = hero.Hp;
                play.Tick(new Soulbringer.Actors.MoveInput { Forward = i >= 100 ? 1 : 0 }, new Soulbringer.Camera.CameraInput());
                if (hero.Hp < hp) burnt++;
                Assert.False(hero.Reacting);
                Assert.False(scripts.InputLocked());
                float dx = play.Hero.X - x0, dy = play.Hero.Y - y0;
                moved = (float)System.Math.Sqrt(dx * dx + dy * dy);
            }
            Assert.True(burnt >= 2, "TrapTests burnt the hero " + burnt + " times");
            Assert.True(moved > 300, "hero walked " + moved);
        }

        [GameDataFact]
        public void ElementalDamageUsesAffinityRingAndBypass()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "barrowin");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "barrowin", null));
            ScriptWorld scripts = new ScriptWorld(play);
            Fighter hero = play.Combat.Hero;
            foreach (string e in new[] { "Fire", "Earth", "Water", "Air", "Spirit" }) {
                hero.Hp = hero.HpMax = 1000;
                play.Combat.SpiderEffects.Clear();
                scripts.Engine.ExecuteNow(e + "DamageNA P 50");
                Assert.Equal(950, hero.Hp);                    // NA: exactly -amount
                Assert.Equal(32, play.Combat.SpiderEffects.Count);
                Assert.False(play.Combat.BypassArmour);
                hero.Hp = 1000;
                scripts.Engine.ExecuteNow(e + "Damage P 50");
                Assert.InRange(hero.Hp, 1000 - 200, 1000 + 200); // affinity ramp: +-3 * amount * 0.25 + jitter
                Assert.Equal(64, play.Combat.SpiderEffects.Count);
            }
            hero.Hp = 0;
            play.Combat.SpiderEffects.Clear();
            scripts.Engine.ExecuteNow("FireDamage P 50");
            Assert.Empty(play.Combat.SpiderEffects);           // hp 0: nothing
            scripts.Engine.ExecuteNow("FireDamage nobody 50");
            Assert.Empty(play.Combat.SpiderEffects);
        }

        [GameDataFact]
        public void ObjInAreaFindsDroppedItemsOfTheLevel()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "stemptop");
            LevelObjects objects = LevelObjects.Load(fs, "stemptop", null);
            PlaySession play = PlaySession.Start(fs, level, objects);
            ScriptWorld scripts = new ScriptWorld(play);
            AreaRecord area = objects.Areas.Find(a => a.Name == "TRAP_A_CTRL");
            Assert.NotNull(area);
            play.World.MapItems.RemoveAll(it => it.Def != null && it.Def.Name == "mace");
            bool known;
            Assert.False(scripts.Query("OBJINAREA-mace-TRAP_A_CTRL", out known)); Assert.True(known);
            var mace = Soulbringer.Items.Item.Create(play.Items.Find("mace"), "", 1);
            int x = (area.Rects[0][0] + area.Rects[0][2]) / 2, y = (area.Rects[0][1] + area.Rects[0][3]) / 2;
            Assert.True(area.Contains(x, y));
            mace.X = x; mace.Y = y; mace.Level = "elsewhere";
            play.World.MapItems.Add(mace);
            Assert.False(scripts.Query("OBJINAREA-mace-TRAP_A_CTRL", out known));   // another level's item
            mace.Level = level.Directory;
            Assert.True(scripts.Query("OBJINAREA-mace-TRAP_A_CTRL", out known));
            Assert.False(scripts.Query("OBJINAREA-mace-TRAP_B_CTRL", out known));
            Assert.False(scripts.Query("OBJINAREA-nosuchtemplate-TRAP_A_CTRL", out known));
            Assert.False(scripts.Query("OBJINAREA-mace-NO_SUCH_AREA", out known));
        }
    }
}
namespace Soulbringer.Tests
{
    public class LockDoorFxTests
    {
        class Ground : Soulbringer.World.IGroundHeight { public float GroundHeight(float x, float y) { return 0; } }

        [Xunit.Fact]
        public void SparksGatherFromSphereAndDieAtCentre()
        {
            var fx = new Soulbringer.Fx.ParticleSystem();
            fx.LockDoor(1000, 1000, 200);
            fx.Update(1, new Ground());
            Xunit.Assert.Equal(5, fx.Particles.Count);
            foreach (var p in fx.Particles) {
                double d = System.Math.Sqrt((p.X - 1000) * (p.X - 1000) + (p.Y - 1000) * (p.Y - 1000) + (p.Height - 200) * (p.Height - 200));
                Xunit.Assert.InRange(d, 99, 101);
                Xunit.Assert.InRange(p.Size, 15, 39);
            }
            for (int i = 0; i < 34; i++) fx.Update(1, new Ground());
            Xunit.Assert.Empty(fx.LockDoorEmitters);
            for (int i = 0; i < 400; i++) fx.Update(1, new Ground());
            Xunit.Assert.DoesNotContain(fx.Particles, p => p.Definition == Soulbringer.Fx.ParticleSystem.LockDoorSpark);
        }

        [Xunit.Fact]
        public void LockDoorEmitterSurvivesEmstartRoundTrip()
        {
            var fx = new Soulbringer.Fx.ParticleSystem();
            fx.LockDoor(1000, 2000, 300);
            fx.Update(1, new Ground());
            var saved = fx.ExportSaved();
            byte[] b = Xunit.Assert.Single(saved).Raw;
            Xunit.Assert.Equal(2, b[0x1c]); Xunit.Assert.Equal(0xff, b[0x1d]);
            Xunit.Assert.Equal(0x02, Soulbringer.Formats.Save.SaveBytes.GetInt(b, 0x28));
            Xunit.Assert.Equal(0x12, Soulbringer.Formats.Save.SaveBytes.GetInt(b, 0x2c));
            Xunit.Assert.Equal(0x33, Soulbringer.Formats.Save.SaveBytes.GetInt(b, 0x30));
            Xunit.Assert.Equal(100, Soulbringer.Formats.Save.SaveBytes.GetFloat(b, 0xc));
            Xunit.Assert.Equal(32, Soulbringer.Formats.Save.SaveBytes.GetFloat(b, 0x18));
            Xunit.Assert.Equal(5, Soulbringer.Formats.Save.SaveBytes.GetFloat(b, 0x20));
            Xunit.Assert.True(Soulbringer.Fx.FxEmitterSave.Handled(b));
            var back = new Soulbringer.Fx.ParticleSystem();
            back.ImportSaved(saved, null, null);
            var e = Xunit.Assert.Single(back.LockDoorEmitters);
            Xunit.Assert.Equal(32, e.Remaining); Xunit.Assert.Equal(1000, e.X); Xunit.Assert.Equal(300, e.Height);
            Xunit.Assert.Equal(b, Xunit.Assert.Single(back.ExportSaved()).Raw);
            for (int i = 0; i < 34; i++) back.Update(1, new Ground());
            Xunit.Assert.Empty(back.LockDoorEmitters);
        }
    }
}
