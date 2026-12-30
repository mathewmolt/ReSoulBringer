// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Items;

namespace Soulbringer.Combat
{
    // The damage of one weapon hit, exactly as the original (docs/mechanics/combat-melee.md A5). The ordinary living-target path draws
    // five rand() values in this order: strength bonus, speed reduction, then one per resist channel (also when
    // the armour term is 0). The original computes in x87 extended precision; double gives the same truncations
    // for these magnitudes (the float32 shares f1..f3 are widened first, as in the original).
    public static class CombatMath
    {
        // Zero-condition items are exempt. Only crossing zero from a nonzero condition breaks an item.
        // was: inv_item_reduce_condition_or_break (0x53918c)
        public static bool Wear(Item item, int amount)
        {
            if (item == null || amount <= 0 || item.Condition == 0)
                return false;
            item.Condition -= amount;
            return item.Condition <= 0;
        }

        // Base damage scaled by the weapon's condition: trunc(r*base*0.5 + base*0.5), r = cond/maxCond with NaN
        // or > 1 -> 1, < 0 -> 0. was: combat_apply_move_table_damage (0x415a0c)
        public static int WornDamage(int baseDamage, int condition, int maxCondition)
        {
            double r = (double)condition / maxCondition;
            if (!(1 >= r))
                r = 1;
            if (0 > r)
                r = 0;
            return (int)(r * baseDamage * 0.5 + baseDamage * 0.5);
        }

        // + trunc(rand * rating(strength) / 32768). was: game_obj_get_extrapolated_strength (0x41ad94)
        public static int AttackTotal(int worn, int strength, int rand1)
        {
            int s = Armour.StatRating(strength);
            return worn + (int)((double)rand1 * s / 32768.0);
        }

        // Hit location kind of a body part (limb index of SET.TY8): 0 head, 1..4 arms -> 2, 5..10 legs -> 3,
        // anything else (body) -> 1. was: combat_apply_damage_to_obj (0x41b4e0)
        public static int KindOfPart(int part)
        {
            if (part < 0 || part > 13)
                return 1;
            if (part == 0)
                return 0;
            if (part < 5)
                return 2;
            if (part < 11)
                return 3;
            return 1;
        }

        // The hp lost by the target. `speed` = target attr[6]; armour level L and resists r0..r2 of the hit kind;
        // f1..f3 the move's dam.dat shares. rand2..rand5 in draw order.
        // was: combat_calc_damage_after_armor (0x45ce20), 0x466154
        public static int HpLoss(int total, int speed, int level, float r0, float r1, float r2,
            float f1, float f2, float f3, int rand2, int rand3, int rand4, int rand5, out int afterSpeed)
        {
            int p = Armour.StatRating(speed);
            int d = total - (int)((double)rand2 * p / 32768.0);
            afterSpeed = d;
            double c0 = Channel(d, f1, r0, level, rand3);
            double c1 = Channel(d, f2, r1, level, rand4);
            double c2 = Channel(d, f3, r2, level, rand5);
            return (int)(c0 + c1 + c2);
        }

        static double Channel(int d, float f, float r, int level, int rand)
        {
            double b = (double)r * level * 0.5;
            double c = (double)f * d - (int)((double)rand * (int)b / 32768.0) - b;
            return c > 0 ? c : 0;
        }

        // Ranged callbacks enter 0x41b4e0 directly: no condition scaling or strength draw.
        // The physical routine 0x45ce20 applies fractions a,c,b to armour channels 0,1,2.
        public static int RangedLoss(Soulbringer.Atmosphere.CrtRandom rng, int nominal, int speed,
            int level, float r0, float r1, float r2, float a, float b, float c, out int afterSpeed, bool bypass = false)
        {
            if (bypass)
            {
                afterSpeed = nominal;
                return nominal;
            }
            int d = rng.Next(), e = rng.Next(), f = rng.Next(), g = rng.Next();
            return HpLoss(nominal, speed, level, r0, r1, r2, a, c, b, d, e, f, g, out afterSpeed);
        }

        // The whole hit with rand() drawn from `rng` in the original's order.
        public static int Hit(Soulbringer.Atmosphere.CrtRandom rng, int baseDamage, int condition, int maxCondition, int strength,
            int speed, int level, float r0, float r1, float r2, float f1, float f2, float f3, out int total, out int afterSpeed, bool bypassArmour = false)
        {
            int worn = WornDamage(baseDamage, condition, maxCondition);
            total = AttackTotal(worn, strength, rng.Next());
            if (bypassArmour)
            {
                afterSpeed = total;
                return total;
            }
            int a = rng.Next(), b = rng.Next(), c = rng.Next(), e = rng.Next();
            return HpLoss(total, speed, level, r0, r1, r2, f1, f2, f3, a, b, c, e, out afterSpeed);
        }
    }
}
