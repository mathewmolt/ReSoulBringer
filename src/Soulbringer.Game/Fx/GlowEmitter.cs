// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    public enum GlowColour { Blue, Red, White }

    // The original 0x34-byte box emitter; positions use map x/y/height order.
    public class GlowEmitter
    {
        public float X, Y, Height, EndX, EndY, EndHeight;
        public float Remaining = 165, Rate = 1, Fraction;
        public GlowColour Colour;
        public byte[] SaveRecord; // preserves unused bytes of an original EMSTART record
    }
}
