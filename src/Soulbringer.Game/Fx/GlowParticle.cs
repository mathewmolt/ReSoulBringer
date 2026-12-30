// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    public class GlowParticle
    {
        public float X, Y, Height, Velocity, Frame;
        public int HalfSize;
        public bool FrameForward = true;
        public GlowColour Colour;

        // 0x683ed0: page 91, blue row 0, red row 16, white row 48.
        public int TextureV()
        {
            return Colour == GlowColour.Blue ? 0 : Colour == GlowColour.Red ? 16 : 48;
        }
    }
}
