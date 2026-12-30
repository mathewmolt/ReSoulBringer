// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Progress
{
    // The hero's experience and level (docs/mechanics/experience.md). Experience is GameObj +0x34 (u32), level the
    // byte +0x38, unspent stat points the u16 0x6b84b4 (saved in MACSTART). was: player_award_xp_and_level_up (0x5177e4)
    public static class Experience
    {
        // The experience needed to leave level i (table 0x6b8410, 41 entries); past 40 every level costs 1,000,000 more.
        public static readonly int[] Thresholds = {
            0, 75, 150, 250, 400, 600, 1000, 1500, 2000, 2500, 3000, 4000, 5000, 6000, 7500, 9000, 11000, 13000, 15000,
            17000, 20000, 25000, 30000, 35000, 40000, 45000, 50000, 55000, 60000, 65000, 75000, 85000, 95000, 110000,
            130000, 150000, 170000, 190000, 210000, 230000, 250000,
        };
        public const int StatPointsPerLevel = 6;
        public const int StartStatPoints = 6;   // the global's initial value (0x6b84b4)

        // was: the inlined threshold loop in player_award_xp_and_level_up.
        public static uint Threshold(int level)
        {
            uint extra = 0;
            while (level > 40)
            {
                level--;
                extra += 1000000;
            }
            if (level < 0)
                level = 0;   // the original indexes the table with the signed byte; levels are >= 1 in practice
            return extra + (uint)Thresholds[level];
        }

        // Adds xp; returns how many levels were gained (each: level + 1, six stat points).
        public static int Award(ref uint experience, ref int level, ref int statPoints, int xp)
        {
            unchecked { experience += (uint)xp; }
            int gained = 0;
            while (experience >= Threshold(level))
            {
                level = (sbyte)(level + 1);
                statPoints = (ushort)(statPoints + StatPointsPerLevel);
                gained++;
            }
            return gained;
        }
    }
}
