// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Items
{
    // One merchant's record (0xfd8 bytes in g_shop_table 0x200f548, docs/mechanics/shops.md): name, multipliers,
    // flags and up to 1000 stock items. Raw keeps the save's record bytes so an unchanged shop saves identical.
    public class Shop
    {
        public const int MaxItems = 1000;
        public string Name;
        public int Byte20 = 0xff;          // +0x20
        public int Flags21;                // +0x21 (no reader found)
        public int Flags22 = 3;            // +0x22: bit 1 Buy/Take tab, bit 2 Sell/Give tab (0x04/0x08/0x10 unread)
        public float SellMult = 2.0f / 3.0f;   // +0x24 (0x3f2aaaab): what the shop pays
        public float BuyMult = 1.0f;       // +0x28: what the hero pays; also scales repair
        public List<Item> Items = new List<Item>();   // +0x2c, count +0xfcc
        public byte[] Raw;                 // the save's record (null: built in the rebuild)
        public bool Dirty;
        public bool Unreadable;            // a stock entry the rebuild could not decode: the record stays raw                 // stock changed since load (its entity records are rewritten)

        public Shop(string name)
        {
            Name = name;
        }

        // was: shop_add_item (0x5a8a78): a stackable of the same template joins the existing entry (keeping the
        // identified bit); else appended; a full shop overwrites entry 999.
        public void Add(Item it)
        {
            Dirty = true;
            for (int i = 0; i < Items.Count; i++)
            {
                Item o = Items[i];
                if (o != it && o.Def == it.Def && it.Def.IsStackable())
                {
                    o.Quantity += it.Quantity;
                    o.Flags |= it.Flags & Item.FlagIdentified;
                    return;
                }
            }
            if (Items.Count < MaxItems)
                Items.Add(it);
            else
                Items[MaxItems - 1] = it;
        }

        // An item sent from the inventory: a stackable joins its entry (the identified bit is not passed on, unlike
        // Add), else it is appended with the store's name as its level. The original neither checks for a full store
        // nor can it meet an unreadable entry; here both refuse, so that the item is not lost.
        // was: shop_hexk_add_item (0x634ab4)
        public bool Store(Item it)
        {
            if (Unreadable)
                return false;
            for (int i = 0; i < Items.Count; i++)
            {
                if (it.StacksWith(Items[i]))
                {
                    Items[i].Quantity += it.Quantity;
                    Dirty = true;
                    return true;
                }
            }
            if (Items.Count >= MaxItems)
                return false;
            it.Level = Name;
            Items.Add(it);
            Dirty = true;
            return true;
        }

        // Stock entries of a template among the first max(1, n - 11) entries: the original's Restock loop ends at
        // rec + n*4 instead of rec + 0x2c + n*4 (do-while). Entries are counted, not units.
        // was: shop_add_item_by_name_if_stock_below (0x5a7d2c)
        public int RestockCount(Soulbringer.Formats.Items.ItemDef def)
        {
            int n = Items.Count;
            if (n <= 0)
                return 0;
            int look = n - 11;
            if (look < 1)
                look = 1;
            int have = 0;
            for (int i = 0; i < look && i < n; i++)
            {
                if (Items[i].Def == def)
                    have++;
            }
            return have;
        }

        // DelStock: every entry of the template, the list compacted. was: shop_remove_item_by_name (0x5a7eb8)
        public void Remove(Soulbringer.Formats.Items.ItemDef def)
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (Items[i].Def == def)
                {
                    Items.RemoveAt(i);
                    Dirty = true;
                }
            }
        }
    }
}
