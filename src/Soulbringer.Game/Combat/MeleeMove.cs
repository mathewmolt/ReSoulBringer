// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Items;

namespace Soulbringer.Combat
{
    // One weapon move resolved to its clip: the actions.dat record (class, strike index, level gate), the
    // Info.txt line of the stance set (clip, action window, hit frame) and the dam.dat row.
    public class MeleeMove
    {
        public int Id;
        public ActionDef Def;
        public string Set;             // comb1, comb2, staff (actions.dat weapon class 1, 2, 3)
        public MotionInfoEntry Entry;  // clip name, window Start..End, Hit frame (120/s)
        public DamRow Damage;
    }
}
