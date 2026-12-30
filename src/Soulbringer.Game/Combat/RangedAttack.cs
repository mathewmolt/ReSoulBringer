// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;

namespace Soulbringer.Combat
{
    // One animation event; coordinates are captured at release, never tracked during flight.
    public class RangedAttack
    {
        public ActionDef Action;
        public ItemDef Ammo;
        public ItemDef Launcher;
        public Fighter Target;
        public float X, Y;
        public bool Released;
    }
}
