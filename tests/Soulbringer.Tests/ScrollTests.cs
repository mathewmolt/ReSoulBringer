// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class ScrollTests
    {
        static PlaySession Session(string level = "eriv")
        {
            var fs = GameFileSystem.FromEnvironment();
            var s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            s.Combat.Npcs.Clear();
            s.World.Mana = 0; s.World.Player.Stats.Base[4] = 0;
            return s;
        }
        static ActionDef Action(PlaySession s, int id)
        {
            foreach (var a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing action " + id);
        }
        static void TickCast(PlaySession s, int ticks = 600)
        {
            for (int i = 0; i < ticks; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
            }
        }
        static void Give(PlaySession s, int id, int count = 1)
        {
            s.World.Player.Backpack[0] = Item.Create(s.Items.Find(Action(s, id).Item), "", count);
        }

        [GameDataFact]
        public void EveryShippedReadActionHasAnEffectAndActualItem()
        {
            var s = Session(); int count = 0;
            foreach (ActionDef a in s.Items.Actions.All) {
                if (a.LabelKey != "act100") continue;
                count++;
                Assert.NotNull(s.Items.Find(a.Item));
                Assert.True(ScrollUse.Supported(a.Id), a.Item);
                Assert.Equal(HudActionKind.Scroll, HudItems.KindOf(a));
                Assert.Equal(0, a.Cost);
                if (a.Id < 65 && a.Id != 50) Assert.InRange(ScrollUse.Spell(a.Id), 256, 332);
            }
            Assert.Equal(13, count);
            foreach (ItemDef d in s.Items.Defs.All) {
                if (!d.Name.StartsWith("mscroll_") && d.Name != "mortan_scroll" && d.Name != "bart_scroll") continue;
                Assert.Single(s.Items.Actions.ForItem(d.Name));
            }
        }

        [GameDataFact]
        public void GenericScrollReleasesOnceConsumesOneWithoutManaLearningOrSchoolXp()
        {
            foreach (int id in new[] { 47, 48, 50, 51, 53, 54 }) {
                var s = Session(); Give(s, id, 2);
                float[] wheel = (float[])s.World.ElementShares.Clone();
                Assert.True(HudActions.Run(s, Action(s, id)));
                Assert.Equal(2, s.World.Player.Count(Action(s, id).Item));
                TickCast(s);
                Assert.True(1 == s.World.Player.Count(Action(s, id).Item), "Scroll " + id + " count " + s.World.Player.Count(Action(s, id).Item));
                Assert.Equal(0, s.World.Mana);
                Assert.Equal(wheel, s.World.ElementShares);
                if (id == 48 || id == 51 || id == 53 || id == 54) {
                    var modifier = Assert.Single(s.World.Player.Stats.Modifiers);
                    if (id == 48) Assert.Equal(25, modifier.Attr(1));
                    if (id == 51) Assert.Equal(25, modifier.Attr(3));
                    if (id == 54) Assert.Equal(20, modifier.Attr(0));
                    if (id == 53) for (int k = 0; k < 4; k++) Assert.Equal(25, modifier.Armour(k));
                }
                if (id == 47) Assert.Equal(16, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x402540).Count);
                if (id == 50) Assert.Contains(s.Combat.Particles.Particles, p => p.Definition.Address == 0x4ea7e0);
            }
        }

        // was: 0x403930 -> 0x406dec -> fx_pool10k_spawn_at_object (0x5b444c): the Shield spell's orbiter, 1000 units,
        // once per reading (a refresh of the modifier draws another).
        [GameDataFact]
        public void ShieldScrollDrawsTheShieldSpellsOrbiter()
        {
            var s = Session(); Give(s, 53, 2);
            for (int read = 1; read <= 2; read++) {
                Assert.True(HudActions.Run(s, Action(s, 53)));
                for (int i = 0; i < 600 && s.World.Player.Count("mscroll_shield") > 2 - read; i++) TickCast(s, 1);
                Assert.Equal(2 - read, s.World.Player.Count("mscroll_shield"));
                var orbs = s.Combat.Particles.Particles.FindAll(p => p.Definition == Soulbringer.Fx.ParticleSystem.ShieldOrb);
                Assert.Equal(read, orbs.Count);
                Assert.All(orbs, p => Assert.Same(s.Combat.Hero, p.Owner));
                Assert.Single(s.World.Player.Stats.Modifiers);
                Assert.Contains(s.Combat.Particles.Emitters, e => e.GroundBox);   // the read sparks as well
                for (int i = 0; i < 600 && s.Combat.Hero.Busy(); i++) TickCast(s, 1);
            }
            s.Combat.Particles.Update(1, s.Ground);
            var orb = s.Combat.Particles.Particles.Find(p => p.Definition == Soulbringer.Fx.ParticleSystem.ShieldOrb);
            double dx = orb.X - s.Hero.X, dy = orb.Y - s.Hero.Y;
            Assert.Equal(50, Math.Sqrt(dx * dx + dy * dy), 1);
            Assert.Contains(s.Combat.Particles.Particles, p => p.Definition.Address == 0x541f4c);   // its trail
        }

        // was: 0x406c7c / 0x406b0c / 0x40502c: fx_spawn_particle_typed behaviour 3 / 1 / 9, rate .4, timer 1980, the
        // emitters of the Haste, Rage and Strength spells.
        [GameDataFact]
        public void HasteRageAndStrengthScrollsDrawTheirSpellsRisingSparks()
        {
            foreach (int id in new[] { 48, 51, 54 }) {
                var s = Session(); Give(s, id);
                Assert.True(HudActions.Run(s, Action(s, id)));
                TickCast(s);
                var e = Assert.Single(s.Combat.Particles.ReleaseEmitters);
                Assert.Same(s.Combat.Hero, e.Owner);
                Assert.Equal(id == 48 ? 3 : id == 51 ? 1 : 9, e.Behaviour);
                Assert.Equal(Soulbringer.Fx.ParticleSystem.SparkRising, e.Spark);
                Assert.Equal(0.4f, e.Rate);
                Assert.InRange(e.Remaining, 1000, 1980);
            }
        }

        [GameDataFact]
        public void TargetedScrollWaitsForAimAndRechecksPossessionAtRelease()
        {
            var s = Session(); Give(s, 46);
            Assert.True(HudActions.Run(s, Action(s, 46)));
            Assert.NotNull(s.Combat.PendingSpell);
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 500, s.Hero.Y));
            s.World.Player.Remove("mscroll_fireball", 1);
            TickCast(s);
            Assert.Empty(s.Combat.MagicProjectiles);
            Assert.Equal(0, s.World.Mana);
            Assert.False(HudActions.Run(s, Action(s, 46)));
        }

        [GameDataFact]
        public void FireballAndLightningRetainObjectTargetAndConsumeAtRelease()
        {
            foreach (int id in new[] { 46, 49 }) {
                var s = Session(); Give(s, id);
                var profile = s.Combat.FindProfile("Mbrigand_Wuss");
                Fighter target = s.Combat.Spawn("TARGET", profile, s.Hero.X + 800, s.Hero.Y, 0);
                s.Combat.Hero.Target = target;
                Assert.True(HudActions.Run(s, Action(s, id)));
                Assert.Same(target, s.Combat.Hero.Casting.Target);
                for (int i = 0; i < 600 && s.World.Player.Count(Action(s, id).Item) > 0; i++) TickCast(s, 1);
                Assert.Equal(0, s.World.Player.Count(Action(s, id).Item));
                Assert.Equal(0, s.World.Mana);
                if (id == 46) Assert.Contains(s.Combat.MagicProjectiles, p => p.ActionId == 0x121);
                else Assert.Contains(s.Sounds, sound => sound.Index == 0x12);
            }
        }

        [GameDataFact]
        public void CursorAimedLightningSnapshotsGroundInsteadOfPayingObjectDamage()
        {
            var s = Session(); Give(s, 49);
            Fighter target = s.Combat.Spawn("TARGET", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 800, s.Hero.Y, 0);
            Assert.True(HudActions.Run(s, Action(s, 49)));
            Assert.True(s.Combat.HeroAimSpell(target, 0, 0));
            Assert.Null(s.Combat.Hero.Casting.Target);
            Assert.Equal(target.Mover.X, s.Combat.Hero.Casting.X);
            int hp = target.Hp;
            TickCast(s);
            Assert.Equal(hp, target.Hp);
            Assert.Equal(0, s.World.Player.Count("mscroll_lgtning"));
        }

        [GameDataFact]
        public void BanishAndRepelRequireTheAuthoredTargetClassAndConsumeOnce()
        {
            foreach (int id in new[] { 45, 52 }) {
                var s = Session(); Give(s, id);
                Fighter human = s.Combat.Spawn("HUMAN", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 800, s.Hero.Y, 0);
                Fighter undead = s.Combat.Spawn("UNDEAD", s.Combat.FindProfile("rundead_skel1"), s.Hero.X + 300, s.Hero.Y, 0);
                Assert.True(HudActions.Run(s, Action(s, id)));
                Assert.False(s.Combat.HeroAimSpell(human, 0, 0));
                Assert.NotNull(s.Combat.PendingSpell);
                Assert.True(s.Combat.HeroAimSpell(undead, 0, 0));
                for (int i = 0; i < 600 && s.World.Player.Count(Action(s, id).Item) > 0; i++) TickCast(s, 1);
                Assert.Equal(0, s.World.Player.Count(Action(s, id).Item));
                if (id == 45) {
                    Assert.Single(s.Combat.ScrollBanishEmitters);
                    s.Combat.BypassArmour = true;
                    undead.Hp = 1000;
                    TickCast(s, 36);
                    Assert.True(undead.Hp < 1000);
                } else {
                    Assert.Equal(4, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x56ddf0).Count);
                    // Shipped callback checks spell 0x124 (human mask), despite the scroll target mask.
                    // Preserve that original mismatch: the spiral frightens a human, not this undead.
                    s.Hero.X = human.Mover.X - 100; s.Hero.Y = human.Mover.Y;
                    foreach (var p in s.Combat.Particles.Particles) {
                        if (p.Definition.Address != 0x56ddf0) continue;
                        p.OrbitTime = 25; p.X = human.Mover.X; p.Y = human.Mover.Y;
                    }
                    TickCast(s, 1);
                    Assert.True(human.ScrollFearSeconds > 0);
                    Assert.Equal(0, undead.ScrollFearSeconds);
                    Assert.Contains(s.Sounds, sound => sound.Index == 0x2fe);
                }
            }
        }

        // Each blow of these spreads its element's ring over the ground: Banish / Purify Spirit (seen in the original on
        // 2026-12-30), Fireball Fire, Lightning Air. The numbers are the ring's column on page 91.
        [GameDataTheory]
        [InlineData("mscroll_banish", 213)]
        [InlineData("mscroll_fireball", 219)]
        [InlineData("mscroll_lgtning", 231)]
        public void TheBlowOfAScrollSpreadsItsElementsRing(string scroll, int ring)
        {
            var s = Session();
            s.World.Player.Give(Item.Create(s.Items.Find(scroll), "", 1));
            Fighter undead = s.Combat.Spawn("UNDEAD", s.Combat.FindProfile("rundead_skel1"), s.Hero.X + 300, s.Hero.Y, 0);
            undead.Hp = undead.HpMax = 5000;
            Assert.True(HudActions.Run(s, s.Items.Actions.ForItem(scroll)[0]));
            if (s.Combat.PendingSpell != null)
                Assert.True(s.Combat.HeroAimSpell(undead, 0, 0));
            s.Combat.Hero.Casting.Target = undead;   // the cursor's lightning strikes the ground; at a target it also hurts
            for (int i = 0; i < 1200 && undead.Hp == 5000; i++)
                TickCast(s, 1);
            Assert.True(undead.Hp < 5000);
            Assert.True(s.Combat.SpiderEffects.FindAll(e => e.RingU == ring).Count >= 32);
        }

        [GameDataFact]
        public void ScrollCanBeReadFromNestedBagAndDeadHeroCannotRead()
        {
            var s = Session(); Give(s, 54, 2);
            Item scroll = s.World.Player.Backpack[0];
            Item bag = Item.Create(s.Items.Find("sack2"), "", 1);
            WorldObjectList.AddToContainer(bag, scroll);
            s.World.Player.Backpack[0] = bag;
            s.World.Hp = s.Combat.Hero.Hp = 0;
            Assert.False(HudActions.Run(s, Action(s, 54)));
            s.World.Hp = s.Combat.Hero.Hp = 100;
            Assert.True(HudActions.Run(s, Action(s, 54))); TickCast(s);
            Assert.Equal(1, s.World.Player.Count("mscroll_strength"));
            Assert.Single(s.World.Player.Stats.Modifiers);
        }

        [GameDataFact]
        public void FireballExplosionUsesOriginalRadiusAndCanHitCaster()
        {
            var s = Session(); s.Collision = null; s.Combat.BypassArmour = true;
            s.Hero.X = 3000; s.Hero.Y = 3000; s.World.Hp = s.Combat.Hero.Hp = 1000;
            var profile = s.Combat.FindProfile("Mbrigand_Wuss");
            Fighter target = s.Combat.Spawn("TARGET", profile, 3100, 3000, 0);
            Fighter outside = s.Combat.Spawn("OUTSIDE", profile, 3512, 3000, 0);
            target.Hp = outside.Hp = 1000;
            s.Combat.MagicProjectiles.Add(new Soulbringer.Magic.MagicProjectile {
                ActionId = 0x121, Owner = s.Combat.Hero, X = 3000, Y = 3000,
                Height = s.Ground.GroundHeight(3000, 3000) - 1 });
            TickCast(s, 1);
            Assert.Equal(900, s.World.Hp);
            Assert.Equal(900, target.Hp);
            Assert.Equal(1000, outside.Hp);
            Assert.Contains(s.Sounds, sound => sound.Index == 0x309);
            Assert.Equal(32, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x56ed94).Count);
        }

        [GameDataFact]
        public void ReadSparksUseOriginalDescriptorAndLevelChangeClearsTransientScrollEffects()
        {
            var s = Session();
            s.Combat.Particles.ScrollRead(s.Combat.Hero);
            s.Combat.Particles.Update(2, s.Ground);
            var p = Assert.Single(s.Combat.Particles.Particles);
            Assert.Equal(50, p.Size); Assert.Equal(1, p.Vz);
            Assert.Equal(0.4f, p.Definition.Gravity);
            Assert.Equal(91, p.Definition.Page); Assert.Equal(48, p.Definition.V);
            Assert.True(p.Definition.Oriented);
            s.Combat.Particles.Fireflies(s.Combat.Hero, s.Ground, s.Level.Map.Width, s.Level.Map.Height);
            s.EnterLevel(s.Level, s.Objects, null);
            Assert.Empty(s.Combat.Particles.Particles);
            Assert.Empty(s.Combat.Particles.Emitters);
        }

        [GameDataFact]
        public void QuestReadsPostOriginalMessagesAndScriptsOwnConsumption()
        {
            foreach (int id in new[] { 65, 66, 67 }) {
                var s = Session(); new ScriptWorld(s); Give(s, id);
                Assert.True(HudActions.Run(s, Action(s, id)));
                TickCast(s);
                if (id == 65) {
                    Assert.True(s.World.Flags.Has("gg_TELEPORT_TALEN"));
                    Assert.Equal(0, s.World.Player.Count("talendrah"));
                } else {
                    Assert.Contains(id == 66 ? "MORTAN_TEL_SCROLL" : "BART_SCROLL_ON_FAITHSTONE", s.Script.Engine.Messages.Queue);
                    Assert.Equal(1, s.World.Player.Count(Action(s, id).Item));
                }
            }
        }

        [GameDataFact]
        public void MortanReadActivatesShippedPortalAndSurvivesOriginalSaveRoundTrip()
        {
            var s = Session("stemptop");
            var script = new ScriptWorld(s); script.EnterLevel(); script.Engine.DropRunning();
            Give(s, 66);
            // Outside the deliberately misspelled area the read has FX but no activation/consumption.
            s.Teleport(1000, 1000, 0);
            Assert.True(HudActions.Run(s, Action(s, 66))); TickCast(s);
            for (int i = 0; i < 10; i++) script.Tick(.03f, .045f);
            Assert.False(s.World.Flags.Has("gt_MORTAN_TEL_ENABLED"));
            Assert.Equal(1, s.World.Player.Count("mortan_scroll"));
            PointRecord centre = PointRecord.Find(s.Objects.Spos, "pTEL_CENTRE");
            s.Teleport(centre.X + centre.W / 2, centre.Y + centre.H / 2, 0);
            script.Engine.RunBlock(script.Engine.FindVig("TeleportGlows"));
            Assert.Contains(s.World.GlowFountains.Emitters, e => e.Colour == Soulbringer.Fx.GlowColour.Blue);
            Assert.True(HudActions.Run(s, Action(s, 66))); TickCast(s);
            script.Engine.Skipping = true;
            for (int i = 0; i < 600; i++) script.Tick(.03f, .045f);
            Assert.True(s.World.Flags.Has("gt_MORTAN_TEL_ENABLED"));
            Assert.Equal(0, s.World.Player.Count("mortan_scroll"));
            Assert.Equal("t_SB_BOTTOM_IN", PointRecord.Find(s.Objects.Tele, "ST_BOTTOM_OUT").Message);
            Assert.Contains(s.World.GlowFountains.Emitters, e => e.Colour == Soulbringer.Fx.GlowColour.White);

            s.SyncWorld();
            var files = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            OriginalSave.Apply(s.World, files, s.Level.MapBaseName);
            var w = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), s.Items, w);
            Assert.True(w.Flags.Has("gt_MORTAN_TEL_ENABLED"));
            Assert.Equal(0, w.Player.Count("mortan_scroll"));
            var loaded = Session("stemptop"); loaded.LoadWorld(w);
            var restored = new ScriptWorld(loaded); restored.EnterLevel(); restored.Engine.DropRunning();
            PointRecord portal = PointRecord.Find(loaded.Objects.Tele, "ST_BOTTOM_OUT");
            loaded.UseTeleMessage(portal.Message);
            Assert.Equal("stemple", loaded.PendingLevel);
            Assert.Equal("SB_BOTTOM_IN", loaded.PendingPoint);
            loaded.EnterPendingLevel(GameFileSystem.FromEnvironment());
            Assert.Equal("stemple", loaded.Level.Directory);
            Assert.True(loaded.World.Flags.Has("gt_MORTAN_TEL_ENABLED"));
        }
    }
}
