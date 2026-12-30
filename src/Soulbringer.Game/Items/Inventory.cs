// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;

namespace Soulbringer.Items
{
    // A person's belongings, as the original's GameObj holds them (docs/mechanics/inventory.md 3): the backpack
    // (items[25] at +0x100, count byte +0x164 = 25), 19 equipment slots (+0x180), the held item (+0x174) and the
    // gold purse (+0xa4; gold is never an item in a person's inventory).
    public class Inventory
    {
        public const int BackpackSlots = 25;
        public const int EquipSlots = 19;
        public const string GoldName = "gold";   // g_gold_item_group/record: the obj.dat "gold" template

        public Item[] Backpack = new Item[BackpackSlots];
        public Item[] Equip = new Item[EquipSlots];
        public Item Held;
        public int Gold;
        public bool OriginalRepairList;       // NF-042 off: a smith's repair list leaves out what the hero wears
        public bool OriginalGiantGauntlets;   // OB-025 off: the Giant Gauntlets of Strength give no bonus
        // The hero's attributes (base, timed modifiers; effective values with this equipment): HeroStats,
        // docs/mechanics/stats.md. Carry limit and armour rating read them.
        public Soulbringer.Progress.HeroStats Stats = new Soulbringer.Progress.HeroStats();
        // The speed attribute without the equipment's bonus (base +0x1a plus timed modifiers): Armour.Rating adds
        // the equipment bonus itself. The setter sets the base.
        public int Speed
        {
            get
            {
                int v = Stats.Effective(Soulbringer.Progress.HeroStats.Speed, (Armour)null);
                return v;
            }
            set { Stats.Base[Soulbringer.Progress.HeroStats.Speed] = (short)value; }
        }

        // Gives an item (AwardOb): gold goes to the purse; a stackable merges into a matching stack (also inside
        // containers), else a free backpack slot, then recursively the bags in slot order. Returns false when all
        // slots are full (the original then
        // drops it at the person's feet). was: inv_give_item_to_person (0x542898), inv_try_merge_or_add_item (0x542458)
        public bool Give(Item item)
        {
            if (string.Equals(item.Def.Name, GoldName, StringComparison.OrdinalIgnoreCase))
            {
                Gold += item.Quantity;
                return true;
            }
            return AddTo(Backpack, item);
        }

        // was: inv_find_stackable_match (0x5425c8): all direct slots before descending into containers.
        static Item FindStack(IList<Item> slots, Item item)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null)
                    continue;
                if (item.StacksWith(s))
                    return s;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s != null && s != item && s.Contents != null)
                {
                    Item r = FindStack(s.Contents, item);
                    if (r != null)
                        return r;
                }
            }
            return null;
        }

        // Total units of the named template in the backpack and its containers (inv_person_has_item_count_at_least).
        public int Count(string name)
        {
            return Count(Backpack, name);
        }

        static int Count(IList<Item> slots, string name)
        {
            int n = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null)
                    continue;
                if (string.Equals(s.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                    n += s.Quantity;
                if (s.Contents != null)
                    n += Count(s.Contents, name);
            }
            return n;
        }

        public bool Has(string name)
        {
            if (Count(name) > 0)
                return true;
            for (int i = 0; i < Equip.Length; i++)
            {
                if (Equip[i] != null && string.Equals(Equip[i].Def.Name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Removes count units of the named template, stack by stack; count <= 0 removes all of them
        // (DeleteObjectsInBackpackWithID). was: inv_person_remove_item_count_by_name (0x539b0c),
        // inv_remove_all_items_by_name_from_named_actor (0x53a208)
        public int Remove(string name, int count)
        {
            int requested = count <= 0 ? int.MaxValue : count;
            int removed = Remove(Backpack, name, requested);
            // Backpack deletion must not consume worn armour. Discard invalid slot references
            // left by older rebuild saves as well (the casket cannot occupy the feet slot).
            for (int i = 0; i < Equip.Length; i++)
            {
                Item worn = Equip[i];
                if (worn != null && string.Equals(worn.Def.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    !FitsEquipmentSlot(worn, i, Equip))
                {
                    Equip[i] = null;
                    removed += Math.Min(worn.Quantity, requested - removed);
                }
            }
            if (Held != null && !Contains(Held))
                Held = null;
            return removed;
        }

        // Removes up to left units from the slots and their bags; an emptied slot becomes null. Returns the units removed.
        public static int Remove(IList<Item> slots, string name, int left)
        {
            int removed = 0;
            for (int i = 0; i < slots.Count && left > 0; i++)
            {
                Item s = slots[i];
                if (s == null)
                    continue;
                if (string.Equals(s.Def.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (s.Quantity > left)
                    {
                        s.Quantity -= left;
                        removed += left;
                        left = 0;
                    }
                    else
                    {
                        removed += s.Quantity;
                        left -= s.Quantity;
                        slots[i] = null;
                    }
                    continue;
                }
                if (s.Contents != null)
                {
                    int r = Remove(s.Contents, name, left);
                    removed += r;
                    left -= r;
                }
            }
            return removed;
        }

        // `item` itself (not another of its template) in the backpack, on the body, or in a bag of either.
        public bool Contains(Item item)
        {
            return item != null && (Contains(Backpack, item) || Contains(Equip, item));
        }

        static bool Contains(IList<Item> slots, Item item)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s != null && (s == item || (s.Contents != null && Contains(s.Contents, item))))
                    return true;
            }
            return false;
        }

        // Moves backpack slot `from` to equipment slot `slot` (swapping what was there). was: the inventory screen's
        // drag and drop (inv_screen_handle_item_drop 0x62d638), without the body-part checks.
        public void EquipFromBackpack(int from, int slot)
        {
            Item it = Backpack[from];
            Backpack[from] = Equip[slot];
            Equip[slot] = it;
        }

        // Adds to a container's slots the way inv_try_merge_or_add_item (0x542458) does: a stack of the same template
        // at the top, then in sub-containers, then the first free top slot, then free slots of sub-containers.
        public static bool AddTo(IList<Item> slots, Item item)
        {
            Item stack = FindStack(slots, item);
            if (stack != null)
            {
                stack.Quantity += item.Quantity;
                stack.Flags |= item.Flags & Item.FlagIdentified;
                return true;
            }
            return AddFree(slots, item);
        }

        // Into a container item: its slot list is sized to the template's slot count first (+0x52, byte +0xb0).
        public static bool AddInto(Item container, Item item)
        {
            Pad(container);
            return AddTo(container.Contents, item);
        }

        public static void Pad(Item c)
        {
            int slots = Math.Min(Math.Max(c.Def.ContainerSlots, c.Contents.Count), BackpackSlots);
            while (c.Contents.Count < slots)
                c.Contents.Add(null);
        }

        // was: objmgr_container_add_item (0x67ce10)
        static bool AddFree(IList<Item> slots, Item item)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null)
                {
                    slots[i] = item;
                    item.Flags |= Item.FlagInContainer;
                    return true;
                }
            }
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null && slots[i].Contents != null && slots[i] != item && PadThen(slots[i], item))
                    return true;
            }
            return false;
        }

        static bool PadThen(Item c, Item item)
        {
            Pad(c);
            return AddFree(c.Contents, item);
        }

        // True when `item` is `container` or holds it at any depth.
        public static bool Inside(Item item, Item container)
        {
            if (item.Contents == null)
                return false;
            for (int i = 0; i < item.Contents.Count; i++)
            {
                Item c = item.Contents[i];
                if (c == container || (c != null && Inside(c, container)))
                    return true;
            }
            return false;
        }

        // The chain of containers from a top-level slot down to `target` (inclusive). was: inv_find_item_path_2
        public static bool FindPath(IList<Item> slots, Item target, List<Item> path)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null || s.Contents == null)
                    continue;
                path.Add(s);
                if (s == target || FindPath(s.Contents, target, path))
                    return true;
                path.RemoveAt(path.Count - 1);
            }
            return false;
        }

        // Quest items never leave the hero (shop_item_sellable 0x634c54): lore_staff, bloodmaster, or a container
        // holding one.
        public static bool Droppable(Item it)
        {
            string n = it.Def.Name;
            if (string.Equals(n, "lore_staff", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "bloodmaster", StringComparison.OrdinalIgnoreCase))
                return false;
            if (it.Contents != null)
            {
                for (int i = 0; i < it.Contents.Count; i++)
                {
                    if (it.Contents[i] != null && !Droppable(it.Contents[i]))
                        return false;
                }
            }
            return true;
        }

        // Equipment slot for a template body type (+0x53), inv_screen_handle_item_drop: the rect dropped on does not
        // matter except for rings (body 1), which take the hand disc dropped on (slots 9 / 10) or the first free one.
        // -1 = not equippable (0, 3, > 10) or both ring slots full.
        public static int EquipSlotFor(int body, int droppedOn, Item[] equip)
        {
            switch (body)
            {
                case 1:
                    if (droppedOn == 9 || droppedOn == 10)
                        return droppedOn;
                    if (equip[9] == null) return 9;
                    if (equip[10] == null) return 10;
                    return -1;
                case 2: return 4;
                case 4: return 7;
                case 5: return 8;
                case 6: return 1;
                case 7: return 0;
                case 8: return 3;
                case 9: return 5;
                case 10: return 6;
            }
            return -1;
        }

        public static bool FitsEquipmentSlot(Item item, int slot, Item[] equip)
        {
            // Slots 11..18 have no inventory drop target; preserve their opaque saved state.
            return slot >= 11 || EquipSlotFor(item.Def.BodySlot, slot, equip) == slot;
        }

        public int UsedSlots()
        {
            int n = 0;
            for (int i = 0; i < Backpack.Length; i++)
            {
                if (Backpack[i] != null)
                    n++;
            }
            return n;
        }

        // Carried weight: every item's template weight times its quantity, containers included
        // (objmgr_ref_total_weight; the inventory screen's "carried/max").
        public int Weight()
        {
            int w = Weight(Backpack);
            w += Weight(Equip);
            return w;
        }

        static int Weight(IList<Item> slots)
        {
            int w = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null)
                    continue;
                w += s.Def.Weight * s.Quantity;
                if (s.Contents != null)
                    w += Weight(s.Contents);
            }
            return w;
        }
    }
}
