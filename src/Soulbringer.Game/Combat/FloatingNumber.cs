// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // was: fx_spawn_floating_number (0x45beb8), callbacks 0x4681c0 / 0x468830.
    public class FloatingNumber
    {
        public int Slot;
        public int Value;
        public Vec3 Position;
        public float RiseVelocity;
        public float Life = 33;
        public bool New = true; // pool entry +0x35: skip its first update (0x4dfc10)

        public string FontName() { return Value < 0 ? "numr" : "numg"; }
        public string Text() { return Value.ToString(System.Globalization.CultureInfo.InvariantCulture); }
    }
}
