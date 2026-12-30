// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The scripts' story effects and small creatures (docs/mechanics/script-fx.md).
    public class ScriptFxTests
    {
        class Ground : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 100; }
        }

        static void Run(ParticleSystem fx, int ticks)
        {
            for (int i = 0; i < ticks; i++) fx.Update(1, new Ground());
        }

        static int Count(ParticleSystem fx, ParticleDefinition d)
        {
            int n = 0;
            foreach (FxParticle p in fx.Particles) if (p.Definition == d) n++;
            return n;
        }

        // 0x519f6c / 0x51a520: ten spirits (timer 10, rate 1) rise from the source's ground, steer to target ground + 50
        // with the element trail of their kind, and die after 132 ticks.
        [Fact]
        public void SpiritsRiseSteerTrailAndExpire()
        {
            ParticleSystem fx = new ParticleSystem();
            var e = fx.Spirit(1000, 1000, 3000, 1000, 3, new Ground());
            Assert.Equal(1, e.Rate); Assert.Equal(10, e.Remaining); Assert.Equal(100, e.Height);
            fx.Update(1, new Ground());
            FxParticle s = Assert.Single(fx.Particles);
            Assert.Same(ParticleSystem.SpiritOrb, s.Definition);
            Assert.InRange(s.Vz, 32, 63); Assert.Equal(0, s.Vx);
            Assert.Equal(new Vec3(3000, 1000, 150), s.Destination);
            Assert.Equal(2, s.Variant);    // kind 3 -> the Spirit trail
            Assert.Equal(132, s.Countdown);
            Assert.Equal(68, s.Definition.Page); Assert.Equal(224, s.Definition.U); Assert.Equal(192, s.Definition.V);
            Assert.Equal(50, s.Size);
            Run(fx, 10);
            Assert.Empty(fx.ScriptEmitters);
            // the emission comes before the timer test (0x4f3d40): timer 10 gives 11 spirits
            Assert.Equal(11, Count(fx, ParticleSystem.SpiritOrb));
            Assert.True(fx.Particles.Count > 10);   // trails
            Run(fx, 60);
            foreach (FxParticle p in fx.Particles)
                if (p.Definition == ParticleSystem.SpiritOrb) Assert.InRange(p.X, 2500, 3500);
            Run(fx, 80);
            Assert.Equal(0, Count(fx, ParticleSystem.SpiritOrb));
            Assert.Equal(new[] { 4, 0, 1, 2, 3 }, ParticleSystem.SpiritElement);
        }

        // 0x523984 / 0x524130: a permanent box emitter (centre +/- 128, ground + 25 .. + 1025), rate 1; sparks of five
        // colours, size 40..69, gravity -2, ground kill.
        [Fact]
        public void WellOfSoulsIsPermanentBoxOfFallingSparks()
        {
            ParticleSystem fx = new ParticleSystem();
            var e = fx.WellOfSouls(5000.5, 6000.5, 100);
            Assert.True(e.Permanent);
            Assert.Equal(4872, e.X); Assert.Equal(5128, e.EndX); Assert.Equal(125, e.Height); Assert.Equal(1125, e.EndHeight);
            fx.Update(1, new Ground());
            FxParticle p = Assert.Single(fx.Particles);
            Assert.InRange(p.X, 4872, 5127); Assert.InRange(p.Y, 5872, 6127); Assert.InRange(p.Height, 125, 1124);
            Assert.InRange(p.Size, 40, 69); Assert.InRange(p.Vz, 32, 95); Assert.InRange(p.Vx, -2, 2);
            Assert.Contains(p.Definition, ParticleSystem.WellSpark);
            Assert.Equal(-2, p.Definition.Gravity); Assert.True(p.Definition.GroundKill);
            Assert.True(p.Definition.PingPong); Assert.Equal(0.4f, p.Definition.FrameRate);
            Run(fx, 2000);
            Assert.Single(fx.ScriptEmitters);
            Assert.InRange(fx.Particles.Count, 50, 200);   // each falls back within ~32..100 ticks
            int[] v = { 48, 32, 64, 0, 16 };
            for (int i = 0; i < 5; i++) Assert.Equal(v[i], ParticleSystem.WellSpark[i].V);
        }

        // 0x5246a0: eleven points from the spark to 3000 above, a sprite every 60 units, one variant table per bolt,
        // countdown 5.
        [Fact]
        public void SwordBoltRunsFromSparkToSkyAndFades()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.SwordBolt(new Vec3(1000, 2000, 300));
            Assert.InRange(fx.Particles.Count, 50, 200);
            FxParticle first = fx.Particles[0];
            Assert.Equal(1000, first.X); Assert.Equal(2000, first.Y); Assert.Equal(300, first.Height);
            float top = 0;
            int page = first.Definition.Page;
            foreach (FxParticle p in fx.Particles) {
                Assert.Equal(page, p.Definition.Page);
                Assert.Equal(5, p.Countdown); Assert.Equal(40, p.Size); Assert.True(p.Definition.Oriented);
                top = Math.Max(top, p.Height);
            }
            Assert.InRange(top, 3200, 3301);
            Run(fx, 6);
            Assert.NotEmpty(fx.Particles);     // skipped first update, then 5 .. 0
            Run(fx, 1);
            Assert.Empty(fx.Particles);
            Assert.Null(fx.SwordBolts(null));
        }

        // 0x560ec8 / 0x4f3600 / 0x4f6c40: motes on a 1024 ring below ground + 300 home onto the centre and leave trails.
        [Fact]
        public void TeleportRingGathersOnTheCentre()
        {
            ParticleSystem fx = new ParticleSystem();
            var e = fx.Teleport(4000, 4000, new Ground());
            Assert.Equal(1024, e.Radius); Assert.Equal(80, e.Remaining); Assert.Equal(400, e.Height);
            fx.Update(1, new Ground());
            FxParticle m = Assert.Single(fx.Particles);
            double d0 = Math.Sqrt((m.X - 4000.0) * (m.X - 4000.0) + (m.Y - 4000.0) * (m.Y - 4000.0));
            Assert.InRange(d0, 1020, 1028);
            Assert.InRange(m.Height, 100, 400); Assert.InRange(m.Size, 25, 34);
            Assert.Equal(300, m.Countdown);
            Run(fx, 40);
            double d1 = Math.Sqrt((m.X - 4000.0) * (m.X - 4000.0) + (m.Y - 4000.0) * (m.Y - 4000.0));
            Assert.True(d1 < d0 - 200);
            Assert.Contains(fx.Particles, p => Array.IndexOf(ParticleSystem.TeleportTrail, p.Definition) >= 0 && p.Size == 10);
            Run(fx, 400);
            Assert.Empty(fx.Particles);
        }

        // FX_HexStone: one pulse per grid point; level +/- 8 per tick between -127 and 127; after 330 ticks it fades.
        [Fact]
        public void HexStonePulsesThenFades()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.HexStone(512, 768, 512, 256);
            Assert.Equal(6, fx.HexStonePulses.Count);
            Assert.Equal(512, fx.HexStonePulses[0].X); Assert.Equal(768, fx.HexStonePulses[0].Y);
            Run(fx, 16);    // the first update is skipped (+0x35)
            Assert.Equal(120, fx.HexStonePulses[0].Level);
            Run(fx, 1);
            Assert.Equal(127, fx.HexStonePulses[0].Level); Assert.Equal(-8, fx.HexStonePulses[0].Rate);
            Assert.Equal(127, ParticleSystem.PulseShade(100, 127));
            Assert.Equal(-127, ParticleSystem.PulseShade(-100, -127));
            Assert.Equal(-27, ParticleSystem.PulseShade(100, -127));
            int t = 17;
            while (!fx.HexStonePulses[0].Fading && t < 1000) { fx.Update(1, new Ground()); t++; }
            Assert.InRange(t, 331, 400);      // the timer of 330 runs out, then the next peak at 127 starts the fade
            Assert.Equal(-2, fx.HexStonePulses[0].Rate);
            Run(fx, 64);
            Assert.Empty(fx.HexStonePulses);
        }

        // 0x520530 / 0x520b70: beetles fall from 2000..2500 above, land in a 35-unit ground box and wander.
        [Fact]
        public void RainBeetlesFallLandAndWander()
        {
            ParticleSystem fx = new ParticleSystem();
            var e = fx.RainBeetles(5000, 5000, new Ground());
            Assert.Equal(0.1f, e.Rate); Assert.Equal(330, e.Remaining);
            Assert.Equal(2100, e.Height); Assert.Equal(2600, e.EndHeight);
            Run(fx, 100);
            Assert.NotEmpty(fx.Particles);
            Run(fx, 100);
            FxParticle b = fx.Particles.Find(p => p.Definition == ParticleSystem.BeetleLanded);
            Assert.NotNull(b);
            Assert.Equal(100, b.Height);
            Assert.Equal(35, b.HomeX - b.X, 3); Assert.Equal(35, b.HomeY - b.Y, 3);
            Assert.NotNull(b.Corners);
            Assert.True(ParticleSystem.BeetleLanded.Keyed);
            fx.BeetleSquash(b, new Ground());
            Assert.Equal(45, b.HomeX - b.X, 3); Assert.Equal(330, b.Countdown);
        }

        [Fact]
        public void BombBurstThrowsThirtyTwoSparks()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.BombBurst(1000.5, 2000.5, 116);
            Assert.Equal(32, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.InRange(p.X, 968, 1033); Assert.InRange(p.Y, 1968, 2033); Assert.InRange(p.Height, 100, 132);
                Assert.InRange(p.Vz, 0, 30); Assert.InRange(p.Size, 20, 49);
            }
            Run(fx, 34);
            Assert.Empty(fx.Particles);
        }

        // PlaceBeehive: the leader and 255 bees at the hive; velocities stay within +/- 50.
        [Fact]
        public void BeehiveSwarmsAroundTheHive()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.PlayerPosition = new Vec3(90000, 90000, 0);
            fx.MapWidth = fx.MapHeight = 200;
            fx.Beehive(5000, 5000, 400);
            Assert.Equal(256, fx.Particles.Count);
            Assert.Equal(1, Count(fx, ParticleSystem.HiveLeader));
            Run(fx, 200);
            Assert.Equal(256, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.InRange(p.Vx, -50, 50); Assert.InRange(p.Vy, -50, 50); Assert.InRange(p.Vz, -50, 50);
            }
            Assert.NotEmpty(fx.Sounds);
            Assert.Equal(ParticleSystem.HiveSound, fx.Sounds[0].Name);
            fx.Sounds.Clear();
            FxParticle bee = fx.Particles.Find(p => p.Definition == ParticleSystem.HiveBee);
            fx.Particles.Remove(bee);
            fx.BeeDied(bee);
            Assert.Equal(257, fx.Particles.Count);   // the falling copy and the new bee at the hive
        }

        // PlaceFFlys / PlaceBFlys: 8 fireflies or 6 butterflies wander in the 512 box around their spawn point.
        [Fact]
        public void FliesStayInTheirBoxAboveTheGround()
        {
            ParticleSystem fx = new ParticleSystem();
            fx.Flies(10000, 10000, false, new Ground());
            Assert.Equal(8, fx.Particles.Count);
            fx.Flies(20000, 20000, true, new Ground());
            Assert.Equal(14, fx.Particles.Count);
            Run(fx, 500);
            Assert.Equal(14, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.InRange(p.X, p.HomeX - 512, p.HomeX + 512);
                Assert.InRange(p.Y, p.HomeY - 512, p.HomeY + 512);
                Assert.InRange(p.FramePos, 0, 7);
            }
            Assert.Equal(64, ParticleSystem.Butterfly[0].V); Assert.Equal(112, ParticleSystem.Firefly[0].V);
        }

        // PlaceFrog: sits at ground + 20; with the hero near it hops and lands back.
        [Fact]
        public void FrogHopsNearTheHeroAndSitsAgain()
        {
            ParticleSystem fx = new ParticleSystem();
            FxParticle f = fx.Frog(3000, 3000, new Ground());
            Assert.Equal(120, f.Height); Assert.Same(ParticleSystem.FrogSitting, f.Definition);
            fx.PlayerPosition = new Vec3(90000, 90000, 0);
            Run(fx, 2);
            fx.PlayerPosition = new Vec3(3000, 3000, 0);
            fx.Update(1, new Ground());
            Assert.Same(ParticleSystem.FrogHopping, f.Definition);
            Assert.InRange(f.Vz, 0, 24); Assert.Equal(40, f.Size);
            Run(fx, 30);
            Assert.Single(fx.Particles);
            Assert.True(f.Definition == ParticleSystem.FrogSitting || f.Height >= 120);
        }

        [Fact]
        public void OrbsDustFountainCircFireAndMinerSparks()
        {
            ParticleSystem fx = new ParticleSystem();
            var smelly = fx.Orb(false, 1000, 1000, new Ground());
            Assert.Equal(2, smelly.Rate); Assert.Equal(180, smelly.Remaining); Assert.Equal(101, smelly.Height);
            var pretty = fx.Orb(true, 1000, 1000, new Ground());
            Assert.Equal(1, pretty.Rate);
            fx.Update(1, new Ground());
            Assert.Equal(2, Count(fx, ParticleSystem.SmellySpark));
            Run(fx, 2);
            Assert.Contains(fx.Particles, p => Array.IndexOf(ParticleSystem.PrettyTrail, p.Definition) >= 0);

            fx = new ParticleSystem();
            var w = fx.WaterFountain(100, 200, 500);
            Assert.True(w.Permanent);
            Run(fx, 200);
            Assert.Contains(fx.Particles, p => p.Definition == ParticleSystem.FountainDrop);
            Assert.Contains(fx.Particles, p => p.Definition == ParticleSystem.FountainSplash);

            fx = new ParticleSystem();
            fx.CircFire(2000, 2000, 300, new Ground());
            Run(fx, 2);     // timer 1: emits on two updates
            Assert.Empty(fx.ScriptEmitters);
            Assert.Equal(2000, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                double d = Math.Sqrt((p.X - 2000.0) * (p.X - 2000.0) + (p.Y - 2000.0) * (p.Y - 2000.0));
                Assert.InRange(d, 298, 302);
            }

            fx = new ParticleSystem();
            var m = fx.MinerSparksAt(500, 500, 150, ParticleSystem.SlaverRate);
            Assert.Equal(165, m.Remaining);
            fx.Update(1, new Ground());
            Assert.Equal(2, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.InRange(p.X, 484, 515); Assert.InRange(p.Height, 134, 165); Assert.InRange(p.Size, 5, 14);
            }
            Assert.Equal(0.5f, ParticleSystem.MinerSpark.Gravity);
            Assert.Equal(0.1f, ParticleSystem.DustRate);
        }

        // The pool counts the script emitters (100 slots shared with the other emitters).
        [Fact]
        public void ScriptEmittersShareTheEmitterPool()
        {
            ParticleSystem fx = new ParticleSystem();
            int made = 0;
            for (int i = 0; i < 150; i++) if (fx.WaterFountain(0, 0, 0) != null) made++;
            Assert.Equal(ParticleSystem.EmitterLimit, made);
        }

        // ---- the commands on real levels ----

        static PlaySession Session(string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var l = LevelLoader.Load(fs, level);
            return PlaySession.Start(fs, l, LevelObjects.Load(fs, level, null));
        }

        [GameDataFact]
        public void StoryEffectCommandsStartTheirEffects()
        {
            PlaySession play = Session("wsoul");
            ScriptWorld scripts = new ScriptWorld(play);
            ParticleSystem fx = play.Combat.Particles;
            fx.ScriptEmitters.Clear(); play.Sounds.Clear();
            scripts.Engine.ExecuteNow("FX_WellOfSouls pWELL");
            var well = Assert.Single(fx.ScriptEmitters);
            Assert.Equal(ScriptEmitterKind.WellOfSouls, well.Kind);
            PointRecord r = play.FindPoint("pWELL");
            Assert.Equal((int)(r.X + r.W * 0.5 - 128), well.X);
            Assert.Equal(ParticleSystem.WellSound, Assert.Single(play.Sounds).Index);

            fx.ScriptEmitters.Clear(); play.Sounds.Clear();
            scripts.Engine.ExecuteNow("FX_UpgradeSword");
            Assert.Equal(ScriptEmitterKind.SwordBolt, Assert.Single(fx.ScriptEmitters).Kind);
            Assert.Same(play.Combat.Hero, fx.ScriptEmitters[0].Owner);

            fx.ScriptEmitters.Clear();
            scripts.Engine.ExecuteNow("FX_Teleport P");
            Assert.Equal(ScriptEmitterKind.Teleport, Assert.Single(fx.ScriptEmitters).Kind);

            fx.ScriptEmitters.Clear(); play.Sounds.Clear();
            scripts.Engine.ExecuteNow(ScriptWorld.SkornCommand + " P");
            Assert.Equal(5, fx.ScriptEmitters.Count);
            for (int k = 0; k < 5; k++) Assert.Equal(k, fx.ScriptEmitters[k].Variant);
            Assert.Equal(5, play.Sounds.Count);

            fx.ScriptEmitters.Clear();
            scripts.Engine.ExecuteNow("FX_RevSpiritToPosid P pWELL 2");
            var s = Assert.Single(fx.ScriptEmitters);
            Assert.Equal((int)(r.X + r.W * 0.5), s.TargetX);

            fx.ScriptEmitters.Clear();
            scripts.Engine.ExecuteNow("FX_RevSpiritToPerson NOBODY P 2");
            scripts.Engine.ExecuteNow("FX_Teleport NOBODY");
            Assert.Empty(fx.ScriptEmitters);

            fx.ScriptEmitters.Clear();
            scripts.Engine.ExecuteNow("FX_RainBeetles");
            scripts.Engine.ExecuteNow("FX_SmellyOrb");
            scripts.Engine.ExecuteNow("FX_PrettyOrb");
            scripts.Engine.ExecuteNow("FX_CircEffect 2000 2000 300");
            scripts.Engine.ExecuteNow("FX_WaterFountain 2000 2000 500");
            Assert.Equal(5, fx.ScriptEmitters.Count);

            fx.HexStonePulses.Clear();
            scripts.Engine.ExecuteNow("FX_HexStone pWELL");
            Assert.NotEmpty(fx.HexStonePulses);
        }

        [GameDataFact]
        public void FaunaCommandsPlaceTheirCreatures()
        {
            PlaySession play = Session("tortoise");
            ScriptWorld scripts = new ScriptWorld(play);
            ParticleSystem fx = play.Combat.Particles;
            fx.Particles.Clear();
            scripts.Engine.ExecuteNow("PlaceFrog pFrog1");
            FxParticle f = Assert.Single(fx.Particles);
            PointRecord r = play.FindPoint("pFrog1");
            Assert.Equal((float)(r.X + r.W * 0.5), f.X);
            Assert.Equal(play.Ground.GroundHeight((int)f.X, (int)f.Y) + 20, f.Height, 0);
            fx.Particles.Clear();
            scripts.Engine.ExecuteNow("PlaceBFlys 30250 21850");
            Assert.Equal(6, fx.Particles.Count);
            fx.Particles.Clear();
            scripts.Engine.ExecuteNow("PlaceFFlys 16611 8231");
            Assert.Equal(8, fx.Particles.Count);
            fx.Particles.Clear();
            scripts.Engine.ExecuteNow("PlaceBeehive pFrog1 300");
            Assert.Equal(256, fx.Particles.Count);
            Assert.Equal(play.Ground.GroundHeight((int)fx.HivePoint.X, (int)fx.HivePoint.Y) + 300, fx.HivePoint.Z, 0);
        }

        // FX_BombExplodes: every living person within 256 of the rect centre takes the Fire burst of 50.
        [GameDataFact]
        public void BombHurtsPersonsInRange()
        {
            PlaySession play = Session("eriv");
            play.Combat.Npcs.Clear();
            Fighter near = play.Combat.Spawn("NEAR", play.Combat.FindProfile("Mbrigand_Wuss"), 5100, 5000, 0);
            Fighter far = play.Combat.Spawn("FAR", play.Combat.FindProfile("Mbrigand_Wuss"), 5400, 5000, 0);
            play.Combat.Hero.Mover.X = 20000; play.Combat.Hero.Mover.Y = 20000;
            int nearHp = near.Hp, farHp = far.Hp;
            play.Combat.BombExplodes(5000.5, 5000.5);
            Assert.True(near.Hp < nearHp, "hp " + near.Hp + " was " + nearHp + " at " + near.Mover.X);
            Assert.Equal(farHp, far.Hp);
            Assert.Equal(32, play.Combat.Particles.Particles.FindAll(p => p.Definition == ParticleSystem.BombSpark).Count);
        }
    }
}
