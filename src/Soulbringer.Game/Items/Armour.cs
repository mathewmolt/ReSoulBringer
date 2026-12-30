// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.World;

namespace Soulbringer.Items
{
    // The hero's armour from the equipped items (docs/mechanics/inventory.md 4a).
    // was: inv_player_recalc_equipment_armour (0x46b1e0), game_obj_calc_derived_stat (0x46a6d4),
    // game_obj_get_extrapolated_stat (0x466154), g_stat_progression_table (0x6b8260)
    public class Armour
    {
        // The four body-part armour shorts (GameObj +0x3a, +0x4c, +0x5c, +0x6c) and their resistance maxima
        // (float[3] at +0x40, +0x50, +0x60, +0x70), in that order.
        public readonly short[] Part = new short[4];
        public readonly float[,] Resist = new float[4, 3];
        // Attribute bonuses from rings and named pieces (index = GameObj attr i, +0x18 + 2i), and the
        // +0x90[0..2] / +0xa0 float bonuses.
        public readonly int[] AttrBonus = new int[10];
        public readonly float[] Bonus90 = new float[3];
        public float BonusA0;

        // Body type (ItemDef +0x53) -> the parts it adds to: 4 +0x5c, 5 +0x6c, 6 +0x3a, 7 all four, 8 +0x4c,
        // 9 +0x5c, 10 +0x6c.
        static readonly int[][] PartsOfType = {
            null, null, null, null, new[] { 2 }, new[] { 3 }, new[] { 0 }, new[] { 2, 3, 0, 1 }, new[] { 1 }, new[] { 2 }, new[] { 3 },
        };

        public static Armour Compute(Inventory inv)
        {
            return Compute(inv, inv.OriginalGiantGauntlets);
        }

        // originalGauntlets: OB-025 off, as the original computes it (what a save's effective attributes hold).
        public static Armour Compute(Inventory inv, bool originalGauntlets)
        {
            Armour a = new Armour();
            for (int s = 0; s < inv.Equip.Length; s++)
            {
                Item it = inv.Equip[s];
                if (it == null || it.Def == null)
                    continue;
                a.Add(it);
                OriginalBugFixes.GiantGauntlets(originalGauntlets, it, a.AttrBonus);
            }
            return a;
        }

        void Add(Item it)
        {
            // condition / max condition in double (the x87 runs at 53-bit precision), clamped by the original's
            // compares: !(1 >= r) -> 1 (also NaN, 0/0), r < 0 -> 0, r > 1 -> 1; then r * (A * 0.5) + A * 0.5
            // rounded to double, added to the part's short and truncated per item.
            double ratio = (double)it.Condition / (double)(uint)it.Def.MaxCondition;
            if (!(1.0 >= ratio))
                ratio = 1.0;
            else if (0.0 > ratio)
                ratio = 0.0;
            double half = it.Def.Armour * 0.5;
            double add = ratio * half + half;
            int type = it.Def.BodySlot;
            string n = it.Def.Name ?? "";
            if (type == 1)
            {
                Ring(n, "ring_spd", 6, 5); Ring(n, "ring_hlth", 7, 5); Ring(n, "ring_str", 5, 5); Ring(n, "ring_strb", 5, 10);
                Ring(n, "ring_spdb", 6, 10); Ring(n, "ring_mindb", 9, 5); Ring(n, "ring_hlthb", 7, 10); Ring(n, "ring_mind", 9, 10);
                return;
            }
            if (type < 4 || type > 10)
                return;
            foreach (int p in PartsOfType[type])
            {
                Part[p] = (short)(int)Math.Truncate(Part[p] + add);   // the original's per-item double -> short truncation
                for (int k = 0; k < 3; k++)
                    Resist[p, k] = Math.Max(Resist[p, k], it.Def.Resist[k]);
            }
            if (type == 5)
            {
                Ring(n, "ar_ltr_ft_run", 6, 5);
                if (Is(n, "ar_plt_hd_str")) { AttrBonus[5] += 10; AttrBonus[8] -= 5; }
            }
            else if (type == 7)
            {
                if (Is(n, "ar_ltr_cl_wind")) Bonus90[2] += 0.1f;
                if (Is(n, "ar_ltr_cl_ghst")) Bonus90[1] += 0.1f;
                if (Is(n, "ar_ltr_cl_oil")) BonusA0 += 0.1f;
            }
            else if (type == 8 && Is(n, "ar_ltr_bd_sala"))
                Bonus90[0] += 0.1f;
        }

        static bool Is(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        void Ring(string n, string name, int attr, int bonus)
        {
            if (Is(n, name))
                AttrBonus[attr] += bonus;
        }

        // g_stat_progression_table (0x6b8260): attribute points -> base rating, linear past 69.
        static readonly float[] Progression = {
            0, 0.5f, 1, 1.5f, 2, 2.5f, 3, 3.5f, 4, 4.5f, 5, 5.5f, 6, 6.5f, 7, 7.5f, 8, 8.5f, 9, 9.5f,
            10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 23, 25, 27, 29, 31, 33, 35, 37, 39,
            42, 45, 48, 51, 54, 57, 60, 63, 66, 69, 73, 77, 81, 85, 89, 93, 97, 101, 105, 109,
            114, 119, 124, 129, 134, 139, 144, 149, 154, 159,
        };

        public static int StatRating(int points)
        {
            if (points < 0)
                points = 0;   // the original indexes before the table; never happens for the hero
            float v = 0;
            while (points > 69)
            {
                v += Progression[69] - Progression[68];
                points--;
            }
            return (int)(v + Progression[points]);
        }

        // The number in the inventory's shield disc: the speed attribute (GameObj attr 6, +0x24, ring bonuses
        // included) as a rating times 5, plus the four armour parts, +0x4c (the torso) counted twice. Shown
        // always, also with nothing worn. was: game_obj_calc_derived_stat
        public int Rating(int speed)
        {
            return StatRating(speed + AttrBonus[6]) * 5 + Part[2] + Part[3] + Part[0] + Part[1] * 2;
        }
    }
}
