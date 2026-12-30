// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Formats.Items;

namespace Soulbringer.Magic
{
    public class SpellCast
    {
        public ActionDef Action;
        public Fighter Target;
        public float X, Y;
        public bool Released;
        public Soulbringer.Items.Item InHand;   // a wand: the copy taken in hand at the clip's start (GameObj +0x17c)
    }
}
