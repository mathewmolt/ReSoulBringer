// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Magic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class SpellUtilityTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.World.Mana = 10000; s.World.Player.Stats.Base[4] = 100;
            return s;
        }
        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing spell");
        }
        static void Release(PlaySession s, int id, Fighter target)
        {
            ActionDef a = Spell(s, id);
            s.World.Flags.Set("f_ATTUNED_" + a.Group28.ToUpperInvariant(), 1);
            Assert.True(s.Combat.StartSpell(s.Combat.Hero, a, target, target.Mover.X, target.Mover.Y));
            SpellCast cast = s.Combat.Hero.Casting;
            for (int i = 0; i < 2400; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
                if (cast.Released) return;
            }
            throw new Exception("Did not release");
        }
        // The fire sword's specials (actions 400/401) cast Fire Bolt / Flaming Sword: listed with the sword, usable while
        // it is carried, no mana and no attunement (ItemSpecials; playtest 2026-11-03: both did nothing).
        [GameDataFact]
        public void FireSwordSpecialsCastTheirSpells()
        {
            PlaySession s = Session();
            s.World.Mana = 0;
            Assert.False(s.World.Flags.Has("f_ATTUNED_KNIVES") || s.World.Flags.Has("f_ATTUNED_DREAMS"));
            s.World.Player.Give(Soulbringer.Items.Item.Create(s.Items.Find("firesword"), "", 1));
            ActionDef flaming = Spell(s, 401), strike = Spell(s, 400);
            Assert.Equal(Soulbringer.Items.HudActionKind.Spell, Soulbringer.Items.HudItems.KindOf(flaming));
            Assert.Equal(Soulbringer.Items.HudActionKind.Spell, Soulbringer.Items.HudItems.KindOf(strike));

            Assert.True(Soulbringer.Interaction.HudActions.Run(s, flaming));
            // the sword is drawn first, as in the original
            for (int i = 0; i < 1200 && s.Combat.Hero.Casting == null; i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
            Assert.Equal("firesword", s.Combat.Hero.Weapon.Def.Name);
            SpellCast cast = s.Combat.Hero.Casting;
            Assert.Equal(0x129, cast.Action.Id);
            for (int i = 0; i < 2400 && !cast.Released; i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
            Assert.True(cast.Released);
            var enchant = Assert.Single(s.Combat.WeaponEnchantments);
            Assert.Equal(0x129, enchant.Spell);
            Assert.Equal(0, s.World.Mana);

            Fighter victim = s.Combat.Spawn("VICTIM", new Soulbringer.Formats.Text.CharacterProfile { Name = "victim" }, 2800, 2000, 0);
            victim.Hp = victim.HpMax = 1000; victim.Ai = FighterAi.None;
            for (int i = 0; i < 120 && s.Combat.Hero.Busy(); i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
            s.Combat.SelectTarget(victim);
            Assert.True(Soulbringer.Interaction.HudActions.Run(s, strike));
            cast = s.Combat.Hero.Casting;
            Assert.NotNull(cast);
            Assert.Equal(0x122, cast.Action.Id);
            for (int i = 0; i < 2400 && !cast.Released; i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
            Assert.True(cast.Released);
            Assert.NotEmpty(s.Combat.MagicProjectiles);   // the fire bolt is on its way

            // without the sword: refused
            s.World.Player.Remove("firesword", 0);
            for (int i = 0; i < 120 && s.Combat.Hero.Busy(); i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
            Assert.False(Soulbringer.Interaction.HudActions.Run(s, flaming));
        }

        [Theory]
        [InlineData(0x10d)] [InlineData(0x130)] [InlineData(0x133)]
        public void DetectionAndStormCeaseUse165UnitHandEmitters(int id)
        {
            if (GameFileSystem.FromEnvironment() == null) return;
            PlaySession s = Session();
            s.Script = new Soulbringer.Scripting.ScriptWorld(s);
            s.Script.Weather = new Soulbringer.Atmosphere.Weather(); s.CurrentRegion = 0;
            Assert.True(s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, id), Target = s.Combat.Hero }));
            var emitter = Assert.Single(s.Combat.UtilityEmitters);
            Assert.Equal(165, emitter.Remaining);
            s.Combat.TickUtilityForTest(5);
            Assert.NotEmpty(s.Combat.Particles.Particles);
            if (id == 0x10d) Assert.Equal(2, s.Script.Weather.RegionEnabled[0]);
            else {
                var p = Assert.Single(s.Combat.Particles.Particles);
                Assert.Equal(89, p.Definition.Page); Assert.Equal(7, p.Definition.Frames);
                Assert.Equal(330, p.Definition.Lifetime); Assert.Equal(0.2f, p.Definition.FrameRate);
            }
            s.Combat.TickUtilityForTest(161);
            Assert.Empty(s.Combat.UtilityEmitters);
        }
        [GameDataFact]
        public void SpotItemMakesUpTo64SevenFrameSparklesWithoutIdentifyingTheItem()
        {
            PlaySession s = Session(); s.World.MapItems.Clear();
            s.OriginalSpotItem = true;
            var item = new Soulbringer.Items.Item { Level = "eriv", X = 2000, Y = 2000, Flags = 0 };
            s.World.MapItems.Add(item); s.Combat.NumberRangeCells = 1;
            s.Camera.Target = new Soulbringer.Maths.Vec3(2048, 2048, 0);
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x11b) });
            Assert.InRange(s.Combat.Particles.Particles.Count, 1, 64);
            Assert.Equal(0, item.Flags);
            Assert.All(s.Combat.Particles.Particles, p => {
                Assert.Equal(89, p.Definition.Page); Assert.Equal(140, p.Definition.Lifetime);
                Assert.Equal(0.05f, p.Definition.FrameRate); Assert.InRange(p.X, 1872, 2127);
            });
        }
        // NF-045 (docs/new-features.md)
        [GameDataFact]
        public void SpotItemMarksTheItemsWithTheirOwnStarForTenSeconds()
        {
            PlaySession s = Session(); s.World.MapItems.Clear();
            var item = new Soulbringer.Items.Item { Level = "eriv", X = 2000, Y = 2000, Flags = 0 };
            s.World.MapItems.Add(item);
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x11b) });
            Assert.True(s.Sparkles.Spotting);
            Assert.Empty(s.Combat.Particles.Particles);   // not the original's 64 sparks as well
            Assert.Equal(0, item.Flags);

            // Ten seconds of the running game, not of the 1.5 times faster game clock.
            int ticks = 0;
            while (s.Sparkles.Spotting && ticks < 1200) { s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput()); ticks++; }
            Assert.InRange(ticks * PlaySession.TickSeconds, 9.9f, 10.1f);
        }

        [GameDataFact]
        public void ALoadedGameDoesNotKeepSpottingItems()
        {
            PlaySession s = Session();
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x11b) });
            s.Combat.ClearUtilityEffects();
            Assert.False(s.Sparkles.Spotting);
        }

        [GameDataFact]
        public void RestInPeaceWaits45SecondsOnlyForHostileUndeadAndUsesCasterBox()
        {
            PlaySession s = Session();
            Fighter victim = s.Combat.Spawn("UNDEAD", new Soulbringer.Formats.Text.CharacterProfile { Name = "undead" }, 2400, 2000, 0);
            victim.Profile.Ints[7] = 1; victim.Ai = FighterAi.None;
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x10c), Target = victim });
            Assert.Equal(45, victim.UtilityWaitSeconds);
            var emitter = Assert.Single(s.Combat.Particles.ReleaseEmitters);
            Assert.Same(s.Combat.Hero, emitter.Owner); Assert.Same(victim, emitter.ParticleOwner);
            Assert.Equal(990, emitter.Remaining); Assert.Equal(0.2f, emitter.Rate);
            Assert.Contains(s.Sounds, sound => sound.Index == 0x2fd);
        }
        [GameDataFact]
        public void LeechEmitsNine330UnitSpiritSparksOver99Units()
        {
            PlaySession s = Session();
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x145), Target = s.Combat.Hero });
            Assert.Equal(99, Assert.Single(s.Combat.UtilityEmitters).Remaining);
            s.Combat.TickUtilityForTest(90);
            Assert.Equal(9, s.Combat.LeechMissiles.Count);
            Assert.All(s.Combat.LeechMissiles, m => {
                Assert.Equal(330, m.Body.Lifetime); Assert.Equal(150, m.Body.TargetHeight);
                Assert.Equal(176, m.Sprite.Definition.U); Assert.Equal(91, m.Sprite.Definition.Page);
                Assert.InRange(m.Body.Vx, -20, 20);
            });
        }
        [Theory]
        [InlineData(0x129)] [InlineData(0x13c)]
        public void WeaponEnchantmentHitUsesOriginalFireFifteenOrPoisonTwoFor330Units(int id)
        {
            if (GameFileSystem.FromEnvironment() == null) return;
            PlaySession s = Session(); s.Combat.BypassArmour = true;
            Fighter victim = s.Combat.Spawn("VICTIM", new Soulbringer.Formats.Text.CharacterProfile { Name = "victim" }, 2400, 2000, 0);
            victim.Hp = victim.HpMax = 1000; victim.Ai = FighterAi.None;
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, id), Target = s.Combat.Hero });
            s.Combat.WeaponEnchantHitForTest(s.Combat.Hero, victim);
            if (id == 0x129) Assert.Equal(985, victim.Hp);
            else {
                var effect = Assert.Single(s.Combat.ObjectEffects);
                Assert.Equal(2, effect.Amount); Assert.Equal(330, effect.Timer); Assert.Same(victim, effect.Target);
            }
        }
        [GameDataFact]
        public void LeechDrains25SpiritThenRestores25ToReturnCollisionBody()
        {
            PlaySession s = Session(); s.Combat.BypassArmour = true;
            Fighter victim = s.Combat.Spawn("DRAIN", new Soulbringer.Formats.Text.CharacterProfile { Name = "drain" }, 2400, 2000, 0);
            victim.Hp = victim.HpMax = 1000; victim.Ai = FighterAi.None;
            s.Combat.Hero.Hp = s.World.Hp = 50;
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x145), Target = victim });
            s.Combat.TickUtilityForTest(10);
            var m = Assert.Single(s.Combat.LeechMissiles);
            m.Body.X = victim.Mover.X; m.Body.Y = victim.Mover.Y; m.Body.Height = 100;
            s.Combat.TickUtilityForTest(0);
            Assert.Equal(975, victim.Hp); Assert.True(m.Returning);
            Assert.Equal(s.Hero.X, m.Body.TargetX); Assert.Equal(192, m.Sprite.Definition.U);
            m.Body.X = s.Hero.X; m.Body.Y = s.Hero.Y; m.Body.Height = 100;
            s.Combat.TickUtilityForTest(0);
            Assert.Equal(75, s.World.Hp); Assert.Empty(s.Combat.LeechMissiles);
        }
        [GameDataFact]
        public void ElementalShieldSnapshotsCasterAffinitiesAndRecastRefreshesWithoutStacking()
        {
            PlaySession s = Session();
            s.World.ElementShares[0] = 0.4f;
            Release(s, 0x115, s.Combat.Hero);
            var m = Assert.Single(s.World.Player.Stats.Modifiers);
            Assert.Equal("auto4", Soulbringer.Formats.Save.SaveBytes.GetString(m.Raw, 0x38, 16));
            Assert.Equal(0.1f, BitConverter.ToSingle(m.Raw, 0x2c));
            Assert.Equal(1980f, BitConverter.ToSingle(m.Raw, 0x48));
            BitConverter.TryWriteBytes(new Span<byte>(m.Raw, 0x48, 4), 1f);
            s.World.ElementShares[0] = 0.8f;
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, 0x115), Target = s.Combat.Hero });
            Assert.Single(s.World.Player.Stats.Modifiers);
            Assert.Equal(0.1f, BitConverter.ToSingle(m.Raw, 0x2c));
            Assert.Equal(1980f, BitConverter.ToSingle(m.Raw, 0x48));
            Assert.Equal(10, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x56e520).Count);
            Assert.All(s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x56e520), p => Assert.Equal(1000, p.Definition.Lifetime));
        }
        [GameDataFact]
        public void ElementalShieldOriginalTagOnlyRefreshKeepsTheFirstRecipient()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("SHIELDED", new Soulbringer.Formats.Text.CharacterProfile { Name = "shielded" }, 3000, 3000, 0);
            var cast = new SpellCast { Action = Spell(s, 0x115), Target = npc };
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, cast);
            var modifier = Assert.Single(npc.SpellModifiers);
            BitConverter.TryWriteBytes(new Span<byte>(modifier.Raw, 0x48, 4), 1f);
            cast.Target = s.Combat.Hero;
            s.Combat.ReleaseUtilityForTest(s.Combat.Hero, cast);
            Assert.Empty(s.World.Player.Stats.Modifiers);
            Assert.Single(npc.SpellModifiers);
            Assert.Equal(1980f, BitConverter.ToSingle(modifier.Raw, 0x48));
        }
        [GameDataFact]
        public void WeaponEnchantsAreIndependentCasterOwnedAndLast1980Units()
        {
            foreach (int id in new[] { 0x129, 0x13c }) {
                PlaySession s = Session();
                Release(s, id, s.Combat.Hero);
                var enchant = Assert.Single(s.Combat.WeaponEnchantments);
                Assert.Same(s.Combat.Hero, enchant.Owner); Assert.Equal(id, enchant.Spell);
                Assert.Equal(1980, enchant.Remaining);
                var emitter = Assert.Single(s.Combat.Particles.ReleaseEmitters);
                Assert.Equal(2, emitter.Behaviour); Assert.Equal(0.4f, emitter.Rate); Assert.Equal(1980, emitter.Remaining);
                s.Combat.Think(90);
                Assert.Empty(s.Combat.WeaponEnchantments);
            }
        }
        [GameDataFact]
        public void RegenerateCanBeReleasedByNpcWithoutChargingHeroMana()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("HEALER", new Soulbringer.Formats.Text.CharacterProfile { Name = "healer" }, 3000, 3000, 0);
            npc.Ai = FighterAi.None; npc.Hp = 10; npc.HpMax = 100;
            Assert.True(s.Combat.StartSpell(npc, Spell(s, 0x119), npc, 0, 0));
            var cast = npc.Casting;
            for (int i = 0; i < 2400 && !cast.Released; i++) s.Combat.Think(1f / 60);
            Assert.True(cast.Released);
            Assert.Same(npc, Assert.Single(s.Combat.ObjectEffects).Target);
            Assert.Equal(10000, s.World.Mana);
        }
        [GameDataFact]
        public void UtilityConstantsMatchOriginalImageData()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint[] addresses = { 0x3676a38, 0x3676a40, 0x3676864, 0x3676868, 0x367698c, 0x3686930, 0x3676970, 0x3676978, 0x3676980, 0x3676988, 0x36769a4, 0x36769ac, 0x36768d0, 0x36768e0, 0x3676840, 0x36770cc };
                float[] expected = { 0.2f, 0.2f, 30, 0.2f, 0.1f, 25, 0.5f, 0.5f, 0.5f, 990, 0.5f, 1980, 0.4f, 0.4f, 0.25f, 330 };
                for (int i = 0; i < addresses.Length; i++) {
                    bool found = false;
                    foreach (var section in pe.PEHeaders.SectionHeaders) {
                        uint rva = addresses[i] - 0x400000;
                        if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                        Assert.Equal(expected[i], BitConverter.ToSingle(image, (int)(section.PointerToRawData + rva - section.VirtualAddress)));
                        found = true; break;
                    }
                    Assert.True(found);
                }
            }
        }
        [GameDataFact]
        public void RegenerateQueuesFiveHealthPerSecondFor1980UnitsAndHasEarthReleaseSparks()
        {
            PlaySession s = Session();
            s.Combat.Hero.Hp = s.World.Hp = 1; s.Combat.Hero.HpMax = 100;
            Release(s, 0x119, s.Combat.Hero);
            ObjectEffect effect = Assert.Single(s.Combat.ObjectEffects);
            Assert.Equal(-5, effect.Amount); Assert.Equal(1980, effect.Timer); Assert.Equal(0, effect.Kind);
            var emitter = Assert.Single(s.Combat.Particles.ReleaseEmitters);
            Assert.Equal(100, emitter.Remaining); Assert.Equal(0.5f, emitter.Rate);
            s.Combat.Think(1.01f);
            Assert.Equal(6, s.World.Hp);
        }
        [GameDataFact]
        public void CauteriseAppliesFiftyFireThenQueuesHealingTowardHalfMaximum()
        {
            PlaySession s = Session();
            s.Combat.BypassArmour = true;
            s.Combat.Hero.Hp = s.World.Hp = 200; s.World.Player.Stats.Base[2] = 100;
            s.Combat.Hero.HpMax = s.World.HpMax = 1000;
            Release(s, 0x120, s.Combat.Hero);
            Assert.Equal(150, s.World.Hp);
            ObjectEffect e = Assert.Single(s.Combat.ObjectEffects);
            Assert.Equal(-(s.World.HpMax / 2 - 150) / 15, e.Amount); Assert.Equal(990, e.Timer); Assert.Equal(0, e.Kind);
            Assert.Equal(2, s.Combat.Particles.ReleaseEmitters.Count);
        }
        [GameDataFact]
        public void CurePreservesOriginalUnconditionalRemovalIncludingUnrelatedAndHealingEntries()
        {
            PlaySession s = Session();
            s.Combat.OriginalCureEmptiesQueue = true; // OB-008 off
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            s.Combat.QueueObjectEffect(npc, 2, 10000, 2);
            s.Combat.QueueObjectEffect(s.Combat.Hero, -5, 10000, 2);
            s.Combat.QueueObjectEffect(s.Combat.Hero, 2, 10000, 2);
            Release(s, 0x146, s.Combat.Hero);
            Assert.Empty(s.Combat.ObjectEffects);
            Assert.Equal(3, Assert.Single(s.Combat.Particles.ReleaseEmitters).Spark);
        }

        [GameDataFact]
        public void OB008CureSpellRemovesOnlyTheTargetsPoison()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            s.Combat.QueueObjectEffect(npc, 2, 10000, 2);
            s.Combat.QueueObjectEffect(s.Combat.Hero, -5, 10000, 2);
            s.Combat.QueueObjectEffect(s.Combat.Hero, 2, 10000, 2);
            Release(s, 0x146, s.Combat.Hero);
            Assert.Equal(2, s.Combat.ObjectEffects.Count);
            Assert.Contains(s.Combat.ObjectEffects, e => e.Target == npc && e.Amount == 2);
            Assert.Contains(s.Combat.ObjectEffects, e => e.Target.IsHero && e.Amount == -5);
        }
    }
}
