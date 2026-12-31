// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
namespace Soulbringer.Tests
{
    // Pool10k spell missiles (0x5bb5bc, 0x5b62bc, 0x5b60ec, 0x5b00bc, 0x5b04cc), the book spells
    // sharing a scroll handler, and Flare's 0x5b6640 fountain.
    public class SpellProjectileTests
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
        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing spell " + id);
        }
        static void Tick(PlaySession s)
        {
            s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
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
        static Fighter Victim(PlaySession s, float x, float y)
        {
            var profile = new CharacterProfile { Name = "victim" };
            for (int i = 0; i < 5; i++) profile.Elements[i] = 0;
            Fighter f = s.Combat.Spawn("VICTIM", profile, x, y, 0);
            f.Hp = f.HpMax = 1000; f.Ai = FighterAi.None;
            return f;
        }
        static void Cast(PlaySession s, int id, Fighter target, float x, float y)
        {
            ActionDef action = Spell(s, id);
            s.World.Flags.Set("f_ATTUNED_" + action.Group28.ToUpperInvariant(), 1);
            Assert.True(s.Combat.StartSpell(s.Combat.Hero, action, target, x, y), "start " + id);
        }
        static void FlyOut(PlaySession s)
        {
            bool flew = false;
            for (int i = 0; i < 3000; i++) {
                Tick(s);
                if (s.Combat.MagicProjectiles.Count > 0) flew = true;
                else if (flew) return;
            }
            Assert.True(flew, "no missile");
        }

        [GameDataFact]
        public void MissileConstantsMatchShippedOriginalImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(CombatSystem.BoltSpeed(0x110), OriginalFloat(image, 0x3693068)); // Shards
            Assert.Equal(15f, OriginalFloat(image, 0x369306c));                          // Shards jitter scale
            Assert.Equal(CombatSystem.BoltSpeed(0x13e), OriginalFloat(image, 0x3692b68)); // Poison Bolt
            Assert.Equal(CombatSystem.BoltSpeed(0x117), OriginalFloat(image, 0x3692b44)); // Pneumatic Bolt
            Assert.Equal(CombatSystem.BoltSpeed(0x131), OriginalFloat(image, 0x36924b0)); // Fear Bolt
            Assert.Equal(2048f, OriginalFloat(image, 0x369245c));                        // Boulder drop height
            Assert.Equal(100f, OriginalFloat(image, 0x3692478));                         // Boulder size random
            Assert.Equal(330f, OriginalFloat(image, 0x368e540));                         // Poison Bolt effect timer
            Assert.Equal(20f, OriginalFloat(image, 0x368e544));                          // Fear Bolt intensity
            Assert.Equal(0.2f, OriginalFloat(image, 0x3692bbc));                         // Flare fountain rate
        }

        [GameDataFact]
        public void ShardsLaunchEightJitteredEarthBoltsOfTwentyNominal()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            Cast(s, 0x110, v, 0, 0);
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            Assert.Equal(8, s.Combat.MagicProjectiles.Count);
            foreach (MagicProjectile p in s.Combat.MagicProjectiles) {
                double speed = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy + p.Vz * p.Vz);
                Assert.InRange(speed, 32 - 7 * 1.8, 32 + 7 * 1.8);
                Assert.Same(ParticleSystem.ShardHead, SpellFxTable.Head(p.ActionId));
            }
            FlyOut(s);
            // Earth wrapper at t=0: each hit 60..74 (3*A*0.75 + jitter).
            int lost = 1000 - v.Hp;
            Assert.True(lost >= 60, "lost " + lost);
            Assert.True(lost <= 8 * 74, "lost " + lost);
            Assert.Contains(s.Sounds, x => x.Index >= 0x304 && x.Index <= 0x307);
        }

        [GameDataFact]
        public void PneumaticBoltDealsAirThirtyFiveAndLeavesAnimatedTrail()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            Cast(s, 0x117, v, 0, 0);
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            Tick(s);
            Assert.Contains(s.Combat.Particles.Particles, p => p.Definition == ParticleSystem.PneumaticTrail);
            FlyOut(s);
            Assert.InRange(1000 - v.Hp, 78, 104); // trunc(78.75 + 0..25)
        }

        // The balls of these bolts' trails fall and leave a splat each, on the ground under the way of the bolt.
        [GameDataTheory]
        [InlineData(0x13e, 128)]
        [InlineData(0x131, 165)]
        public void TheTrailOfABoltLiesOnTheGround(int spell, int u)
        {
            PlaySession s = Session();
            s.Ground = new LevelGround(s.Level);
            Fighter v = Victim(s, 2800, 2000);
            Cast(s, spell, v, 0, 0);
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            int splats = 0;
            for (int i = 0; i < 120; i++) {
                Tick(s);
                splats = Math.Max(splats, s.Combat.Particles.GroundSprites.FindAll(g => g.U == u).Count);
            }
            Assert.True(splats >= 3, "splats: " + splats);
        }

        [GameDataFact]
        public void PoisonBoltQueuesPoisonAndAppliesAirHundredWhenArchetypeAllows()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            bool allowed = (Spell(s, 0x13e).Flags & 0x100) != 0; // human archetype mask (0x4ece98)
            Cast(s, 0x13e, v, 0, 0);
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            Tick(s);
            Assert.Contains(s.Combat.Particles.Particles, p => p.Definition.Address == 0x4f66c0 && p.Definition.Gravity == -1);
            FlyOut(s);
            if (allowed) {
                Assert.True(1000 - v.Hp >= 225, "lost " + (1000 - v.Hp));
                ObjectEffect e = Assert.Single(s.Combat.ObjectEffects);
                Assert.Equal(5, e.Amount); Assert.Equal(0, e.Kind);
            } else {
                Assert.Equal(1000, v.Hp); Assert.Empty(s.Combat.ObjectEffects);
            }
        }

        [GameDataFact]
        public void FearBoltMakesAHostileTargetFleeWithoutDamage()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            bool allowed = (Spell(s, 0x131).Flags & 0x100) != 0;
            Cast(s, 0x131, v, 0, 0);
            FlyOut(s);
            Assert.Equal(1000, v.Hp);
            if (allowed) {
                Assert.True(v.ScrollFearSeconds > 0);
                Assert.Contains(s.Sounds, x => x.Index == 0x2fe);
            } else Assert.Equal(0, v.ScrollFearSeconds);
        }

        [GameDataFact]
        public void BoulderDropsFromAboveTheTargetAndSplitsOnTheGround()
        {
            PlaySession s = Session();
            Cast(s, 0x11e, null, 2600, 2400);
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            MagicProjectile p = Assert.Single(s.Combat.MagicProjectiles);
            Assert.Equal(2600, p.X); Assert.Equal(2400, p.Y);
            Assert.True(p.Height > 2048 + 100 - 5, "height " + p.Height);
            Assert.InRange(p.Magnitude, 50, 149);
            Assert.Equal(-2, p.Gravity);
            FlyOut(s);
            var pieces = s.Combat.Particles.Particles.FindAll(x => x.Definition.Address == 0x4e9ae0);
            Assert.Equal(2, pieces.Count);
            foreach (FxParticle piece in pieces) Assert.True(piece.Vz > 0);
        }

        [GameDataFact]
        public void BookSpellsSharingScrollHandlersUseTheScrollEffects()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            Cast(s, 0x107, v, 0, 0); // Lightning: 250 Air at the target
            for (int i = 0; i < 2400 && v.Hp == 1000; i++) Tick(s);
            Assert.InRange(1000 - v.Hp, 562, 749);
            Assert.Contains(s.Sounds, x => x.Index == 0x12);

            s = Session();
            Cast(s, 0x124, s.Combat.Hero, 0, 0); // Fear Cloak: four Repel spirals
            for (int i = 0; i < 2400 && !s.Combat.Hero.Casting.Released; i++) Tick(s);
            Tick(s);
            Assert.Equal(4, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x56ddf0).Count);
            Assert.Equal(91, s.Combat.Particles.Particles.Find(p => p.Definition.Address == 0x56ddf0).Definition.Page);

            s = Session();
            v = Victim(s, 2800, 2000);
            Cast(s, 0x144, v, 0, 0); // Purify: Banish emitter on the target
            for (int i = 0; i < 2400 && s.Combat.ScrollBanishEmitters.Count == 0; i++) Tick(s);
            Assert.Same(v, Assert.Single(s.Combat.ScrollBanishEmitters).Target);
            Assert.Equal(10000 - Spell(s, 0x144).Cost, s.World.Mana);
        }

        [GameDataFact]
        public void FireballSpellExplodesWithTheScrollsAreaDamage()
        {
            PlaySession s = Session();
            Fighter v = Victim(s, 2800, 2000);
            Cast(s, 0x121, v, 0, 0);
            FlyOut(s);
            Assert.True(v.Hp < 1000);
            Assert.Contains(s.Sounds, x => x.Index == 0x309);
        }

        [GameDataFact]
        public void FlareMarkerStartsThreeHundredUnitSparkFountain()
        {
            var fx = new ParticleSystem();
            fx.FlareFountain(1000, 1000, 50);
            ParticleSystem.PointEmitter e = Assert.Single(fx.PointEmitters);
            Assert.Equal(300, e.Remaining); Assert.Equal(0.2f, e.Rate);
            fx.Update(10, null);
            Assert.Equal(2, fx.Particles.Count);
            foreach (FxParticle p in fx.Particles) {
                Assert.Equal(69, p.Definition.Page); Assert.Equal(32, p.Definition.V);
                Assert.InRange(p.Size, 15, 39); Assert.Equal(-2, p.Definition.Gravity);
            }
            fx.Update(291, null); Assert.Empty(fx.PointEmitters);
        }
    }
}
