// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Items
{
    // was: spell_init_all_defs (0x68f430), item handlers 0x402450..0x403d00.
    // These invoke effects directly; they never invoke/pay for the corresponding book spell.
    public static class ScrollUse
    {
        public static bool Supported(int id)
        {
            return (id >= 45 && id <= 54) || (id >= 65 && id <= 67);
        }

        public static int Spell(int id)
        {
            switch (id)
            {
                case 45: return 0x144; // Banish
                case 46: return 0x121; // Fireball
                case 47: return 0x128; // Firefly
                case 48: return 0x10a; // Haste
                case 49: return 0x107; // Lightning
                case 50: return -1;    // Passage is a direct utility handler, not book spell 0x100 (a no-op)
                case 51: return 0x105; // Rage
                case 52: return 0x124; // Repel Undead
                case 53: return 0x11c; // Shield
                case 54: return 0x11f; // Strength
            }
            return -1;
        }
    }
}
