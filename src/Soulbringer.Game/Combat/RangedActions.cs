// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Items;

namespace Soulbringer.Combat
{
    // was: ui_build_bow/crossbow ammo lists (0x422b68 / 0x4226e8 / 0x422928).
    public static class RangedActions
    {
        public static readonly string[] Ammo = {
            "arrow", "p_arrow", "ap_arrow", "sl_arrow", "ex_arrow",
            "bolt", "p_bolt", "ap_bolt", "sl_bolt", "ex_bolt",
            "f_arrow", "e_arrow", "a_arrow", "s_arrow", "w_arrow"
        };

        public static bool IsRanged(int id)
        {
            return (id >= 220 && id <= 234) || (id >= 22 && id <= 25);
        }

        public static bool Supported(int id)
        {
            // Every bow/crossbow/ebow ammo handler and the four bomb handlers (RangedMissiles).
            return RangedMissiles.Find(id) != null;
        }

        public static int First(Item launcher)
        {
            if (launcher == null || launcher.Def.Kind != 5)
                return -1;
            switch (launcher.Def.Kind56)
            {
                case 1: return 220;
                case 2: return 225;
                case 5: return 230;
            }
            return -1;
        }

        public static bool Matches(Item launcher, int id)
        {
            int first = First(launcher);
            return first >= 0 && id >= first && id < first + 5;
        }

        public static string AmmoName(int id, ActionDef action)
        {
            return id >= 220 && id <= 234 ? Ammo[id - 220] : action.Item;
        }

        // Includes equipped containers (quivers), unlike the backpack-only script RemoveObjects helper.
        public static int Count(IList<Item> slots, string name)
        {
            int n = 0;
            foreach (Item item in slots)
            {
                if (item == null)
                    continue;
                if (string.Equals(item.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                    n += item.Quantity;
                if (item.Contents != null)
                    n += Count(item.Contents, name);
            }
            return n;
        }

        public static int Count(Inventory inv, string name)
        {
            return Count(inv.Backpack, name) + Count(inv.Equip, name);
        }

        public static bool Consume(IList<Item> slots, string name)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item item = slots[i];
                if (item == null)
                    continue;
                if (item.Quantity > 0 && string.Equals(item.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    item.Quantity--;
                    if (item.Quantity == 0)
                        slots[i] = null;
                    return true;
                }
                if (item.Contents != null && Consume(item.Contents, name))
                    return true;
            }
            return false;
        }

        public static bool Consume(Inventory inv, string name)
        {
            bool used = Consume(inv.Backpack, name) || Consume(inv.Equip, name);
            if (inv.Held != null && inv.Held.Quantity <= 0)
                inv.Held = null;
            return used;
        }

        // The first launcher for the ammunition action `id`, nested bags included.
        // was: inv_person_find_item_by_type_1 / _2 / _5 (bow, crossbow, ebow)
        public static Item FindLauncher(IList<Item> slots, int id)
        {
            foreach (Item item in slots)
            {
                if (item == null)
                    continue;
                if (Matches(item, id))
                    return item;
                Item found = item.Contents != null ? FindLauncher(item.Contents, id) : null;
                if (found != null)
                    return found;
            }
            return null;
        }

        public static Item Find(IList<Item> slots, string name)
        {
            foreach (Item item in slots)
            {
                if (item == null)
                    continue;
                if (string.Equals(item.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                    return item;
                Item found = item.Contents != null ? Find(item.Contents, name) : null;
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
