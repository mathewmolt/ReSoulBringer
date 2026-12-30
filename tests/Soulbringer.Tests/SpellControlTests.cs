// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
namespace Soulbringer.Tests
{
    // Pax 0x13b, Fools Gold 0x11a, Secumind 0x134, Scorch 0x125, Insects 0x12e, and the review fixes to
    // Magma's fireball explosion and the Gas spark's final-step hit.
    public class SpellControlTests
    {
        static PlaySession Session(bool scripts = false)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); if (!scripts) { s.Collision = null; s.Ground = null; }
            s.Hero.X = s.Hero.Y = 2000;
            s.World.Mana = 10000; s.World.Player.Stats.Base[4] = 100;
            if (scripts) new ScriptWorld(s);
            return s;
        }

        static byte[] Image() { return GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe"); }

        static byte[] At(byte[] image, uint address, int n)
        {
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders) {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    byte[] b = new byte[n];
                    Array.Copy(image, (int)(section.PointerToRawData + rva - section.VirtualAddress), b, 0, n);
                    return b;
                }
            }
            throw new Exception("Address is not in the original initialized image");
        }
        static float F(byte[] image, uint a) { return BitConverter.ToSingle(At(image, a, 4), 0); }
        static double D(byte[] image, uint a) { return BitConverter.ToDouble(At(image, a, 8), 0); }

        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == id) return a;
            return null;
        }

        static Fighter Npc(PlaySession s, string name, float x, float y)
        {
            Fighter f = s.Combat.Spawn(name, new CharacterProfile { Name = name.ToLowerInvariant() }, x, y, 0);
            f.Hp = f.HpMax = 100000; f.Ai = FighterAi.None; f.Good = false;
            return f;
        }

        static bool Allowed(ActionDef a, Fighter f)
        {
            int[] flags = f.Profile.Ints;
            uint mask = flags[7] != 0 ? 0x200u : flags[9] != 0 ? 0x400u : flags[10] != 0 ? 0x800u : 0x100u;
            return (a.Flags & mask) != 0;
        }

        static void Run(PlaySession s, int units)
        {
            for (int i = 0; i < units; i++) s.Combat.Think(0.03f * PlaySession.GameTimeScale); // one FX unit per call
        }

        [GameDataFact]
        public void ConstantsMatchShippedOriginalImage()
        {
            byte[] image = Image();
            // Pax 0x406a40 / 0x5b4b04 / 0x4f42d8
            Assert.Equal(CombatSystem.PaxHeight, F(image, 0x367678c));
            Assert.Equal(CombatSystem.PaxReach, F(image, 0x3692a50));
            Assert.Equal(CombatSystem.PaxReach, F(image, 0x3692a58));
            Assert.Equal(CombatSystem.PaxIntensity, F(image, 0x3692a5c));
            Assert.Equal((double)MhrbSequence.DurationScale, D(image, 0x3687990));
            Assert.Equal(CombatSystem.HitFlashTicks, F(image, 0x3687998));
            Assert.Equal(ParticleSystem.DazeRate, F(image, 0x368799c));
            // Fools Gold 0x5b068c / 0x5b0f74 / 0x5b3530
            Assert.Equal((double)CombatSystem.FoolsGoldRadius, D(image, 0x3692568));
            Assert.Equal((double)CombatSystem.FoolsGoldRingSpeed, D(image, 0x3692528));
            Assert.Equal((double)CombatSystem.FoolsGoldRingSpeed, D(image, 0x3692530));
            Assert.Equal(0.1963287375, D(image, 0x3692520));
            Assert.Equal(5.0, D(image, 0x3692948));
            // Secumind 0x4076f0 / 0x4e49c0
            Assert.Equal(1000.0f, F(image, 0x36768ac));
            Assert.Equal(0.1f, F(image, 0x36768bc));
            Assert.Equal(CombatSystem.SecumindRingAffinity, D(image, 0x3686bd0));
            foreach (uint a in new uint[] { 0x3686bc8, 0x3686c30, 0x3686c40, 0x3686c60, 0x3686c68 })
                Assert.Equal((double)CombatSystem.SecumindRadius, D(image, a));
            Assert.Equal(CombatSystem.SecumindMarkTicks, F(image, 0x3686c3c));
            Assert.Equal(CombatSystem.SecumindMarkTicks, F(image, 0x3686c4c));   // Spirit sparks' timer
            Assert.Equal(CombatSystem.SecumindMarkTicks, F(image, 0x3686c50));
            Assert.Equal(ParticleSystem.DazeRate, F(image, 0x3686c54));
            Assert.Equal(CombatSystem.FlashRamp, F(image, 0x36923b4));          // 0x5afb30 ramp
            Assert.Equal(CombatSystem.FlashSlope, F(image, 0x36923b8));
            Assert.Equal(CombatSystem.FlashRamp, F(image, 0x36923bc));
            Assert.Equal(CombatSystem.FlashSlope, F(image, 0x36923c0));
            Assert.Equal(50.0f, F(image, 0x3686d28));                           // 0x4e6220 z + 50
            // Scorch 0x5afcac / 0x5b18d0 / 0x5757b0
            Assert.Equal(CombatSystem.ScorchGrowTicks, F(image, 0x3692658));
            Assert.Equal(2048.0f, F(image, 0x369240c));
            Assert.Equal(CombatSystem.ScorchBurnTicks, F(image, 0x368e374));
            Assert.Equal(0.4f, F(image, 0x368ec7c));   // burn emitter rate
            // Insects 0x4090b0 / 0x4e42c0
            Assert.Equal(2.0f, F(image, 0x36769fc));
            Assert.Equal(CombatSystem.InsectHostileIntensity, F(image, 0x3686b5c));
            Assert.Equal(0.1, D(image, 0x3686a78));
            Assert.Equal(50.0f, F(image, 0x3686a80));
        }

        [GameDataFact]
        public void NewSpellsAreCastable()
        {
            foreach (int id in new[] { 0x13b, 0x11a, 0x134, 0x125, 0x12e })
                Assert.True(SpellRules.Supported(id), id.ToString("x"));
        }

        [Fact]
        public void MhrbSequenceShape()
        {
            FilterControl outer = Assert.IsType<FilterControl>(MhrbSequence.Build(30));
            Assert.Equal(FilterKind.Timeout, outer.Kind);
            Assert.Equal(30f, outer.Seconds);
            SequenceControl list = Assert.IsType<SequenceControl>(outer.Inner);
            Assert.Equal(2, list.Mode);
            Assert.Equal("MHRb2", Assert.IsType<CaptureControl>(list.Items[0]).Clip);
            Assert.Equal("MHRb3", Assert.IsType<CaptureControl>(list.Items[1]).Clip);
            DelayControl d = Assert.IsType<DelayControl>(list.Items[2]);
            Assert.Equal(2f, d.Base); Assert.Equal(4f, d.Random);
        }

        [Fact]
        public void FoolsGoldSequenceShape()
        {
            FilterControl outer = Assert.IsType<FilterControl>(FoolsGoldSequence.Build(5000, 6000));
            Assert.Equal(90f, outer.Seconds);
            SequenceControl list = Assert.IsType<SequenceControl>(outer.Inner);
            Assert.Equal(0, list.Mode);
            MoveControl walk = Assert.IsType<MoveControl>(list.Items[0]);
            Assert.Equal(5000f, walk.X); Assert.Equal(6000f, walk.Y);
            Assert.Equal("RS1Mi1", Assert.IsType<CaptureControl>(list.Items[1]).Clip);
            Assert.IsType<MoveControl>(list.Items[2]);
        }

        [GameDataFact]
        public void PaxPacifiesAHostileWithTheMhrbSequenceAndSparks()
        {
            PlaySession s = Session(true);
            CombatSystem c = s.Combat;
            Fighter victim = Npc(s, "PAX_VICTIM", 6000, 6000);
            bool allowed = Allowed(Spell(s, 0x13b), victim);
            Fighter hit = c.PaxAt(6020, 6000, 150);
            Assert.Equal(allowed ? victim : null, hit);
            if (!allowed) return;
            FilterControl f = Assert.IsType<FilterControl>(victim.Actor.Override);
            Assert.Equal(30f, f.Seconds);
            Assert.Contains(s.Sounds, r => r.Index == 0x2fd);
            var e = Assert.Single(c.Particles.StatusEmitters);
            Assert.Equal(ParticleSystem.StatusKind.Pax, e.Kind);
            Assert.Equal(660f, e.Remaining); Assert.Equal(0.05f, e.Rate);
            c.Particles.Update(25, null);
            Assert.Contains(c.Particles.Particles, p => p.Definition == ParticleSystem.PaxSpark);
            Assert.Equal(212, ParticleSystem.PaxSpark.U); Assert.Equal(145, ParticleSystem.PaxSpark.V);
            // a second flash only raises the timer
            c.HitFlash(victim, 5);
            Assert.Single(c.Particles.StatusEmitters);
            // the combat brain is suspended while the priority slot runs
            Assert.True(victim.Actor.OverrideActive());
        }

        [GameDataFact]
        public void PaxIgnoresThePlayerFriendsAndFarTargets()
        {
            PlaySession s = Session(true);
            CombatSystem c = s.Combat;
            Assert.Null(c.PaxAt(2000, 2000, 150));                 // the player
            Fighter friend = Npc(s, "PAX_FRIEND", 6000, 6000);
            friend.Good = true;
            Assert.Null(c.PaxAt(6000, 6000, 150));
            Fighter far = Npc(s, "PAX_FAR", 9000, 9000);
            Assert.Null(c.PaxAt(9000 + 60, 9000, 150));            // outside the 50 body radius
            float top = (int)s.Ground.GroundHeight(9000, 9000) + 250;
            Assert.Null(c.PaxAt(9000, 9000, top + 1));             // above the body top (terrain + 250)
            Assert.Null(far.Actor == null ? null : far.Actor.Override);
            Assert.Empty(c.Particles.StatusEmitters);
            Assert.NotNull(c.PaxAt(9000, 9000, top - 1) ?? (Allowed(Spell(s, 0x13b), far) ? null : far));
        }

        [GameDataFact]
        public void FoolsGoldDropsAPileAndARingAndLuresByTheCountKeyedArchetype()
        {
            PlaySession s = Session(true);
            CombatSystem c = s.Combat;
            ActionDef def = Spell(s, 0x11a);
            // Npcs[0] (object 1) is outside the radius; Npcs[1] is the only one inside: count 1 keys object 1.
            Fighter keyed = Npc(s, "FG_KEYED", 30000, 30000);
            Fighter near = Npc(s, "FG_NEAR", 6500, 6000);
            near.Profile.Ints[7] = 1;   // undead: its own mask is never consulted
            c.FoolsGold(6000, 6000);
            var pile = Assert.Single(c.FoolsGoldPiles);
            Assert.Equal(660f, pile.Timer);
            Assert.Equal(32, c.SpiderEffects.Count);
            Assert.All(c.SpiderEffects, r => { Assert.Equal(256f, r.Size); Assert.Equal(241, r.RingU); Assert.Equal(14, r.RingWidth); });
            Assert.Equal(30f, (float)Math.Sqrt(c.SpiderEffects[3].Vx * c.SpiderEffects[3].Vx + c.SpiderEffects[3].Vy * c.SpiderEffects[3].Vy), 3);
            bool lured = near.Actor != null && near.Actor.Override != null;
            Assert.Equal(Allowed(def, keyed), lured);
            Assert.True(keyed.Actor == null || keyed.Actor.Override == null);
            float size = c.SpiderEffects[0].Size;
            c.SpiderEffects[0].Step(1);
            Assert.Equal(size - 5, c.SpiderEffects[0].Size);
            Run(s, 661);
            Assert.Empty(c.FoolsGoldPiles);
        }

        [GameDataFact]
        public void SecumindEmitterBurstsAndEachSchoolHasItsEffect()
        {
            PlaySession s = Session(true);
            CombatSystem c = s.Combat;
            CombatSystem.GroundEmitter e = c.SpawnSecumind(c.Hero, 6000, 6000);
            Assert.Equal(165f, e.Timer); Assert.Equal(0.1f, e.Rate);
            Assert.Equal(5000, e.X0); Assert.Equal(7000, e.Y1);
            ActionDef def = Spell(s, 0x134);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int n = 0; n < 200 && seen.Count < 5; n++) {
                PlaySession t = Session(true);
                CombatSystem tc = t.Combat;
                Fighter v = Npc(t, "SECU_VICTIM", 6000, 6000);
                if (!Allowed(def, v)) return;   // shipped mask refuses humans: nothing to observe
                for (int k = 0; k < n; k++) t.Rand.Next();
                int hp = v.Hp;
                int school = tc.SecumindBurst(tc.Hero, 6100, 6000);
                seen.Add(school);
                switch (school) {
                    case 0: Assert.IsType<FilterControl>(v.Actor.Override); Assert.Contains(t.Sounds, r => r.Index == 0x2ff);
                        Assert.Equal(990f, Assert.Single(tc.Particles.StatusEmitters).Remaining); break;
                    case 1: Assert.Equal(45f, v.UtilityWaitSeconds);
                        CombatSystem.ActorFlash fl = Assert.Single(tc.ActorFlashes);
                        Assert.Same(v, fl.Target); Assert.Equal(990f, fl.Duration); break;
                    case 2: Assert.Equal(45f, v.ScrollFearSeconds); Assert.Contains(t.Sounds, r => r.Index == 0x2fe);
                        ParticleSystem.StatusEmitter se = Assert.Single(tc.Particles.StatusEmitters);
                        Assert.Equal(ParticleSystem.StatusKind.Spirit, se.Kind); Assert.Same(v, se.Owner);
                        Assert.Equal(990f, se.Remaining); Assert.Equal(0.05f, se.Rate);
                        Run(t, 120);
                        Assert.Contains(tc.Particles.Particles, q => q.Definition == ParticleSystem.SpiritSpark); break;
                    case 3: Assert.True(v.Hp != hp); break;
                    case 4: Assert.Equal(45f, Assert.IsType<FilterControl>(v.Actor.Override).Seconds);
                        Assert.Equal(ParticleSystem.StatusKind.Pax, Assert.Single(tc.Particles.StatusEmitters).Kind); break;
                }
            }
            Assert.Equal(5, seen.Count);
        }

        [Fact]
        public void SecumindEarthFlashRampsUpHoldsAndRampsDown()
        {
            Fighter f = new Fighter { Name = "T" };
            var a = new CombatSystem.ActorFlash { Target = f, Duration = 990 };
            Assert.False(CombatSystem.StepActorFlash(a, 10));
            Assert.Equal(20, f.ShadeOffset);              // trunc(10 * 2)
            Assert.False(CombatSystem.StepActorFlash(a, 53.9f));
            Assert.Equal(127, f.ShadeOffset);             // 63.9 * 2 = 127.8
            Assert.False(CombatSystem.StepActorFlash(a, 0.1f));
            Assert.Equal(127, f.ShadeOffset);             // the hold
            Assert.False(CombatSystem.StepActorFlash(a, 900));   // 964: 26 before the end
            Assert.Equal(52, f.ShadeOffset);
            Assert.True(CombatSystem.StepActorFlash(a, 26)); // 990: done, the byte left as it was
            Assert.Equal(52, f.ShadeOffset);
        }

        [Fact]
        public void SecumindSpiritSparkIsPage91AndGrowsLikeTheDaze()
        {
            ParticleDefinition d = ParticleSystem.SpiritSpark;
            Assert.Equal(0x4e6220u, d.Address);
            Assert.Equal(91, d.Page); Assert.Equal(213, d.U); Assert.Equal(192, d.V);
            Assert.Equal(43, d.Width); Assert.Equal(43, d.Height);
            ParticleSystem ps = new ParticleSystem();
            FxParticle p = ps.Spawn(d, 0, 0, 100);
            p.Size = 1; p.OrbitTime = 1;
            float max = 0; int ticks = 0;
            while (ps.Particles.Count > 0 && ticks < 200) { ps.Update(1, null); ticks++; max = Math.Max(max, p.Size); }
            Assert.Equal(50f, max);
            Assert.InRange(ticks, 36, 40);
            // a second burst on the same person raises the timer instead of adding an emitter
            Fighter f = new Fighter { Name = "T" };
            ps.Spirit(f, 500); ps.Spirit(f, 990); ps.Spirit(f, 100);
            Assert.Equal(990f, Assert.Single(ps.StatusEmitters).Remaining);
        }

        [Fact]
        public void SecumindSpiritEmitterSavesAsId22()
        {
            Fighter f = new Fighter { Name = "ER_BRIG_2" };
            ParticleSystem ps = new ParticleSystem();
            ps.Spirit(f, 990);
            SavedFxEmitter e = Assert.Single(ps.ExportSaved());
            Assert.Equal("ER_BRIG_2", e.Owner);
            Assert.True(FxEmitterSave.IsSpirit(e.Raw));
            Assert.False(FxEmitterSave.IsDaze(e.Raw));
            Assert.Equal(FxEmitterSave.RenderPointId, Soulbringer.Formats.Save.SaveBytes.GetInt(e.Raw, 0x2c));
            Assert.Equal(990f, Soulbringer.Formats.Save.SaveBytes.GetFloat(e.Raw, 0x18));
            ParticleSystem back = new ParticleSystem();
            back.ImportSaved(new System.Collections.Generic.List<SavedFxEmitter> { e }, n => n == "ER_BRIG_2" ? f : null, null);
            Assert.Equal(ParticleSystem.StatusKind.Spirit, Assert.Single(back.StatusEmitters).Kind);
        }

        [GameDataFact]
        public void SecumindFireHitsFriendsButOthersSpareThem()
        {
            ActionDef def = Spell(Session(), 0x134);
            for (int n = 0; n < 60; n++) {
                PlaySession t = Session(true);
                Fighter v = Npc(t, "SECU_FRIEND", 6000, 6000);
                v.Good = true;
                if (!Allowed(def, v)) return;
                for (int k = 0; k < n; k++) t.Rand.Next();
                int hp = v.Hp;
                int school = t.Combat.SecumindBurst(t.Combat.Hero, 6000, 6000);
                Assert.Equal(school == 3, v.Hp != hp);
                Assert.True(v.Actor == null || v.Actor.Override == null);
            }
        }

        [GameDataFact]
        public void ScorchSpawnsTwoConvergingRowsThatGrowAndShrink()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.SpawnScorch(c.Hero, 6000, 6000);
            Assert.Equal(16, c.ScorchStrips.Count);
            int cx = 6000 / 256 - 4, cy = 6000 / 256 - 4;
            var first = c.ScorchStrips[0];
            Assert.Equal(cx * 256 + 128, first.X); Assert.Equal(cy * 256, first.Y); Assert.Equal(10f, first.Vy);
            Assert.Equal(0f, first.Top);
            var second = c.ScorchStrips[8];
            Assert.Equal(cx * 256 + 128, second.X); Assert.Equal(cy * 256 + 2048, second.Y); Assert.Equal(-20f, second.Vy);
            Assert.Equal(32f, second.Top);
            Assert.Equal(cx * 256 + 128 + 7 * 256, c.ScorchStrips[7].X);
            c.TickSwarmForTest(1);   // fresh: skipped
            Assert.Equal(cy * 256, first.Y);
            c.TickSwarmForTest(1);
            Assert.Equal(cy * 256 + 10, first.Y);
            Assert.InRange(first.Top, 10, 19);
            for (int i = 0; i < 48; i++) c.TickSwarmForTest(1);
            Assert.InRange(first.Top, 490, 950);
            for (int i = 0; i < 120 && c.ScorchStrips.Count > 0; i++) c.TickSwarmForTest(1);
            Assert.Empty(c.ScorchStrips);
        }

        [GameDataFact]
        public void ScorchStripBurnsAnAllowedBodyOnce()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            Fighter v = Npc(s, "SCORCH_VICTIM", 6000, 6000);
            bool allowed = Allowed(Spell(s, 0x125), v);
            var strip = new CombatSystem.ScorchStrip { Owner = c.Hero, X = 6000, Y = 5990, Vy = 10, Fresh = false };
            c.ScorchStrips.Add(strip);
            int hp = v.Hp;
            c.TickSwarmForTest(1);
            Assert.Equal(allowed, !c.ScorchStrips.Contains(strip));
            if (!allowed) return;
            Assert.NotEqual(hp, v.Hp);
            ObjectEffect q = Assert.Single(c.ObjectEffects);
            Assert.Equal(0, q.Amount); Assert.Equal(1, q.Kind); Assert.Equal(990f, q.Timer);
            Assert.Contains(c.Particles.ReleaseEmitters, e => e.Owner == v && e.Spark == ParticleSystem.SparkBurn && e.Remaining == 990);
            Assert.Contains(s.Sounds, r => r.Index >= 0x304 && r.Index <= 0x307);
            c.Particles.Update(5, null);
            FxParticle spark = c.Particles.Particles.First(p => p.Definition == ParticleSystem.BurnSpark);
            Assert.InRange(spark.Size, 40, 59);
        }

        [GameDataFact]
        public void InsectsSwarmFromTheCasterAndStingWithAir()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            ActionDef cast = Spell(s, 0x12e);
            Assert.True(c.ReleaseSwarmForTest(c.Hero, new SpellCast { Action = cast, X = 9000, Y = 9000 }));
            var emitter = Assert.Single(c.InsectEmitters);
            Assert.Equal(33f, emitter.Remaining); Assert.Equal(2f, emitter.Rate);
            for (int i = 0; i < 40; i++) { c.Particles.Update(1, null); c.TickSwarmForTest(1); }
            Assert.Empty(c.InsectEmitters);
            int count = c.Particles.Particles.Count(p => p.Definition == ParticleSystem.Insect);
            Assert.InRange(count, 60, 66);
            Assert.All(c.Particles.Particles.Where(p => p.Definition == ParticleSystem.Insect),
                p => { Assert.InRange(Math.Abs(p.Vx), 0, 50); Assert.Equal(10f, p.Size); });

            Fighter v = Npc(s, "INSECT_VICTIM", 15000, 15000);
            bool allowed = Allowed(cast, v);
            FxParticle bug = c.Particles.Spawn(ParticleSystem.Insect, 15000, 15000, 100);
            bug.Owner = c.Hero; bug.Destination = new Soulbringer.Maths.Vec3(15000, 15000, 100);
            int hp = v.Hp;
            c.TickSwarmForTest(1);
            Assert.Equal(allowed, !c.Particles.Particles.Contains(bug));
            Assert.Equal(allowed, v.Hp != hp);
            if (allowed) Assert.Contains(c.Particles.Particles, p => p.Definition == ParticleSystem.InsectFall && p.X == 15000);
        }

        [GameDataFact]
        public void ExpiredInsectFallsAndLands()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            FxParticle bug = c.Particles.Spawn(ParticleSystem.Insect, 20000, 20000, 900);
            bug.Owner = c.Hero; bug.Age = 1979.5f;
            c.Particles.Update(1, null);
            Assert.True(bug.Expired);
            c.TickSwarmForTest(1);
            Assert.DoesNotContain(bug, c.Particles.Particles);
            FxParticle fall = c.Particles.Particles.Single(p => p.Definition == ParticleSystem.InsectFall);
            for (int i = 0; i < 60; i++) { c.Particles.Update(1, null); c.TickSwarmForTest(1); }
            Assert.Equal(ParticleSystem.InsectLanded, fall.Definition);
            Assert.Equal(0f, fall.Vz);
        }

        [GameDataFact]
        public void MagmaFireballExplosionUsesItsOwnSize()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            CombatSystem.GroundEmitter e = c.SpawnMagma(c.Hero, 6000, 6000);
            Run(s, 10);
            MagicProjectile ball = c.MagicProjectiles.First(p => p.ActionId == 0x121);
            Assert.Equal(ball.Magnitude, ball.ExplosionSize);
            Assert.InRange(ball.ExplosionSize, 10, 19);
        }

        [GameDataFact]
        public void GasSparkOnItsLastStepStillHits()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            Fighter victim = Npc(s, "GAS_LAST", 6000, 6000);
            bool allowed = (Spell(s, 0x124).Flags & 0x100) != 0;
            FxParticle p = c.Particles.Spawn(ParticleSystem.GasSpark, 6000, 6000, 30);
            p.Owner = c.Hero; p.Size = 20; p.Age = 15.5f;
            c.Particles.Update(1, null);
            Assert.True(p.Expired);
            Assert.Contains(p, c.Particles.Particles);   // the hit pass decides
            c.TickGroundForTest(0);
            Assert.DoesNotContain(p, c.Particles.Particles);
            // a gas entry never damages over time (a = 0; its 10 is in the unused +0x16 channel)
            Assert.All(c.ObjectEffects, q => Assert.Equal(0, q.Amount));
            Assert.True(allowed || c.ObjectEffects.Count == 0);
        }

        [GameDataFact]
        public void SpellsReleaseThroughTheCastPipeline()
        {
            foreach (int id in new[] { 0x13b, 0x11a, 0x134, 0x125, 0x12e }) {
                PlaySession s = Session(true);
                CombatSystem c = s.Combat;
                ActionDef a = Spell(s, id);
                s.World.Flags.Set("f_ATTUNED_" + a.Group28.ToUpperInvariant(), 1);
                Fighter target = Npc(s, "CAST_TARGET", 2600, 2000);
                Assert.True(c.StartSpell(c.Hero, a, target, 0, 0), id.ToString("x"));
                bool released = false;
                for (int i = 0; i < 2400 && !released; i++) {
                    c.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); c.AfterHero();
                    released = c.Hero.Casting == null || c.Hero.Casting.Released;
                }
                Assert.True(released, id.ToString("x"));
                if (id == 0x11a) Assert.Single(c.FoolsGoldPiles);
                if (id == 0x134) Assert.Contains(c.GroundEmitters, e => e.Spell == 0x134);
                if (id == 0x125) Assert.NotEmpty(c.ScorchStrips);
                if (id == 0x12e) Assert.True(c.InsectEmitters.Count > 0 || c.Particles.Particles.Any(p => p.Definition == ParticleSystem.Insect));
            }
        }

        [GameDataFact]
        public void OverriddenNpcDoesNoCombatAndEarthWaitReplacesTheOverride()
        {
            PlaySession s = Session(true);
            CombatSystem c = s.Combat;
            Fighter v = Npc(s, "OVR_NPC", 2300, 2000);
            c.HitFlash(v, 20);
            Assert.True(v.Actor.OverrideActive());
            v.Ai = FighterAi.Attack;
            int queued = v.Queue.Count;
            for (int i = 0; i < 60; i++) c.Think(1f / 60);
            Assert.Null(v.Current); Assert.Null(v.Casting);
            Assert.Equal(queued, v.Queue.Count);
            c.IdleWait(v, 45);
            Assert.False(v.Actor.OverrideActive());
            Assert.Equal(45f, v.UtilityWaitSeconds);
        }
    }
}
