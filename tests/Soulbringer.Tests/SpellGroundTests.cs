// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
namespace Soulbringer.Tests
{
    // Magma 0x123, Gas 0x102 and the Haunting/Stone/Magma/Gas glyph payloads.
    public class SpellGroundTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.World.Mana = 10000; s.World.Player.Stats.Base[4] = 100;
            return s;
        }

        static float OriginalFloat(byte[] image, uint address)
        {
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders) {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    return BitConverter.ToSingle(image, (int)(section.PointerToRawData + rva - section.VirtualAddress));
                }
            }
            throw new Exception("Address is not in the original initialized image");
        }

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

        static void Run(PlaySession s, int units)
        {
            for (int i = 0; i < units; i++) s.Combat.Think(0.03f * PlaySession.GameTimeScale); // one FX unit per call
        }

        [GameDataFact]
        public void ConstantsMatchShippedOriginalImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            for (uint a = 0x36769b0; a <= 0x36769bc; a += 4) Assert.Equal(256.0f, OriginalFloat(image, a)); // Magma box
            Assert.Equal(0.1f, OriginalFloat(image, 0x36769c0));   // Magma rate
            Assert.Equal(0.4f, OriginalFloat(image, 0x36769dc));   // Earthquake rate
            Assert.Equal(0.2f, OriginalFloat(image, 0x36932a0));   // Stone Glyph rate
            Assert.Equal(2048.0f, OriginalFloat(image, 0x369328c)); // Stone Glyph box = Earthquake's
            Assert.Equal(512.0f, OriginalFloat(image, 0x3693290));
            Assert.Equal(230.0f, OriginalFloat(image, 0x3686fd0)); // lava hold threshold
            Assert.Equal(330.0f, OriginalFloat(image, 0x3686ec0));
            Assert.Equal(32.0f, OriginalFloat(image, 0x3686ea8)); // lava drift
            Assert.Equal(4.0f, OriginalFloat(image, 0x3686eb8));  // lava record
            Assert.Equal(20.0f, OriginalFloat(image, 0x3686ec4)); // ball vx/vy/vz/size
            Assert.Equal(30.0f, OriginalFloat(image, 0x3686ed4));
            Assert.Equal(10.0f, OriginalFloat(image, 0x3686ef4));
            Assert.Equal(-2.0f, OriginalFloat(image, 0x3686ee4));
            Assert.Equal(10.0f, OriginalFloat(image, 0x3686dec)); // gas spark vz/vx/vy/size
            Assert.Equal(21.0f, OriginalFloat(image, 0x3686df4));
            Assert.Equal(25.0f, OriginalFloat(image, 0x3686e04));
            Assert.Equal(1024.0f, OriginalFloat(image, 0x3676700)); // gas scatter
            Assert.Equal(3.0f, OriginalFloat(image, 0x3687d10));    // gas daze 1 in 3
            Assert.Equal(5.0f, OriginalFloat(image, 0x3687d18));
            Assert.Equal(20.0f, OriginalFloat(image, 0x3687d1c));   // gas poison 1 in 20
            Assert.Equal(165.0f, OriginalFloat(image, 0x3687d24));
            Assert.Equal(200.0f, OriginalFloat(image, 0x3687ce0));  // lava hit timer cut
            Assert.Equal(17.0f, OriginalFloat(image, 0x3695984));   // glyph jitter
        }

        [GameDataFact]
        public void AllNewSpellsAreCastable()
        {
            foreach (int id in new[] { 0x123, 0x102, 0x132, 0x111, 0x126, 0x108 })
                Assert.True(SpellRules.Supported(id), id.ToString("x"));
        }

        [GameDataFact]
        public void MagmaEmitterSpawnsGrowingLavaPoolsAndFireballs()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            CombatSystem.GroundEmitter e = c.SpawnMagma(c.Hero, 6000, 6000);
            Assert.Equal(660, e.Timer); Assert.Equal(0.1f, e.Rate);
            Assert.Equal(5744, e.X0); Assert.Equal(6256, e.X1);
            Run(s, 10);
            CombatSystem.LavaPool pool = Assert.Single(c.LavaPools);
            Assert.Contains(c.MagicProjectiles, p => p.ActionId == 0x121 && p.Magnitude >= 10 && p.Magnitude < 20);
            Assert.NotNull(pool.Decal);
            Assert.Equal(91, pool.Decal.Page); Assert.Equal(96, pool.Decal.V); Assert.Equal(0, pool.Decal.U % 32);
            Run(s, 110); // 100 units of growth on each side, then hold
            Assert.InRange(pool.X1 - pool.X0, 190, 204);
            Assert.InRange(pool.Timer, 100, 230);
            Run(s, 600);
            Assert.Empty(c.GroundEmitters); // 660 units
            Run(s, 900);
            Assert.DoesNotContain(pool, c.LavaPools); // 100 grow + 230 hold + ~1010 closing at 0.1 per side
            Assert.DoesNotContain(pool.Decal, c.Particles.GroundSprites);
            Run(s, 600);
            Assert.Empty(c.LavaPools);
        }

        [GameDataFact]
        public void MagmaEmitsAboutSixtySixPools()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.SpawnMagma(c.Hero, 6000, 6000);
            int seen = 0;
            var known = new System.Collections.Generic.HashSet<CombatSystem.LavaPool>();
            for (int i = 0; i < 700; i++) {
                Run(s, 1);
                foreach (var p in c.LavaPools) if (known.Add(p)) seen++;
            }
            Assert.InRange(seen, 65, 67);
        }

        [GameDataFact]
        public void LavaPoolBurnsOnceAndCutsItsTimer()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            Fighter victim = Npc(s, "LAVA_VICTIM", 7000, 7000);
            CombatSystem.LavaPool pool = new CombatSystem.LavaPool { Owner = c.Hero, X0 = 6999, Y0 = 6999, X1 = 7001, Y1 = 7001, Fresh = false };
            c.LavaPools.Add(pool);
            int hp = victim.Hp;
            c.TickGroundForTest(1);
            Assert.False(pool.HitActive);
            Assert.InRange(pool.Timer, 128, 130); // 330 - 200 - 1 (grow phase skipped: now held)
            Assert.NotEqual(hp, victim.Hp);
            int after = victim.Hp;
            c.TickGroundForTest(1);
            Assert.Equal(after, victim.Hp);
        }

        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void OB012LavaPoolDamageIsFixedUnlessFixesOff(bool original)
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.OriginalLavaDamage = original;
            Fighter victim = Npc(s, "LAVA_VICTIM", 7000, 7000);
            c.LavaPools.Add(new CombatSystem.LavaPool { Owner = c.Hero, X0 = 6999, Y0 = 6999, X1 = 7001, Y1 = 7001, Fresh = false });
            int hp = victim.Hp;
            c.TickGroundForTest(1);
            if (original) Assert.Equal(hp, victim.Hp); // the fresh slot's +0x44 is 0
            else Assert.True(victim.Hp < hp);
        }

        [GameDataFact]
        public void GasMakesFiveEmittersOfRisingSparks()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.SpawnGas(c.Hero, 6000, 6000);
            Assert.Equal(5, c.GroundEmitters.Count);
            CombatSystem.GroundEmitter first = c.GroundEmitters[0];
            Assert.Equal(5984, first.X0); Assert.Equal(6016, first.X1); Assert.Equal(330, first.Timer); Assert.Equal(0.4f, first.Rate);
            foreach (var e in c.GroundEmitters) {
                Assert.Equal(32, e.X1 - e.X0);
                Assert.InRange(e.X0 + 16, 6000 - 512, 6000 + 511);
            }
            Run(s, 5);
            FxParticle spark = System.Linq.Enumerable.First(c.Particles.Particles, p => p.Definition == ParticleSystem.GasSpark && p.Age > 0);
            Assert.InRange(spark.Vz, 10, 19); Assert.InRange(spark.Vx, -10, 10); Assert.InRange(spark.Size, 15, 39);
            Run(s, 20);
            Assert.DoesNotContain(spark, c.Particles.Particles); // 8 frames at 0.5
            Run(s, 330);
            Assert.Empty(c.GroundEmitters);
        }

        [GameDataFact]
        public void GasSparkIsGatedByFearCloaksMaskAndDiesOnAnAllowedBody()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            Fighter victim = Npc(s, "GAS_VICTIM", 6000, 6000);
            bool allowed = (Spell(s, 0x124).Flags & 0x100) != 0;
            FxParticle p = c.Particles.Spawn(ParticleSystem.GasSpark, 6000, 6000, 30);
            p.Owner = c.Hero; p.Size = 20;
            int hp = victim.Hp;
            c.TickGroundForTest(0.5f);
            Assert.Equal(!allowed, c.Particles.Particles.Contains(p));
            Assert.Equal(hp, victim.Hp); // no damage
        }

        [GameDataFact]
        public void HauntingGlyphRaisesThreeScreamingWallsForAnAllowedToucher()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            bool allowed = (Spell(s, 0x132).Flags & 0x100) != 0;
            CombatSystem.Glyph g = c.PlaceGlyph(c.Hero, 0, 8000, 8000);
            Npc(s, "HAUNTED", 8000, 8000);
            c.Hero.Mover.X = 2000; c.Hero.Mover.Y = 2000;
            Run(s, 2);
            if (!allowed) { Assert.Single(c.Glyphs); return; }
            Assert.Empty(c.Glyphs);
            Assert.Equal(3 * 32 * 3, c.WallEntries.Count);
            Assert.All(c.WallEntries, w => Assert.Equal(0x10f, w.Spell));
            Assert.InRange(g.X0, 7906 - 18, 7906 + 14); // two jitters of -9..7 on the corner
        }

        [GameDataFact]
        public void StoneGlyphStartsAHalfRateEarthquakeAtItsCorner()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.PlaceGlyph(c.Hero, 1, 8000, 8000);
            Npc(s, "STONED", 8000, 8000);
            Run(s, 2);
            Assert.Empty(c.Glyphs);
            CombatSystem.QuakeEmitter q = Assert.Single(c.QuakeEmitters);
            Assert.Equal(0.2f, q.Rate);
            Assert.Equal(7906 - 512, q.X0); Assert.Equal(7906 + 512, q.X1);
        }

        [GameDataFact]
        public void MagmaGlyphStartsTwoMagmaEmitters()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.PlaceGlyph(c.Hero, 2, 8000, 8000);
            Npc(s, "MOLTEN", 8000, 8000);
            Run(s, 2);
            Assert.Empty(c.Glyphs);
            Assert.Equal(2, c.GroundEmitters.Count);
            Assert.All(c.GroundEmitters, e => Assert.Equal(0x123, e.Spell));
            Assert.Equal(7906 - 256, c.GroundEmitters[0].X0);
        }

        [GameDataFact]
        public void GasGlyphUsesRecoversMaskAndStartsFourGasBursts()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            bool allowed = (Spell(s, 0x109).Flags & 0x100) != 0;
            c.PlaceGlyph(c.Hero, 3, 8000, 8000);
            Npc(s, "GASSED", 8000, 8000);
            Run(s, 2);
            if (!allowed) { Assert.Single(c.Glyphs); Assert.Empty(c.GroundEmitters); return; }
            Assert.Empty(c.Glyphs);
            Assert.Equal(20, c.GroundEmitters.Count);
        }

        [GameDataFact]
        public void SpellsReleaseThroughTheCastPipeline()
        {
            foreach (int id in new[] { 0x123, 0x102 }) {
                PlaySession s = Session();
                CombatSystem c = s.Combat;
                ActionDef a = Spell(s, id);
                s.World.Flags.Set("f_ATTUNED_" + a.Group28.ToUpperInvariant(), 1);
                Assert.True(c.StartSpell(c.Hero, a, null, 3000, 2000));
                for (int i = 0; i < 2400 && c.GroundEmitters.Count == 0; i++) {
                    c.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); c.AfterHero();
                }
                Assert.NotEmpty(c.GroundEmitters);
                Assert.All(c.GroundEmitters, e => Assert.Equal(id, e.Spell));
            }
        }
    }
}
