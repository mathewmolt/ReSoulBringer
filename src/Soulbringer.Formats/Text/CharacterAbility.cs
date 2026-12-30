// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Text
{
    public class CharacterAbility
    {
        public int Id;
        public string Kind;
        public int Near, Far;
        public float Delay;
        public string Condition; // host +0x170 script predicate, not a mana/item resource
    }
}
