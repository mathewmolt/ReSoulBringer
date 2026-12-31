// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.World;

namespace Soulbringer.Combat
{
    // The hero's fighter <-> the save (docs/formats/savegame.md 6.1). GameObj +0x174 is the item in the hero's hand:
    // set while a weapon is drawn, -1 when sheathed (every sample has +0x178 equal to it).
    public static class HeroRestore
    {
        // A loaded world: the fighter of the previous game (dead, mid-attack, other weapon) is reset to the save's hero:
        // alive with its hp, the held item drawn (or empty hands), no queue, no action playing.
        public static void Apply(CombatSystem c, WorldState w)
        {
            if (c == null || c.Hero == null)
                return;
            Fighter f = c.Hero;
            f.Dead = false;
            f.Damaged = false;
            f.Queue.Clear();
            c.HeroComboStop();
            f.Current = null;
            f.Ranged = null;
            f.Casting = null;
            c.PendingSpell = null;
            c.MagicProjectiles.Clear();
            c.KrakenMissiles.Clear();
            c.ThrownChains.Clear();
            c.ClearScrollEffects();
            c.ClearUtilityEffects();
            c.Particles = new Soulbringer.Fx.ParticleSystem(); // no emitter may retain a person from the replaced world
            c.PendingRanged = null;
            c.Projectiles.Clear();
            c.Numbers.Active.Clear();
            f.CurrentHit = false;
            f.Drawing = f.Undrawing = f.Reacting = false;
            f.Target = null;
            f.Frozen = false;
            Soulbringer.Scripting.ScriptWorld.SetPersonFlags(f, w.HeroFlags);   // absent flags are cleared
            f.Actor = null;
            f.SavedControl = null;
            f.Cooldown = 0;
            f.SpellModifiers.Clear();
            c.ImportObjectEffects(w.ObjectEffectQueue);
            System.Array.Clear(f.AbilityNext);
            f.SlideX = f.SlideY = 0;
            f.TipReach = -1;
            c.SpiderEffects.Clear();
            f.Mover.Speed = 0;
            f.Mover.State = Soulbringer.Actors.MoveState.Idle;
            f.Mover.Running = f.Mover.Blocked = false;
            f.Flinch = 0;
            f.SlideLeft = 0;
            f.SpacingWaited = 0;
            f.Hp = w.Hp;
            f.HpMax = w.HpMax;
            if (f.Anim != null)
            {
                f.Anim.ResetForWorld();
            }
            Item held = w.Player.Held;
            if (held != null && c.Moves != null)
                PutInHand(c, f, held, RangedActions.First(held) < 0);
            else
            {
                f.Weapon = null;
                f.Set = "norm";
                f.Drawn = false;
                f.WeaponVisible = false;
            }
            if (f.Anim != null)
            {
                f.Anim.Player.StaffWeapon = c.Moves.StaffLayout(f.Weapon == null ? null : f.Weapon.Def);
                f.Anim.Stance = f.Drawn ? f.Set : "norm";
            }
        }

        // The item is in the hand at once, without a draw clip; drawn: in its weapon set's stance.
        static void PutInHand(CombatSystem c, Fighter f, Item item, bool drawn)
        {
            f.Weapon = item;
            f.Set = drawn ? c.Moves.SetOf(item.Def.Name) : "norm";
            f.Drawn = drawn;
            f.WeaponVisible = true;
        }

        // MakeHeld person template: the first item of that template in the person's backpack slots goes into the hand.
        // Bags are not searched (the original walks items[] only); false when no slot has one, and the hand is kept.
        // was: inv_make_held_item (0x542088) -> obj_set_held_item (0x469328)
        public static bool MakeHeld(CombatSystem c, Fighter f, string template)
        {
            System.Collections.Generic.IList<Item> slots = f.IsHero ? (System.Collections.Generic.IList<Item>)c.Play.World.Player.Backpack : f.Carried;
            Item item = null;
            for (int i = 0; i < slots.Count && item == null; i++)
            {
                if (slots[i] != null && string.Equals(slots[i].Def.Name, template, System.StringComparison.OrdinalIgnoreCase))
                    item = slots[i];
            }
            if (item == null)
                return false;
            if (!f.IsHero && f.Weapon != null && f.Weapon != item && !f.Carried.Contains(f.Weapon))
                f.Stowed = f.Weapon;   // cinfo's held item is not listed in Carried: kept for TakeMacroWeapon, loot, saves
            f.Drawing = f.Undrawing = false;
            PutInHand(c, f, item, item.Def.Kind == (int)ItemKind.Kind3 && RangedActions.First(item) < 0);
            if (f.Anim != null)
            {
                f.Anim.Player.StaffWeapon = c.Moves.StaffLayout(item.Def);
                f.Anim.Stance = f.Set;
            }
            return true;
        }

        // The hand for the save and ISEQUIPED-: the drawn weapon while it is still carried (also in a bag, where the
        // HUD can draw it from), else nothing.
        public static Item HeldItem(CombatSystem c, Inventory inv)
        {
            if (c == null || c.Hero == null)
                return inv.Held;
            Fighter f = c.Hero;
            if (f.Drawn && !f.Undrawing && f.Weapon != null && inv.Contains(f.Weapon))
                return f.Weapon;
            return null;
        }
    }
}
