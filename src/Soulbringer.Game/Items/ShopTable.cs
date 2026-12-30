// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;

namespace Soulbringer.Items
{
    // The game's shops (g_shop_table 0x200f548, g_shop_count 0x202f048) and the script commands that fill them.
    // docs/mechanics/shops.md. was: shop_init_default_shops (0x593cf0)
    public class ShopTable
    {
        public static readonly string[] DefaultNames = {
            "HAMM_SHOP", "HEXK_SHOP", "ALPH_SHOP", "WILL_SHOP", "EMMA_SHOP", "BART_SHOP", "CAND_SHOP", "POWD_SHOP",
            "ELRI_SHOP", "CURT_SHOP", "DELG_SHOP", "CRUC_SHOP", "MELI_SHOP", "ADMP_SHOP", "MM_A_SHOP", "MM_G_SHOP",
            "MM_S_SHOP", "TM_F_SHOP", "TM_W_SHOP", "TM_A_SHOP",
        };
        public const string HexStore = "HEXK_SHOP";   // Malkuth's store in the Hex; also the level name of an item sent there

        // shop_get_item_type_mask (0x63de24): one bit per shop, matched against the item's obj.dat masks.
        static readonly string[] MaskOrder = {
            "HAMM", "ALPH", "WILL", "EMMA", "ELRI", "BART", "CAND", "POWD", "CURT", "DELG", "CRUC", "HEXK", "MELI",
            "ADMP", "MM_A", "MM_G", "MM_S", "TM_F", "TM_W", "TM_A",
        };

        public List<Shop> Shops = new List<Shop>();

        public static ShopTable Defaults()
        {
            ShopTable t = new ShopTable();
            for (int i = 0; i < DefaultNames.Length; i++)
                t.Shops.Add(new Shop(DefaultNames[i]));
            t.Find("HAMM_SHOP").Flags22 |= 0x10;
            t.Find("ELRI_SHOP").Flags22 |= 0x04;
            t.Find("POWD_SHOP").Flags22 |= 0x10;
            t.Find("CRUC_SHOP").Flags22 |= 0x18;
            t.Find("HAMM_SHOP").Flags21 |= 0x7f;
            t.Find("ELRI_SHOP").Flags21 |= 0x7f;
            t.Find("POWD_SHOP").Flags21 |= 0x7f;
            t.Find("CRUC_SHOP").Flags21 |= 0x7f;
            return t;
        }

        // Case-insensitive (the original exits on a missing name: "No shop with this name found").
        public Shop Find(string name)
        {
            for (int i = 0; i < Shops.Count; i++)
            {
                if (string.Equals(Shops[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return Shops[i];
            }
            return null;
        }

        public static int Mask(string shopName)
        {
            for (int i = 0; i < MaskOrder.Length; i++)
            {
                if (shopName != null && shopName.StartsWith(MaskOrder[i], StringComparison.OrdinalIgnoreCase))
                    return 1 << i;
            }
            return 1;   // HAMM is also the default
        }

        // Stock shop item qty: a new identified item with label "err" at full condition. was: shop_add_item_by_name
        public bool Stock(string shop, ItemDef def, int qty)
        {
            Shop s = Find(shop);
            if (s == null || def == null)
                return false;
            Item it = Item.Create(def, "err", 1);
            it.Quantity = (ushort)qty;
            it.Flags |= Item.FlagIdentified;
            s.Add(it);
            return true;
        }

        // Restock shop item min (scripts write ReStock): tops up by min minus the counted entries (Shop.RestockCount).
        public bool Restock(string shop, ItemDef def, int min)
        {
            Shop s = Find(shop);
            if (s == null || def == null)
                return false;
            int add = min - s.RestockCount(def);
            if (add > 0)
                Stock(shop, def, add);
            return true;
        }

        public bool DelStock(string shop, ItemDef def)
        {
            Shop s = Find(shop);
            if (s == null || def == null)
                return false;
            s.Remove(def);
            return true;
        }
    }
}
