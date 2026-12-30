// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // DoAction SPELL CASTER TARGET (0x5beb90 -> 0x41778c -> 0x417810) and the script-only spells 330..332:
    // 0x409dd0 (sparks, no damage), 0x40a530 / 0x40a710 (bolts whose hit 0x56a3e0 deals five 1000 bursts).
    public class DoActionTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            return s;
        }

        static Fighter Person(PlaySession s, string name, float x, float y, float heading)
        {
            var profile = new CharacterProfile { Name = name.ToLowerInvariant() };
            for (int i = 0; i < 5; i++) profile.Elements[i] = 0;
            Fighter f = s.Combat.Spawn(name, profile, x, y, heading);
            f.Hp = f.HpMax = 1000; f.Ai = FighterAi.None;
            return f;
        }

        static void Tick(PlaySession s)
        {
            s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
        }

        // Ticks until the caster's S_ marker released the spell; false when it never does.
        static bool Release(PlaySession s, Fighter caster)
        {
            for (int i = 0; i < 6000; i++) {
                if (caster.Casting != null && caster.Casting.Released) return true;
                Tick(s);
            }
            return false;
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

        [GameDataFact]
        public void ConstantsMatchShippedOriginalImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(0.5f, OriginalFloat(image, 0x3676ab8));                           // 330 caster sparks rate
            Assert.Equal(0.5f, OriginalFloat(image, 0x3676ac0));                           // 330 target sparks rate
            Assert.Equal(5f, OriginalFloat(image, 0x3676ac8));                             // 330 gather rate
            Assert.Equal(0.5f, OriginalFloat(image, 0x3676ad0));                           // 331 caster sparks rate
            Assert.Equal(CombatSystem.BoltSpeed(0x14b), OriginalFloat(image, 0x3676ad8));  // 331 bolt speed
            Assert.Equal(0.5f, OriginalFloat(image, 0x3676afc));                           // 332 caster sparks rate
            Assert.Equal(CombatSystem.BoltSpeed(0x14c), OriginalFloat(image, 0x3676b04));  // 332 bolt speed
            Assert.Equal(25f, OriginalFloat(image, 0x36897c0));                            // 0x5286e0 size random
        }

        [GameDataFact]
        public void SpellsAreScriptOnlyAndBound()
        {
            PlaySession s = Session();
            ScriptWorld scripts = new ScriptWorld(s);
            Assert.NotNull(scripts.Engine.Commands.Find("DoAction", 4));
            Assert.NotNull(scripts.Engine.Commands.Find("doaction", 4));
            Assert.Null(scripts.Engine.Commands.Find("DoAction", 3));
            foreach (int id in new[] { 330, 331, 332 }) {
                ActionDef a = null;
                foreach (ActionDef d in s.Items.Actions.All) if (d.Id == id) a = d;
                Assert.NotNull(a);
                // actions.dat: no book, cost 0, Special MSP_2HB1 released at frame 400 (record +0x12 = the S_ marker)
                Assert.Null(a.Group28); Assert.Equal(0, a.Cost);
                Assert.Equal("MSP_2HB1", a.Anim); Assert.Equal(400, a.Word1C);
                Assert.False(SpellRules.Supported(id));                 // not book spells
                Assert.True(CombatSystem.ScriptSpellSupported(id));
                // The hero never gets them: no book to attune.
                Assert.False(s.Combat.CanCast(s.Combat.Hero, a));
            }
            Assert.False(CombatSystem.ScriptSpellSupported(329));
        }

        [GameDataFact]
        public void Spell330SparksBothAndGathersAtTargetWithoutDamage()
        {
            PlaySession s = Session();
            ScriptWorld scripts = new ScriptWorld(s);
            Fighter caster = Person(s, "ASHATAR", 2600, 2600, 1.0f);
            Fighter target = Person(s, "LAEN", 3000, 2600, 0);
            scripts.Engine.ExecuteNow("DoAction 330 ASHATAR LAEN");
            Assert.NotNull(caster.Casting);
            Assert.Same(target, caster.Casting.Target);
            Assert.NotNull(caster.Anim.Action);
            Assert.Equal(1.0f, caster.Mover.Heading);                     // 0x417810 does not turn the caster
            Assert.True(Release(s, caster));
            Assert.Equal(2, s.Combat.Particles.ReleaseEmitters.Count);
            Assert.Contains(s.Combat.Particles.ReleaseEmitters, e => e.Owner == caster && e.Aura == ParticleSystem.CauteriseSpark && e.Behaviour == 8 && e.Rate == 0.5f);
            Assert.Contains(s.Combat.Particles.ReleaseEmitters, e => e.Owner == target && e.Aura == ParticleSystem.CauteriseSpark && e.Behaviour == 8);
            var glow = Assert.Single(s.Combat.Particles.LockDoorEmitters);
            Assert.Same(ParticleSystem.SpellGlowSpark, glow.Definition);
            Assert.Equal(3000, glow.X); Assert.Equal(2600, glow.Y); Assert.Equal(250, glow.Height); // ground 0 + 250
            Assert.Equal(5, glow.Rate);
            Assert.Empty(s.Combat.MagicProjectiles);
            bool gathered = false;
            for (int i = 0; i < 600; i++) {
                Tick(s);
                foreach (FxParticle p in s.Combat.Particles.Particles)
                    if (p.Definition == ParticleSystem.SpellGlowSpark) gathered = true;
            }
            Assert.True(gathered);
            Assert.Empty(s.Combat.Particles.LockDoorEmitters);         // timer 33
            Assert.Equal(1000, target.Hp); Assert.Equal(1000, caster.Hp);
            Assert.True(target.Alive());
        }

        [GameDataFact]
        public void Spell330AtTheHeroOnlySparks()
        {
            PlaySession s = Session();
            ScriptWorld scripts = new ScriptWorld(s);
            Fighter caster = Person(s, "ASHATAR", 2600, 2000, 0);
            int hp = s.World.Hp;
            scripts.Engine.ExecuteNow("DoAction 330 ASHATAR P");
            Assert.True(Release(s, caster));
            Assert.Contains(s.Combat.Particles.ReleaseEmitters, e => e.Owner == s.Combat.Hero);
            for (int i = 0; i < 300; i++) Tick(s);
            Assert.Equal(hp, s.World.Hp);
        }

        [GameDataFact]
        public void Spell331And332BoltsKillTheTargetWithFiveBursts()
        {
            foreach (int id in new[] { 331, 332 }) {
                PlaySession s = Session();
                ScriptWorld scripts = new ScriptWorld(s);
                Fighter caster = Person(s, "LILITH", 6000, 6000, 0);
                Fighter target = Person(s, "ASHATAR", 6000, 6800, 0);
                scripts.Engine.ExecuteNow("DoAction " + id + " LILITH ASHATAR");
                Assert.True(Release(s, caster), "release " + id);
                MagicProjectile bolt = Assert.Single(s.Combat.MagicProjectiles);
                Assert.Equal(id, bolt.ActionId); Assert.Same(caster, bolt.Owner);
                Assert.Equal(16, Math.Sqrt(bolt.Vx * bolt.Vx + bolt.Vy * bolt.Vy + bolt.Vz * bolt.Vz), 3);
                Assert.True(bolt.Vy > 0, "towards the target");
                Assert.Same(id == 331 ? ParticleSystem.Bolt331Head : ParticleSystem.Bolt332Head, SpellFxTable.Head(id));
                Assert.Contains(s.Combat.Particles.ReleaseEmitters,
                    e => e.Owner == caster && e.Aura == (id == 331 ? ParticleSystem.ManaSpark : ParticleSystem.ReadSpark));
                bool trail = false;
                for (int i = 0; i < 6000 && s.Combat.MagicProjectiles.Count > 0; i++) {
                    Tick(s);
                    foreach (FxParticle p in s.Combat.Particles.Particles)
                        if (p.Definition == SpellFxTable.ElementTail[id == 331 ? SpellRules.Water : SpellRules.Spirit]) trail = true;
                }
                Assert.Empty(s.Combat.MagicProjectiles);
                Assert.True(trail, "trail " + id);
                Assert.Equal(0, target.Hp);
                Assert.False(target.Alive());
                Assert.True(caster.Alive());                         // 800 away: outside the explosion's 512
                Assert.Contains(s.Sounds, x => x.Index == 0x308);    // fx_explosion_area_damage_c
            }
        }

        [GameDataFact]
        public void BoltHitBurstsInWrapperOrderThenExplodes()
        {
            PlaySession s = Session();
            Fighter caster = Person(s, "BARTH", 6000, 6000, 0);
            Fighter target = Person(s, "RENYA", 6000, 6800, 0);
            Fighter near = Person(s, "NEAR", 6300, 6800, 0);
            target.Hp = target.HpMax = 100000;   // survives all five
            s.Combat.SpiderEffects.Clear();
            MagicProjectile p = new MagicProjectile { Owner = caster, ActionId = 0x14c, X = 6000, Y = 6790, Height = 200 };
            s.Combat.MagicProjectiles.Add(p);
            Tick(s);
            Assert.Empty(s.Combat.MagicProjectiles);
            // five at-object bursts on the target and one Fire burst each from the explosion (target, NEAR): 7 rings
            Assert.Equal(7 * 32, s.Combat.SpiderEffects.Count);
            int[] ring = { 219, 237, 225, 231, 213 };   // Fire, Earth, Water, Air, Spirit (CombatRanged.RingU)
            for (int i = 0; i < 5; i++) Assert.Equal(ring[i], s.Combat.SpiderEffects[i * 32].RingU);
            Assert.True(target.Hp < 100000);
            Assert.True(near.Hp < 1000, "inside the explosion");
            Assert.Equal(1000, caster.Hp);
        }

        [GameDataFact]
        public void MissingPersonCastsNothing()
        {
            PlaySession s = Session();
            ScriptWorld scripts = new ScriptWorld(s);
            Fighter caster = Person(s, "ASHATAR", 2600, 2600, 0);
            scripts.Engine.ExecuteNow("DoAction 330 ASHATAR NOBODY");
            scripts.Engine.ExecuteNow("DoAction 330 NOBODY ASHATAR");
            Assert.Null(caster.Casting);
            caster.Hp = 0;
            Person(s, "LAEN", 3000, 2600, 0);
            scripts.Engine.ExecuteNow("DoAction 330 ASHATAR LAEN");
            Assert.Null(caster.Casting);                              // a dead caster: spell_can_cast fails
        }

        [Fact]
        public void SpellGlowSurvivesEmstartRoundTrip()
        {
            var fx = new ParticleSystem();
            fx.SpellGlow(1000, 2000, 300);
            var saved = fx.ExportSaved();
            byte[] b = Assert.Single(saved).Raw;
            Assert.Equal(2, b[0x1c]);
            Assert.Equal(0x12, SaveBytes.GetInt(b, 0x2c));
            Assert.Equal(0x52, SaveBytes.GetInt(b, 0x30));             // g_fx_handler_table[0x52] = 0x5286e0
            Assert.True(FxEmitterSave.Handled(b));
            var back = new ParticleSystem();
            back.ImportSaved(saved, null, null);
            Assert.Same(ParticleSystem.SpellGlowSpark, Assert.Single(back.LockDoorEmitters).Definition);
            Assert.Equal(b, Assert.Single(back.ExportSaved()).Raw);
        }

        [Fact]
        public void BouncedHeadFrames()
        {
            Assert.Equal(0, SpellFxTable.HeadFrame(ParticleSystem.Bolt331Head, 0));
            Assert.Equal(7, SpellFxTable.HeadFrame(ParticleSystem.Bolt331Head, 14));
            Assert.Equal(6, SpellFxTable.HeadFrame(ParticleSystem.Bolt331Head, 16));
            Assert.Equal(0, SpellFxTable.HeadFrame(ParticleSystem.Bolt331Head, 28));
            Assert.Equal(7, SpellFxTable.HeadFrame(ParticleSystem.Bolt332Head, 14));
            Assert.Equal(0, SpellFxTable.HeadFrame(ParticleSystem.Bolt332Head, 16));
        }
    }
}
