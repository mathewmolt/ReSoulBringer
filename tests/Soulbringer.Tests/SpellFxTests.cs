// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
namespace Soulbringer.Tests
{
    public class SpellFxTests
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
        // Read the shipped executable as data only; no original process is started.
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
        public void EmitterConstantsMatchShippedOriginalImage()
        {
            var fs = GameFileSystem.FromEnvironment();
            byte[] image = fs.ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(SpellFxTable.Casting[0].EmissionRate, OriginalFloat(image, 0x3677438)); // casting emissions/FX unit
            Assert.Equal(SpellFxTable.FireTail.EmissionRate, OriginalFloat(image, 0x368e220)); // Fire Bolt trail
            Assert.Equal(SpellFxTable.ElementTail[4].EmissionRate, OriginalFloat(image, 0x368dfb0)); // elemental trail
            Assert.Equal(SpellFxTable.Sprinkle.EmissionRate, OriginalFloat(image, 0x36940b8)); // FX_Sprinkle
            Assert.Equal(SpellFxTable.Casting[0].VelocityRandom, OriginalFloat(image, 0x36875a0));
            Assert.Equal(-SpellFxTable.Casting[0].VelocityBias, OriginalFloat(image, 0x36875a8));
            Assert.Equal(SpellFxTable.FireImpact.SizeRandom, OriginalFloat(image, 0x368e5b8));
        }
        [Fact]
        public void OriginalCastingDescriptorsRetainGravitySizeAndColourFrames()
        {
            Assert.Equal(new[] { 32, 64, 48, 0, 16 }, Array.ConvertAll(SpellFxTable.Casting, p => p.V));
            foreach (var d in SpellFxTable.Casting) {
                Assert.Equal(91, d.Page); Assert.Equal(-2, d.Gravity);
                Assert.Equal(5, d.Size); Assert.Equal(10, d.SizeRandom);
                Assert.Equal(8, d.Lifetime); Assert.Equal(1, d.FrameRate);
                Assert.Equal(16, d.Width); Assert.Equal(16, d.Height);
            }
        }
        [Fact]
        public void DetachedDustFallsByOriginalExplicitEulerAndExpiresAtFrameEight()
        {
            ParticleSystem fx = new ParticleSystem();
            FxParticle p = fx.Spawn(SpellFxTable.Casting[4], 100, 200, 300);
            fx.Update(1, null); Assert.Equal(300, p.Height); Assert.Equal(-2, p.Vz);
            fx.Update(1, null); Assert.Equal(298, p.Height); Assert.Equal(-4, p.Vz);
            fx.Update(6, null); Assert.Empty(fx.Particles);
        }
        [GameDataFact]
        public void EveryRuntimeCastableSpellHasOriginalSchoolCastingDefinition()
        {
            PlaySession s = Session(); int count = 0;
            foreach (ActionDef a in s.Items.Actions.All) {
                if (!SpellRules.IsSpell(a) || !SpellRules.Supported(a.Id)) continue;
                Assert.True(SpellFxTable.HasCasting(a.Id, a.Flags)); count++;
            }
            Assert.True(count > 15);
        }
        [GameDataFact]
        public void CastingUsesBothAnimatedHandsForHeroAndNpcAndStopsOnInterruption()
        {
            PlaySession s = Session();
            ActionDef action = Spell(s, 0x122);
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            foreach (bool npc in new[] { false, true }) {
                Fighter f = npc ? s.Combat.Spawn("CASTER", new Soulbringer.Formats.Text.CharacterProfile { Name = "caster" }, 4000, 4000, 0) : s.Combat.Hero;
                if (npc) { f.Hp = 100; f.Ai = FighterAi.None; }
                Assert.True(s.Combat.StartSpell(f, action, null, 5000, 5000));
                s.Combat.Particles.Update(1, null);
                Assert.Equal(5, s.Combat.Particles.Emitters.Count);
                Assert.Contains(s.Combat.Particles.Particles, p => p.SourcePoint == 9);
                Assert.Contains(s.Combat.Particles.Particles, p => p.SourcePoint == 10);
                foreach (FxParticle p in s.Combat.Particles.Particles) {
                    var hand = f.Anim.World[p.SourcePoint];
                    Assert.Equal(hand.X, p.X); Assert.Equal(hand.Z, p.Y); Assert.Equal(hand.Y, p.Height);
                }
                // Future emissions follow the moved actor, existing dust stays in world space.
                f.Mover.X += 500;
                s.Combat.Particles.Particles.Clear(); s.Combat.Particles.Update(1, null);
                foreach (FxParticle p in s.Combat.Particles.Particles) Assert.Equal(f.Anim.World[p.SourcePoint].X, p.X);
                f.Casting = null; f.Anim.Action = null;
                s.Combat.Particles.Update(1, null); Assert.Empty(s.Combat.Particles.Emitters);
                s.Combat.Particles.Particles.Clear();
            }
        }
        [GameDataFact]
        public void FireBoltHasOriginalTexturedHeadInterpolatedTailAndSixteenImpactSparks()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            Assert.True(s.Combat.StartSpell(s.Combat.Hero, Spell(s, 0x122), null, 4000, 2000));
            for (int i = 0; i < 2400 && s.Combat.MagicProjectiles.Count == 0; i++) Tick(s);
            MagicProjectile p = Assert.Single(s.Combat.MagicProjectiles);
            var source = s.HeroAnim.World[33];
            Assert.Equal(source.X, p.X); Assert.Equal(source.Z, p.Y); Assert.Equal(source.Y, p.Height);
            Assert.Same(SpellFxTable.FireHead, SpellFxTable.Head(p.ActionId));
            Assert.Equal(88, SpellFxTable.Head(p.ActionId).Page);
            p.Step(1); s.Combat.Particles.Trail(p, 1);
            Assert.Contains(s.Combat.Particles.Particles, a => a.Definition == SpellFxTable.FireTail);
            s.Combat.Particles.Particles.Clear(); s.Combat.Particles.Impact(p);
            Assert.Equal(16, s.Combat.Particles.Particles.Count);
            foreach (var spark in s.Combat.Particles.Particles) {
                Assert.Equal(65, spark.Definition.Page); Assert.InRange(spark.Vx, -15, 15);
                Assert.Equal(-2, spark.Definition.Gravity); Assert.InRange(spark.Size, 10, 39);
            }
        }
        [GameDataFact]
        public void SecuboltHasNonBlackOriginalHeadAndBothTrailDescriptors()
        {
            var fs = GameFileSystem.FromEnvironment();
            byte[] rgba = PixelDecoder.Decode1555(fs.ReadAllBytes("data/tpage68.b16"), 0, 256, 256);
            var head = SpellFxTable.Head(0x104);
            int colour = 0;
            for (int y = head.V; y < head.V + head.Height; y++)
                for (int x = head.U; x < head.U + head.Width; x++) {
                    int p = (y * 256 + x) * 4;
                    if (rgba[p] + rgba[p + 1] + rgba[p + 2] > 0) colour++;
                }
            Assert.True(colour > 700);
            ParticleSystem fx = new ParticleSystem();
            for (int element = 0; element < 5; element++) {
                fx.Trail(new MagicProjectile { ActionId = 0x104, Element = element, X = 500, Y = 500, Height = 500, Vx = 30 }, 1);
            }
            Assert.Equal(20, fx.Particles.Count);
            Assert.Contains(fx.Particles, p => p.Definition.Moving && p.Definition.Gravity == -2);
            Assert.Contains(fx.Particles, p => !p.Definition.Moving);
        }
        [GameDataFact]
        public void ShippedLecternCommandStartsSprinkleAndItsOriginalSound()
        {
            PlaySession s = Session();
            var scripts = new Soulbringer.Scripting.ScriptWorld(s);
            scripts.Engine.ExecuteNow("FX_Sprinkle P");
            var emitter = Assert.Single(s.Combat.Particles.Emitters);
            Assert.Equal(100, emitter.Remaining); Assert.Equal(1, emitter.Rate);
            s.Combat.Particles.Update(1, null);
            var particle = Assert.Single(s.Combat.Particles.Particles);
            Assert.Same(SpellFxTable.Sprinkle, particle.Definition);
            Assert.Contains(s.Sounds, sound => sound.Index == 0x2e0);
            Assert.Contains("FX_Sprinkle P", s.Files.ReadAllText("data/script/newhex.s"));
        }
        [GameDataFact]
        public void EveryCastableSpellReleaseLeavesVisibleParticlesOrMissile()
        {
            PlaySession s0 = Session(); var ids = new System.Collections.Generic.List<int>();
            foreach (ActionDef a in s0.Items.Actions.All)
                if (SpellRules.IsSpell(a) && SpellRules.Supported(a.Id)) ids.Add(a.Id);
            Assert.True(ids.Count >= 18);
            foreach (int id in ids) {
                PlaySession s = Session(); ActionDef action = Spell(s, id);
                s.World.Flags.Set("f_ATTUNED_" + action.Group28.ToUpperInvariant(), 1);
                if (id == 0x11b) {
                    s.OriginalSpotItem = true;   // the original's sparks; NF-045 marks the items with the ground stars
                    s.Camera.Target = new Soulbringer.Maths.Vec3(2000, 2000, 0);
                    s.World.MapItems.Add(new Soulbringer.Items.Item { Level = "eriv", X = 2000, Y = 2000, Flags = 0 });
                }
                Fighter target = s.Combat.Hero;
                if (id == 0x13b || id == 0x12e) {
                    // Pax only flashes a hostile person (none for the player); Insects swarm from the caster.
                    target = s.Combat.Spawn("PAX_TARGET", new Soulbringer.Formats.Text.CharacterProfile { Name = "pax_target" }, 2200, 2000, 0);
                    target.Ai = FighterAi.None; target.Hp = target.HpMax = 100000; target.Good = false;
                    if ((action.Flags & 0x100) == 0) target.Profile.Ints[7] = 1;
                }
                if (id == 0x10c) {
                    target = s.Combat.Spawn("REST_TARGET", new Soulbringer.Formats.Text.CharacterProfile { Name = "rest_target" }, 2200, 2000, 0);
                    target.Profile.Ints[7] = 1;
                    target.Ai = FighterAi.None; target.Hp = target.HpMax = 100000;
                }
                if (id == 0x12d) {
                    // OB-014: Death's Recollection takes a corpse, not the living hero.
                    target = s.Combat.Spawn("DR_TARGET", new Soulbringer.Formats.Text.CharacterProfile { Name = "dr_target" }, 2200, 2000, 0);
                    target.Ai = FighterAi.None; target.Hp = 0; target.Dead = true;
                }
                Assert.True(s.Combat.StartSpell(s.Combat.Hero, action, target, 3400, 2000), "start " + id);
                bool seen = false;
                for (int i = 0; i < 2400 && !seen; i++) {
                    Tick(s);
                    bool released = s.Combat.Hero.Casting == null || s.Combat.Hero.Casting.Released;
                    if (released && (s.Combat.MagicProjectiles.Count > 0 || s.Combat.SpiderEffects.Count > 0 || s.Combat.ScorchStrips.Count > 0 ||
                        s.Combat.Particles.Particles.Exists(p => System.Array.IndexOf(SpellFxTable.Casting, p.Definition) < 0)))
                        seen = true;
                }
                Assert.True(seen, "spell 0x" + id.ToString("x") + " released without release-specific FX");
            }
        }
        [GameDataFact]
        public void OB005StatReleaseSparksFollowTargetUnlessFixesOff()
        {
            Fighter hero = Session().Combat.Hero;
            var other = new Fighter { Name = "T", Anim = hero.Anim, Mover = hero.Mover };
            foreach (int spell in new[] { 0x11f, 0x105, 0x10a })
            {
                var fx = new ParticleSystem();
                Assert.True(fx.Release(spell, hero, other));
                Assert.Same(other, Assert.Single(fx.ReleaseEmitters).Owner);
                fx.Update(5, null);
                Assert.NotEmpty(fx.Particles);
                Assert.All(fx.Particles, p => Assert.Same(other, p.Owner));
                var original = new ParticleSystem { OriginalReleaseOwners = true };
                Assert.True(original.Release(spell, hero, other));
                Assert.Same(hero, Assert.Single(original.ReleaseEmitters).Owner);
                // Self-cast is unchanged either way.
                var self = new ParticleSystem();
                self.Release(spell, hero, hero);
                Assert.Same(hero, Assert.Single(self.ReleaseEmitters).Owner);
            }
            // Other releases keep their original owners.
            var stone = new ParticleSystem();
            stone.Release(0x10e, hero, other);
            Assert.Same(other, Assert.Single(stone.ReleaseEmitters).Owner);
        }
        [GameDataFact]
        public void HealReleaseUsesOriginalBoxEmittersAndTimers()
        {
            var fx = new ParticleSystem();
            Fighter owner = Session().Combat.Hero;
            Assert.True(fx.Release(0x143, owner, owner));
            Assert.Equal(4, fx.ReleaseEmitters.Count);
            Assert.All(fx.ReleaseEmitters, e => { Assert.Equal(100, e.Remaining); Assert.Equal(0.5f, e.Rate); });
            fx.Update(2, null);
            Assert.Equal(4, fx.Particles.Count);
            Assert.All(fx.Particles, p => { Assert.Equal(64, p.Definition.V); Assert.Equal(91, p.Definition.Page); });
            fx.Update(99, null); Assert.Empty(fx.ReleaseEmitters);
        }
        [Fact]
        public void BodyAuraPulsesToTwentyThenShrinksAndDies()
        {
            var fx = new ParticleSystem();
            FxParticle p = fx.Spawn(ParticleSystem.WeakenAura, 0, 0, 0); p.OrbitTime = 1;
            fx.Update(5, null); Assert.Equal(11, p.Size);
            fx.Update(5, null); Assert.Equal(20, p.Size); Assert.Equal(-2, p.OrbitTime);
            fx.Update(4, null); Assert.Contains(p, fx.Particles);
            fx.Update(2, null); Assert.DoesNotContain(p, fx.Particles);
        }
    }
}
