// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Items;

namespace Soulbringer.Ui
{
    // The inventory's dressed figure (docs/mechanics/inventory.md 4b): each item worn in body slots 0..8 is drawn as
    // its 256x256 item picture (data/raw/<obj.dat 2D name>, texture slot = equipment slot,
    // gfx_tex_load_player_slot_item_icon 0x632f84) stretched over that slot's data/fig.dat rect, layered by the
    // template's depth (+0x54, larger = further back). was: crs_draw_equipment_slots in ui_run_inventory_screen
    // (0x429160), ui_char_screen_load_fig_dat (0x664010).
    public static class PaperDoll
    {
        public const int Slots = 9;

        // data/fig.dat as shipped, by equipment slot: x, y, w, h in 768x512 art space (the file's eleven groups
        // CHEST LEGS BELT FEET ARMS HANDS HEAD TALISMAN ROBE RING0 RING1 go to slots 3 5 4 8 6 7 1 2 0 9 10).
        public static readonly int[] Shipped = {
            44, 80, 256, 250,    125, 60, 90, 90,     152, 64, 97, 97,     102, 105, 140, 135,
            163, 129, 71, 71,    68, 184, 204, 190,   102, 102, 138, 138,  106, 108, 130, 130,
            102, 250, 138, 120,  47, 223, 51, 51,     247, 223, 51, 51,
        };
        static readonly int[] FileGroupSlot = { 3, 5, 4, 8, 6, 7, 1, 2, 0, 9, 10 };

        // Parses fig.dat: 44 integers (the trailing group names are ignored); values 37 and 41 (the ring discs' y)
        // are stored 2 smaller, as the original does. Null when the file is short.
        public static int[] Parse(string text)
        {
            string[] t = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 44)
                return null;
            int[] r = new int[44];
            for (int i = 0; i < 44; i++)
            {
                int v;
                if (!int.TryParse(t[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    return null;
                if (i == 37 || i == 41)
                    v -= 2;
                r[FileGroupSlot[i / 4] * 4 + i % 4] = v;
            }
            return r;
        }

        // The art rect of slot s: the stored y is offset by 2 when drawn ((r[1] + 2) * H/512).
        public static UiRect Rect(int[] fig, int s)
        {
            float x = fig[s * 4], y = fig[s * 4 + 1] + 2;
            return UiRect.FromArt(x, y, x + fig[s * 4 + 2], y + fig[s * 4 + 3]);
        }

        // The image name of an item's picture ("raw/lthjerk"), or null without a 2D name.
        public static string Image(Item it)
        {
            if (it == null || it.Def == null || string.IsNullOrEmpty(it.Def.Image2D) || it.Def.Image2D == "#")
                return null;
            return "raw/" + it.Def.Image2D.ToLowerInvariant();
        }

        // Body slots 0..8 holding an item (the dragged one left out), back to front: larger depth first, equal
        // depths by slot.
        public static List<int> DrawOrder(Item[] equip, Item dragging)
        {
            List<int> order = new List<int>();
            for (int s = 0; s < Slots && s < equip.Length; s++)
            {
                if (equip[s] != null && equip[s] != dragging && Image(equip[s]) != null)
                    order.Add(s);
            }
            // insertion sort: stable, small
            for (int i = 1; i < order.Count; i++)
            {
                int k = order[i];
                int j = i - 1;
                while (j >= 0 && equip[order[j]].Def.Depth < equip[k].Def.Depth)
                {
                    order[j + 1] = order[j];
                    j--;
                }
                order[j + 1] = k;
            }
            return order;
        }
    }
}
