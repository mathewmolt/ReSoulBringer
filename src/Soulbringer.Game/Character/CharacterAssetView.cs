// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.Character
{
    // One pre-rendered view of a part, placed in the character atlas.
    public class CharacterAssetView
    {
        public float Rotation;
        public float Elevation;
        public int Page;
        public int[] PageUv;                  // the .ty7 u,v corners on the original page
        public int[] OriginalUv;              // the .ty7 originalu,originalv frame corners (kept exact)
        public float Ratio;                   // the .ty7 ratio (kept exact; Corner is derived from these)
        public float[] Corner;                // 4 x (k0 cross-axis, k1 along-axis) in axis lengths
        public int[] AtlasRect;               // x, y, w, h of the sprite in the atlas
        public float[] AtlasUv;               // 4 x (u, v) atlas texel corners, same order as Corner
        public float[] Anchor;                // atlas texel position of the part centre (frame centre); may lie outside the rect
    }
}
