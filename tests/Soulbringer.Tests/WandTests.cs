// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The wands (actions 55..59): docs/mechanics/scrolls.md, "Wands".
    public class WandTests
    {
        static PlaySession Session()
        {
            var fs = GameFileSystem.FromEnvironment();
            var s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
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
        // Up to the clip's release (S_ frame), and a tick after it.
        static void TickToRelease(PlaySession s)
        {
            for (int i = 0; i < 600 && s.Combat.Hero.Casting != null && !s.Combat.Hero.Casting.Released; i++) TickCast(s, 1);
            Assert.True(s.Combat.Hero.Casting == null || s.Combat.Hero.Casting.Released);
        }
        static Item Give(PlaySession s, int id, int charges = -1)
        {
            Item it = Item.Create(s.Items.Find(Action(s, id).Item), "", 1);
            if (charges >= 0) it.Charges = charges;
            s.World.Player.Backpack[0] = it;
            return it;
        }
        static Item FindWand(PlaySession s, string name)
        {
            return WandUse.FindFirst(s.World.Player, name);
        }

        [GameDataFact]
        public void EveryShippedWandIsUsableWithChargesNoManaAndTheOriginalHandler()
        {
            var s = Session();
            var seen = new List<string>();
            foreach (ItemDef d in s.Items.Defs.All) {
                if (!d.Name.StartsWith("wand_", StringComparison.OrdinalIgnoreCase)) continue;
                seen.Add(d.Name);
                Assert.True(d.MaxCharges > 0, d.Name + " has no charges");
                List<ActionDef> actions = s.Items.Actions.ForItem(d.Name);
                ActionDef a = Assert.Single(actions);
                Assert.True(WandUse.Supported(a.Id), d.Name);
                Assert.Equal(HudActionKind.Wand, HudItems.KindOf(a));
                Assert.Equal(0, a.Cost);
                Assert.Equal("MGOSF1", a.Anim);
                Assert.Equal(268, a.Word1C);
                Assert.Equal(a.Id == 57 ? 2 : 8, a.TargetMode);
                Assert.InRange(WandUse.Spell(a.Id), 0x100, 0x14c);
            }
            seen.Sort(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(new[] { "wand_banish", "wand_fireball", "wand_lightning", "wand_RIP", "wand_shards" }, seen.ToArray());
            for (int id = 55; id <= 59; id++) Assert.StartsWith("wand_", Action(s, id).Item);
        }

        [GameDataFact]
        public void FireballWandSpendsOneChargePerUseWithoutManaOrSchoolXp()
        {
            var s = Session();
            Item wand = Give(s, 55);
            int charges = wand.Charges;
            Assert.True(charges > 1);
            float[] wheel = (float[])s.World.ElementShares.Clone();
            Assert.True(HudActions.Run(s, Action(s, 55)));
            Assert.Same(Action(s, 55), s.Combat.PendingSpell);   // mode 8, nothing selected: the cursor is armed
            Assert.Equal(charges, wand.Charges);                  // selection spends nothing
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 600, s.Hero.Y));
            Assert.Equal(charges, wand.Charges);                  // nor does the start of the clip
            TickToRelease(s);
            Assert.Equal(charges - 1, wand.Charges);
            Assert.Equal(1, s.World.Player.Count("wand_fireball"));
            Assert.Equal(0, s.World.Mana);
            Assert.Equal(wheel, s.World.ElementShares);
            Assert.Contains(s.Combat.MagicProjectiles, p => p.ActionId == 0x121);
            Assert.Contains(s.Combat.Particles.ReleaseEmitters, e => e.Aura == Soulbringer.Fx.ParticleSystem.CauteriseSpark);
        }

        [GameDataFact]
        public void TheLastChargeConsumesTheWandAndAnEmptyCopyCannotCast()
        {
            var s = Session();
            Item wand = Give(s, 58, 1);
            Fighter target = s.Combat.Spawn("TARGET", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 800, s.Hero.Y, 0);
            s.Combat.Hero.Target = target;
            int hp = target.Hp;
            Assert.True(HudActions.Run(s, Action(s, 58)));
            Assert.Same(target, s.Combat.Hero.Casting.Target);   // a selected person keeps the object argument
            TickCast(s);
            Assert.True(target.Hp < hp, "the lightning wand's object target takes the 250 Air");
            Assert.Equal(0, s.World.Player.Count("wand_lightning"));
            Assert.Null(FindWand(s, "wand_lightning"));
            Assert.Contains(s.Sounds, sound => sound.Index == 0x12);

            // a copy with no charges left (spell_item_requirement_met): greyed and refused
            var s2 = Session();
            Give(s2, 58, 0);
            Assert.False(HudActions.Run(s2, Action(s2, 58)));
            Assert.False(s2.Combat.CanCast(s2.Combat.Hero, Action(s2, 58)));
            HudItems hud = new HudItems();
            hud.Select(s2.World.Player.Backpack[0], s2.World.Player, s2.Items, s2.World.Flags);
            Assert.True(Assert.Single(hud.Entries).Disabled);
            s2.World.Player.Backpack[0].Charges = 2;
            hud.Refresh(s2.World.Player, s2.Items, s2.World.Flags);
            Assert.False(Assert.Single(hud.Entries).Disabled);
        }

        [GameDataFact]
        public void SecondEmptyCopyInHandWrapsAsTheOriginalWord()
        {
            // obj_sub17c_dec_count_finish_on_zero (0x481604) decrements the copy taken in hand (the first one found),
            // though spell_can_cast passed on another, charged copy: the unsigned word wraps and nothing is consumed.
            var s = Session();
            Item empty = Give(s, 56, 0);
            Item charged = Item.Create(s.Items.Find("wand_shards"), "", 1);
            charged.Charges = 3;
            s.World.Player.Backpack[1] = charged;
            Assert.True(HudActions.Run(s, Action(s, 56)));
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 600, s.Hero.Y));
            Assert.Same(empty, s.Combat.Hero.Casting.InHand);
            TickToRelease(s);
            Assert.Equal(0xffff, empty.Charges);
            Assert.Equal(3, charged.Charges);
            Assert.Equal(2, s.World.Player.Count("wand_shards"));
            Assert.Equal(8, s.Combat.MagicProjectiles.FindAll(p => p.ActionId == 0x110).Count);
        }

        [GameDataFact]
        public void WandInABagIsFoundAndRechargedCountIsKept()
        {
            var s = Session();
            Item bag = Item.Create(s.Items.Find("sack"), "", 1);
            s.World.Player.Backpack[0] = bag;
            Item wand = Item.Create(s.Items.Find("wand_fireball"), "", 1);
            Assert.True(Inventory.AddInto(bag, wand));
            Assert.True(WandUse.HasCharged(s.World.Player, "wand_fireball"));
            Assert.Same(wand, WandUse.FindFirst(s.World.Player, "wand_fireball"));
            int charges = wand.Charges;
            Assert.True(HudActions.Run(s, Action(s, 55)));
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 600, s.Hero.Y));
            TickCast(s);
            Assert.Equal(charges - 1, wand.Charges);
        }

        [GameDataFact]
        public void BanishAndRipWandsNeedTheirSpellsTargetClass()
        {
            foreach (int id in new[] { 57, 59 }) {
                var s = Session();
                Item wand = Give(s, id);
                int charges = wand.Charges;
                Fighter human = s.Combat.Spawn("HUMAN", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 800, s.Hero.Y, 0);
                Fighter undead = s.Combat.Spawn("UNDEAD", s.Combat.FindProfile("rundead_skel1"), s.Hero.X + 300, s.Hero.Y, 0);
                undead.Good = false;
                s.Combat.Hero.Target = human;
                Assert.True(HudActions.Run(s, Action(s, id)));
                Assert.Null(s.Combat.Hero.Casting);                // a human is not a target: the cursor stays armed
                Assert.False(s.Combat.HeroAimSpell(human, 0, 0));
                if (id == 57) {
                    Assert.True(s.Combat.HeroAimSpell(undead, 0, 0));  // mode 2 keeps the person
                    Assert.Same(undead, s.Combat.Hero.Casting.Target);
                    TickToRelease(s);
                    Assert.Single(s.Combat.ScrollBanishEmitters);
                } else {
                    s.Combat.PendingSpell = null;
                    s.Combat.Hero.Target = undead;                     // mode 8: a selected person keeps the object
                    Assert.True(HudActions.Run(s, Action(s, id)));
                    Assert.Same(undead, s.Combat.Hero.Casting.Target);
                    TickCast(s);
                    Assert.True(undead.UtilityWaitSeconds > 0, "Rest in Peace stops the undead");
                }
                Assert.Equal(charges - 1, wand.Charges);
            }
        }
    }
}
