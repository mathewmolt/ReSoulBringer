// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Character;

namespace Soulbringer.Character
{
    public class CharacterAssetWing
    {
        public WingDat Shape = new WingDat();
        public int Page;
        public int[] PageUv = new int[8];
        public float[] AtlasUv = new float[8];
    }
}
