// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Character;

namespace Soulbringer.Character
{
    // The procedural skirt of an imported character (skirt.ty9 + skirt.dat): its shape and the texture quad,
    // as the four normalised corners (Ty9File.NormalisedUv) in atlas texels. Drawn by SkirtMesh.
    public class CharacterAssetSkirt
    {
        public SkirtDat Shape = new SkirtDat();
        public int Page;
        public int[] PageUv = new int[8];       // normalised corners on the original page
        public float[] AtlasUv = new float[8];  // the same corners in the atlas
    }
}
