// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;

namespace Soulbringer.Magic
{
    // was: spell_pay_cost_and_award_school_xp (0x418848), spell_school_xp_drain (0x418a98).
    public static class SpellRules
    {
        // Element order is the runtime mask order, not the book-family index.
        public const int Air = 0, Earth = 1, Spirit = 2, Water = 3, Fire = 4;
        public static readonly int[] SaveOffset = { 0x84, 0x88, 0x80, 0x8c, 0x7c };
        static readonly int[] Drain = { Spirit, Air, Fire, Earth, Water };
        static readonly int[] NextDrainSchool = { 4, 2, 3, 0, 1 };
        static readonly int[] NormalizeOrder = { Fire, Earth, Air, Water, Spirit };

        public static bool Supported(int id)
        {
            return SpellModifiers.Supported(id) || id == 0x104 || id == 0x113 || id == 0x10b || id == 0x12d || id == 0x122 || id == 0x140 || id == 0x142 || id == 0x143 || id == 0x109 ||
                Soulbringer.Combat.CombatSystem.IsSharedSpell(id);
        }

        public static bool IsSpell(ActionDef action)
        {
            return action != null && action.Id >= ActionsDat.SpellFirst && action.Id <= ActionsDat.SpellLast;
        }

        public static void Award(float[] shares, uint mask, int cost)
        {
            if (cost <= 0)
                return;
            int tier = cost < 10 ? 1 : cost < 50 ? 2 : cost < 100 ? 3 : cost < 200 ? 4 : cost / 50;
            for (int i = 0; i < 5; i++)
            {
                if ((mask & (1u << i)) == 0)
                    continue;
                double amount = 0.001 * tier;
                shares[i] = (float)(shares[i] + amount);
                int school = i;
                int drain = Drain[school];
                // At most one complete wheel; malformed saves must not recurse forever.
                for (int n = 0; n < 5; n++)
                {
                    shares[drain] = (float)(shares[drain] - amount);
                    if (shares[drain] >= 0)
                        break;
                    amount = -shares[drain];
                    shares[drain] = 0;
                    school = NextDrainSchool[school];
                    drain = Drain[school];
                }
                Normalize(shares);
            }
        }

        static void Normalize(float[] shares)
        {
            for (int i = 0; i < 5; i++)
            {
                if (!(shares[i] >= 0.0001)) shares[i] = 0;
                if (shares[i] > 0.9999) shares[i] = 1;
            }
            double diff = 1 - ((double)shares[Water] + shares[Air] + shares[Earth] + shares[Spirit] + shares[Fire]);
            foreach (int i in NormalizeOrder)
            {
                if (shares[i] > 0.2)
                {
                    shares[i] = (float)(shares[i] + diff);
                    return;
                }
            }
        }

        // Signed HP delta; high affinity absorbs the element as healing. was: 0x45df48.
        public static int ElementalDelta(int amount, float resistance, int random)
        {
            double t = resistance;
            double b = t <= 0 ? 3.0 * amount : t < 1.0 / 3 ? (1 - 3 * t) * 3 * amount :
                t <= 0.5 ? 0 : t < 1 ? (2 * t - 1) * -3 * amount : -3.0 * amount;
            double s = b * 0.25;
            int jitter = (int)((long)random * (int)s / 32768);
            return (int)-(3 * s + jitter);
        }

        public static int RestoreMana(int mana, int maximum, int amount)
        {
            return mana + Math.Max(-mana, Math.Min(amount, maximum - mana));
        }

        public static int Sound(int id)
        {
            return 0xfb + 2 * (id - 0x100);
        }
    }
}
