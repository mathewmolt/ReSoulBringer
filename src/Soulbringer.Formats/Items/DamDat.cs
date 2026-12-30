// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Items
{
    // One data/dam.dat line: the damage of one weapon move. Row i is the move with actions.dat id 0x200 + i.
    public class DamRow
    {
        public string Weapon;      // obj.dat template the row was written for (not read by the game)
        public int Damage;         // base damage
        public float F1, F2, F3;   // float32 shares of the three resist channels (combat_calc_damage_after_armor)
    }

    // data/dam.dat: "<weapon> <damage> <f1> <f2> <f3>" per line, in move id order from 0x200.
    // was: the move damage table 0x366f0e0 read by combat_apply_move_table_damage (0x415a0c)
    public class DamDat
    {
        public const int FirstId = 0x200;
        public List<DamRow> Rows = new List<DamRow>();

        public static DamDat Parse(string text)
        {
            DamDat d = new DamDat();
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                string[] t = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length < 5)
                    continue;
                DamRow r = new DamRow();
                r.Weapon = t[0];
                r.Damage = int.Parse(t[1], CultureInfo.InvariantCulture);
                r.F1 = float.Parse(t[2], CultureInfo.InvariantCulture);
                r.F2 = float.Parse(t[3], CultureInfo.InvariantCulture);
                r.F3 = float.Parse(t[4], CultureInfo.InvariantCulture);
                d.Rows.Add(r);
            }
            return d;
        }

        public DamRow ForMove(int id)
        {
            int i = id - FirstId;
            return i >= 0 && i < Rows.Count ? Rows[i] : null;
        }
    }
}
