// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    // One square blood picture (a UV record of the original) and the particles drawn with it.
    public class BloodArt
    {
        public int Page, U, V, Extent;
        public ParticleDefinition Drop;        // the large burst's drops: 0x47c7e0, turned along the flight, gravity -2
        public ParticleDefinition SmallDrop;   // the small burst's
        public ParticleDefinition Trail;       // 0x4f66c0, left behind by a large burst's first drop: 0x47c6f0, gravity -1

        public BloodArt(int page, int u, int v, int extent)
        {
            Page = page;
            U = u;
            V = v;
            Extent = extent;
            Drop = Make(0x45ec3c, -2, true);
            SmallDrop = Make(0x45f3cc, -2, true);
            Trail = Make(0x4f66c0, -1, false);
        }

        ParticleDefinition Make(uint address, float gravity, bool oriented)
        {
            return new ParticleDefinition {
                Address = address, Page = Page, U = U, V = V, Width = Extent, Height = Extent, Frames = 1, FrameRate = 0,
                Moving = true, GroundKill = true, Gravity = gravity, Lifetime = float.MaxValue, Oriented = oriented, Keyed = true };
        }
    }
}
