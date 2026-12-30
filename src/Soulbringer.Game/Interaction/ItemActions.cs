// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Items;
using Soulbringer.Play;

namespace Soulbringer.Interaction
{
    // What the hero does with world items and usable objects (docs/mechanics/world-items.md A4..A6): picking an
    // item up, searching a barrel or crate (`c_r_<label>`), reading a sign (`c_x_<text key>`), and giving an item
    // to the hero with the original's messages.
    public static class ItemActions
    {
        // misc_stat_triangular_bonus (0x46a760): (s^2 + s + 110) / 2 + 100 with s = GameObj +0x22 (200 for s = 9).
        public static int CarryLimit(int strength)
        {
            return (strength * strength + strength + 110) / 2 + 100;
        }

        // objmgr_ref_total_weight: template weight x quantity, plus the contents of a container.
        public static int TotalWeight(Item it)
        {
            int w = it.Def.Weight * it.Quantity;
            if (it.Contents != null)
            {
                foreach (Item c in it.Contents)
                {
                    if (c != null)
                        w += TotalWeight(c);
                }
            }
            return w;
        }

        // player_can_carry_entire_stack (0x536904): weightless items always fit.
        public static bool CanCarry(PlaySession s, Item it)
        {
            int w = TotalWeight(it);
            if (w == 0)
                return true;
            return s.World.Player.Weight() + w <= CarryLimit(s.World.EffectiveStrength());
        }

        // Click / E on a map item: walk-to is done by the caller; Shift (one) takes a single unit of a stack.
        // was: script_cb_run_action_tag "pickupall" -> inv_pick_up_map_item (0x540668) / "pickupone" ->
        // inv_pick_up_one_from_map_stack (0x5405c8), inv_pick_up_partial_stack (0x5406e8)
        public static void PickUp(PlaySession s, Item it, bool one)
        {
            if (!s.World.MapItems.Contains(it))
                return;
            if (one && it.Quantity > 1)
            {
                Item single = Split(it, 1);
                if (!CanCarry(s, single))
                {
                    s.Post(Text(s, "trad00", "Too heavy"));
                    return;
                }
                it.Quantity -= 1;
                TakeFromMap(s, single, false);
                return;
            }
            if (CanCarry(s, it))
            {
                TakeFromMap(s, it, true);
                return;
            }
            // As much of the stack as the free weight allows (containers' contents count against it first).
            int free = CarryLimit(s.World.EffectiveStrength()) - s.World.Player.Weight();
            int contents = TotalWeight(it) - it.Def.Weight * it.Quantity;
            int n = it.Def.Weight > 0 ? (free - contents) / it.Def.Weight : 0;
            if (n <= 0)
            {
                s.Post(Text(s, "trad00", "Too heavy"));
                return;
            }
            Item part = Split(it, n);
            it.Quantity -= n;
            TakeFromMap(s, part, false);
            s.Post(Text(s, "trad00", "Too heavy"));
        }

        // map_entity_alloc copy of a stack with `count` units (a new record; the original keeps the rest in place).
        static Item Split(Item it, int count)
        {
            Item c = Item.Create(it.Def, it.Label, count);
            c.Quantity = count;
            c.Condition = it.Condition;
            c.Charges = it.Charges;
            c.Flags = it.Flags;
            c.Level = it.Level;
            c.X = it.X;
            c.Y = it.Y;
            c.Height = it.Height;
            return c;
        }

        // Unlinks the item from the map (map_cell_unlink_entity renames it "Someone") and gives it to the hero.
        static void TakeFromMap(PlaySession s, Item it, bool remove)
        {
            if (remove)
                s.World.MapItems.Remove(it);
            it.Level = "Someone";
            GiveToHero(s, it);
            s.RebuildItems();
        }

        // inv_give_item_to_person (0x542898) for the hero: gold to the purse ("Gold gained: n"); a container hands
        // its first gold stack to the purse; else merged / added to the backpack ("Gained object: name[ x n ]"), or,
        // with no free slot, dropped at the hero's feet ("Backpack full!").
        public static void GiveToHero(PlaySession s, Item it)
        {
            if (it.Contents != null)
            {
                for (int i = 0; i < it.Contents.Count; i++)
                {
                    Item c = it.Contents[i];
                    if (c != null && IsGold(c))
                    {
                        s.World.Player.Gold += c.Quantity;
                        s.Post(Text(s, "pan208", "Gold gained: ") + c.Quantity, true);
                        it.Contents[i] = null;
                        break;
                    }
                }
            }
            if (IsGold(it))
            {
                s.World.Player.Gold += it.Quantity;
                s.Post(Text(s, "pan208", "Gold gained: ") + it.Quantity, true);
                return;
            }
            int count = it.Quantity;
            if (s.World.Player.Give(it))
            {
                string name = s.Items != null ? s.Items.DisplayName(it) : it.Def.Name;
                string text = Text(s, "pan204", "Gained object: ") + name;
                if (count > 1)
                    text += Text(s, "pan211", " x ") + count + Text(s, "pan212", " ");
                s.Post(text, true);
                return;
            }
            DropAtHero(s, it);
            s.Post(Text(s, "pan210", "Backpack full!"));
        }

        // inv_drop_item_at_person (0x469778): the item lands at the person's feet. Light items (weight < 25) get a
        // scatter kick: trunc(rand() * k / 32768) - (25 - w) / 2 per axis, k = trunc(25 - w), which the original's
        // bounce physics turns into a short slide; the rebuild has no item physics yet and offsets the position by
        // that kick instead.
        public static void DropAtHero(PlaySession s, Item it)
        {
            float dx = 0, dy = 0;
            float w = it.Def.Weight * it.Quantity;
            if (w < 25.0f)
            {
                int k = (int)(25.0f - w);
                float half = (25.0f - w) * 0.5f;
                dx = (int)((long)s.Rand.Next() * k / 32768) - half;
                dy = (int)((long)s.Rand.Next() * k / 32768) - half;
            }
            it.X = (int)(s.Hero.X + dx);
            it.Y = (int)(s.Hero.Y + dy);
            it.Height = (int)s.Ground.GroundHeight(it.X, it.Y);
            it.Level = s.Level.Directory;
            it.Flags |= Item.FlagInContainer;
            s.World.MapItems.Add(it);
            s.RebuildItems();
        }

        // The inventory's Hex button works once the hero has been to the Hex (the flag test in
        // inv_screen_handle_item_drop 0x62d638, name at 0x36a0070).
        public static bool HexStoreOpen(PlaySession s)
        {
            return s.World.Flags.Has("mj_BEEN_TO_HEX");
        }

        // Sends an item to Malkuth's store in the Hex (ShopPanel HEXK_SHOP ... GIVETAKE, newhex.s). False: it did not
        // go (no readable store, or a full one) and the caller keeps it. was: shop_hexk_add_item (0x634ab4)
        public static bool SendToHexStore(PlaySession s, Item it)
        {
            Shop store = s.World.Shops.Find(ShopTable.HexStore);
            return store != null && store.Store(it);
        }

        // StealAllPlayersEquipmentAndPlaceAt rect (lilith SETUP, the Ice Queen takes everything): the held item is
        // let go, then every backpack slot (all 25, bags with their contents) and every equipment slot (all 19) lies
        // on the ground at a random point of the rect, and the hero's slots are emptied. The purse stays; quest items
        // go like any other. A rect the level does not have drops nothing (the hand is emptied first all the same).
        // Each slot draws its random point (two rand calls) also when empty; an item then draws its own jitter.
        // was: inv_scatter_player_items_in_rect_by_name (0x5815a4): obj_set_held_item(player, 0), the first render
        // slot cleared, the rect record by name, inv_drop_item_at_pos_jittered per slot (scale 2^-15 at 0x368e9a0..ac),
        // then every slot's item gets +0x48 = 0 and the slot 0. The scripted render slot (+0x17c) is not touched.
        public static void ScatterHeroItemsInRect(PlaySession s, string rectName)
        {
            Inventory inv = s.World.Player;
            inv.Held = null;
            Soulbringer.Formats.Level.PointRecord rect = s.Level != null ? s.FindPoint(rectName) : null;
            if (rect == null)
                return;
            for (int i = 0; i < inv.Backpack.Length; i++)
            {
                int x, y;
                RandomPointIn(s, rect, out x, out y);
                DropAtJittered(s, x, y, inv.Backpack[i]);
            }
            for (int i = 0; i < inv.Equip.Length; i++)
            {
                int x, y;
                RandomPointIn(s, rect, out x, out y);
                DropAtJittered(s, x, y, inv.Equip[i]);
            }
            for (int i = 0; i < inv.Backpack.Length; i++)
                inv.Backpack[i] = null;
            for (int i = 0; i < inv.Equip.Length; i++)
                inv.Equip[i] = null;
            s.RebuildItems();
        }

        // rect.x + trunc(rand() * w * 2^-15), rect.y + trunc(rand() * h * 2^-15) (the rand_point helper of 0x5815a4).
        static void RandomPointIn(PlaySession s, Soulbringer.Formats.Level.PointRecord rect, out int x, out int y)
        {
            int r = s.Rand.Next();
            x = rect.X + (int)((long)r * rect.W / 32768);
            r = s.Rand.Next();
            y = rect.Y + (int)((long)r * rect.H / 32768);
        }

        // The item lies at (x, y) moved by trunc(rand() * 256 * 2^-15) - 128 per axis (wrapped to 16 bits), on the
        // ground there, linked into the current level (map_cell_link_entity copies the level name), at rest.
        // was: inv_drop_item_at_pos_jittered (0x58195c)
        static void DropAtJittered(PlaySession s, int x, int y, Item it)
        {
            if (it == null)
                return;
            int jx = (int)((long)s.Rand.Next() * 256 / 32768);
            int jy = (int)((long)s.Rand.Next() * 256 / 32768);
            it.X = unchecked((ushort)(x + jx - 0x80));
            it.Y = unchecked((ushort)(y + jy - 0x80));
            it.Height = s.Ground != null ? (int)s.Ground.GroundHeight(it.X, it.Y) : 0;
            it.Level = s.Level.Directory;
            s.World.MapItems.Add(it);
        }

        // A UI sound (inventory drag and drop) at the hero.
        public static void UiSound(PlaySession s, int index)
        {
            SoundRequest snd = new SoundRequest();
            snd.Index = index;
            snd.X = (int)s.Hero.X;
            snd.Y = (int)s.Hero.Y;
            s.Sounds.Add(snd);
        }

        static bool IsGold(Item it)
        {
            return string.Equals(it.Def.Name, Inventory.GoldName, StringComparison.OrdinalIgnoreCase);
        }

        // `c_r_<label>` (barrels, crates): once the hero has walked to it, the nwobj.dat object with that label is
        // enabled and spawned at its own map position: "Found an item!" (green) with a sound and a spark burst; a
        // spawned "sack" bursts at once, its contents scattered on the ground and the sack gone. Nothing (unknown
        // label such as "empty", another level's object, already found) -> "Empty." (red).
        // was: gfx_player_render_place_at_nearest_point (0x537518) -> "z_<label>" ->
        // world_obj_spawn_by_label_with_burst (0x535474)
        public static void Search(PlaySession s, string label)
        {
            Item spawned;
            if (!s.World.WorldObjects.EnableAndSpawn(label, s.Level.Directory, s.Items, s.Ground, s.World.MapItems, out spawned))
            {
                s.Post(Text(s, "pan227", "Empty."));
                return;
            }
            if (spawned == null)
                return;
            s.Post(Text(s, "pan226", "Found an item!"), true);
            SoundRequest snd = new SoundRequest();
            snd.Index = SearchSound;
            snd.X = spawned.X;
            snd.Y = spawned.Y;
            s.Sounds.Add(snd);
            if (string.Equals(spawned.Def.Name, "sack", StringComparison.OrdinalIgnoreCase) && spawned.Contents != null)
                BurstContainer(s, spawned);
            s.RebuildItems();
        }

        // The 0x2e7 sound index (743 WAV_FX_Reveal, twink1.wav) world_obj_spawn_by_label_with_burst plays at the spawned item.
        public const int SearchSound = 0x2e7;

        // map_entity_drop_contents_and_unlink (0x5363b4): every child moves to the container's position as a map
        // item; the original gives each light one (< 25 weight) a random kick and lets it bounce to rest
        // (map_entity_update_physics). The rebuild sets them down in a small ring instead (rebuild decision).
        static void BurstContainer(PlaySession s, Item sack)
        {
            List<Item> kids = new List<Item>();
            foreach (Item c in sack.Contents)
            {
                if (c != null)
                    kids.Add(c);
            }
            for (int i = 0; i < kids.Count; i++)
            {
                Item c = kids[i];
                double a = Math.PI * 2 * i / Math.Max(1, kids.Count);
                int r = kids.Count > 1 ? 24 : 0;
                c.X = sack.X + (int)Math.Round(Math.Sin(a) * r);
                c.Y = sack.Y + (int)Math.Round(Math.Cos(a) * r);
                c.Height = (int)s.Ground.GroundHeight(c.X, c.Y);
                c.Level = s.Level.Directory;
                c.Flags |= Item.FlagInContainer;
                s.World.MapItems.Add(c);
            }
            sack.Contents.Clear();
            s.World.MapItems.Remove(sack);
        }

        // `c_x_<key>` (signs): once the hero has walked to it, the e_panel.uni text <key> ("sign01" -> "Madrigal")
        // in the green message font. was: gfx_player_render_place_at_nearest_point_h (0x536bf8) -> "h_<key>" ->
        // ui_post_named_text_message (0x41ff88)
        public static void ReadSign(PlaySession s, string key)
        {
            string t = s.PanelString(key);
            if (t != null)
                s.Post(t, true);
        }

        static string Text(PlaySession s, string key, string fallback)
        {
            string t = s.PanelString(key);
            return t != null ? t : fallback;
        }
    }
}
