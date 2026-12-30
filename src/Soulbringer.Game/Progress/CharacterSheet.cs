// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Items;
using Soulbringer.World;

namespace Soulbringer.Progress
{
    // One visit of the character screen: spending (and taking back) the advancement points.
    // was: ui_run_character_screen (0x42cb10) entry/exit, char_player_adjust_attribute (0x62ef78).
    // docs/mechanics/stats.md 5.
    //
    // On open the unspent points (0x6b84b4) become the pool (0x202f528), and the shown values ("work", 0x1e4ae4c +
    // 4i) and their minima (0x1e4ae38 + 4i) are the effective strength, speed, combat, health and the BASE magic
    // (+0x22, +0x24, +0x28, +0x26, +0x20: the original reads magic's base, not +0x2a). A point raises work and the
    // base attribute; it can be taken back only down to the value at open and while the pool stays <= the points
    // at open. On close the pool is the new unspent count. Spending is possible only when there were points at open.
    public class CharacterSheet
    {
        // Screen rows in the original's order (labels pan004 pan015 pan156 pan005 pan006).
        public static readonly int[] RowAttr = { HeroStats.Strength, HeroStats.Speed, HeroStats.Combat, HeroStats.Health, HeroStats.Magic };
        public const int Cap = 255;   // 0x6b8890

        public readonly WorldState World;
        public readonly short[] Work = new short[5];
        public readonly short[] Min = new short[5];
        public int Pool;              // 0x202f528
        public readonly int PoolMax;  // 0x6b84b4 at open
        public readonly bool CanSpend;   // 0x1e4ae30

        public CharacterSheet(WorldState world)
        {
            World = world;
            HeroStats st = world.Player.Stats;
            Armour eq = Armour.Compute(world.Player);
            for (int r = 0; r < 5; r++)
            {
                int a = RowAttr[r];
                Work[r] = a == HeroStats.Magic ? st.Base[a] : st.Effective(a, eq);
                Min[r] = Work[r];
            }
            CanSpend = world.StatPoints != 0;
            Pool = (ushort)world.StatPoints;
            PoolMax = (ushort)world.StatPoints;
        }

        // +1 / -1 on row r. False = refused (the original's 0x400 flash and no change).
        public bool Adjust(int r, int delta)
        {
            if (!CanSpend || r < 0 || r > 4)
                return false;
            int value = Work[r] + delta;
            if (delta > 0)
            {
                if (value > Cap || Pool - delta < 0)
                    return false;
            }
            else
            {
                if (value < Min[r] || Pool - delta > PoolMax)
                    return false;
            }
            Work[r] = (short)value;
            HeroStats st = World.Player.Stats;
            int a = RowAttr[r];
            st.Base[a] = (short)(st.Base[a] + delta);
            if (a == HeroStats.Health)
                Pair(ref World.Hp, ref World.HpMax, Work[r], delta);
            else if (a == HeroStats.Magic)
                Pair(ref World.Mana, ref World.ManaMax, Work[r], delta);
            Pool = (ushort)(Pool - delta);
            World.StatPoints = Pool;   // the original copies at close; nothing reads it while the screen is up
            // obj_recompute_stats_with_modifiers: hp and mana clamped to their maxima
            if (World.Hp > World.HpMax) World.Hp = World.HpMax;
            if (World.Mana > World.ManaMax) World.Mana = World.ManaMax;
            return true;
        }

        // Value and maximum move together (short adds): 70 per point at work >= 69, else table[work] up or
        // table[work + 1] down.
        static void Pair(ref int cur, ref int max, int work, int delta)
        {
            int add = work >= 69 ? (short)(delta * 70) : delta > 0 ? HeroStats.LevelGain(work) : -HeroStats.LevelGain(work + 1);
            cur = (short)(cur + add);
            max = (short)(max + add);
        }

        // Leaving the screen: the pool is the new unspent count (0x6b84b4 = 0x202f528).
        public void Close()
        {
            World.StatPoints = Pool;
        }
    }
}
