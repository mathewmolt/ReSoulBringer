// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // The four world-space corners of one drawn body part and the view that was chosen.
    public class PartQuad
    {
        public int Part = -1;
        public int View = -1;
        public Vec3[] Corners = new Vec3[4];   // same order as the view's Corner/AtlasUv
        public Vec3 Centre;
    }
}
