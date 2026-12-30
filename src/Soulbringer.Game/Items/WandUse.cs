// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Items
{
    // The five wands (actions.dat 55..59, kind-2 item actions bound to their template by spell_init_def_record_kind2
    // 0x416044; their record +1 is set because the template has max charges, obj.dat +0x6c). Used like a scroll
    // (HUD action column or the item info screen, the Special clip MGOSF1, release frame 268, no mana, no school XP),
    // but a wand needs a carried copy with charges left, spends one charge per use and is consumed when the last one
    // goes. Each handler calls the same effect routine as a scroll or book spell (docs/mechanics/scrolls.md, Wands).
    // was: spell_init_all_defs (0x68f430) handlers 0x4039d0, 0x403a20, 0x403a70, 0x403ac0, 0x403b10
    public static class WandUse
    {
        public const int First = 55, Last = 59;

        public static bool Supported(int id)
        {
            return id >= First && id <= Last;
        }

        // The spell whose effect routine the wand's handler calls.
        public static int Spell(int id)
        {
            switch (id)
            {
                case 55: return 0x121; // wand_fireball  0x4039d0 -> 0x5b696c, as scroll 46 / Fireball
                case 56: return 0x110; // wand_shards    0x403a20 -> 0x5bb5bc, as Shards (eight jittered bolts)
                case 57: return 0x144; // wand_banish    0x403a70 -> 0x4073fc, as scroll 45 / Banish
                case 58: return 0x107; // wand_lightning 0x403ac0 -> 0x5bbcfc, as scroll 49 / Lightning
                case 59: return 0x10c; // wand_RIP       0x403b10 -> 0x40734c, as Rest in Peace
            }
            return -1;
        }

        // A carried copy of the template with charges left (+0xc != 0): the backpack slots first, then each slot's
        // contents depth-first. was: spell_item_requirement_met (0x4194b8), objmgr_container_find_item_nonzero_0c
        // (0x41958c); the HUD greys the action the same way (ui_build_hovered_item_spell_menu_entries 0x41ea30)
        public static bool HasCharged(Inventory inv, string name)
        {
            return inv != null && name != null && Find(inv.Backpack, name, true) != null;
        }

        // The first carried copy, charged or not: the item the Special clip's B_ event takes in hand (GameObj +0x17c).
        // was: obj_find_item_and_enable_render_slot (0x41bbec) from spell_play_cast_effects_from_str (0x4180c0)
        public static Item FindFirst(Inventory inv, string name)
        {
            return inv == null || name == null ? null : Find(inv.Backpack, name, false);
        }

        // Direct slots before any container, then each container's contents the same way.
        // was: objmgr_container_find_item (0x48a93c)
        static Item Find(IList<Item> slots, string name, bool charged)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s != null && string.Equals(s.Def.Name, name, StringComparison.OrdinalIgnoreCase) && (!charged || s.Charges != 0))
                    return s;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null || s.Contents == null)
                    continue;
                Item r = Find(s.Contents, name, charged);
                if (r != null)
                    return r;
            }
            return null;
        }

        // Spends one charge of the item in hand; at zero one unit of the template leaves the backpack (the first
        // copy found, as the in-hand search). The count is an unsigned word: a copy already at 0 (another copy passed
        // the charge check) wraps to 65535 and stays. True when a wand was consumed.
        // was: obj_sub17c_dec_count_finish_on_zero (0x481604) -> spell_consume_current_item_from_actor (0x4817e4)
        public static bool SpendCharge(Inventory inv, Item inHand, string name)
        {
            if (inv == null)
                return false;
            if (inHand == null)
                inHand = FindFirst(inv, name);
            if (inHand == null)
                return false;
            inHand.Charges = (inHand.Charges - 1) & 0xffff;
            if (inHand.Charges != 0)
                return false;
            return ConsumeOne(inv.Backpack, name);
        }

        // was: spell_consume_current_item_from_actor (0x4817e4) with one unit to remove
        static bool ConsumeOne(IList<Item> slots, string name)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s != null && string.Equals(s.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (s.Quantity > 1)
                        s.Quantity--;
                    else
                        slots[i] = null;
                    return true;
                }
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s != null && s.Contents != null && ConsumeOne(s.Contents, name))
                    return true;
            }
            return false;
        }
    }
}
