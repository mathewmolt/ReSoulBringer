// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Gfx
{
    // The 8-bit renderer's blend lookup tables (data/alpha.tab, alphad.tab, alphas.tab). They only matter to
    // the software (8-bit) renderer; the D3D path blends in hardware. The importer does not convert them.
    // was: file_load_alpha_tables (0x593cb0)
    public class AlphaTables
    {
        public const int BlendLevels = 10;     // alpha.tab: 10 x (256 x 256)
        public const int DarkenLevels = 16;    // alphad.tab: 16 x 256

        public byte[] Blend;     // [level][a][b] -> palette index
        public byte[] Darken;    // [level][index] -> palette index
        public byte[] Shade;     // alphas.tab: 256 x 256, meaning unknown

        public static AlphaTables Read(byte[] alpha, byte[] alphad, byte[] alphas)
        {
            if (alpha.Length != BlendLevels * 65536)
                throw new FormatException("alpha.tab: expected " + BlendLevels * 65536 + " bytes");
            if (alphad.Length != DarkenLevels * 256)
                throw new FormatException("alphad.tab: expected " + DarkenLevels * 256 + " bytes");
            if (alphas.Length != 65536)
                throw new FormatException("alphas.tab: expected 65536 bytes");
            AlphaTables t = new AlphaTables();
            t.Blend = alpha;
            t.Darken = alphad;
            t.Shade = alphas;
            return t;
        }

        // Palette index of blending colour index a over colour index b at the given level. Level 0 returns b
        // (no blend); higher levels move towards a.
        public byte BlendIndex(int level, int a, int b)
        {
            return Blend[level * 65536 + a * 256 + b];
        }

        // Palette index of colour `index` darkened by `level` (0 = unchanged).
        public byte DarkenIndex(int level, int index)
        {
            return Darken[level * 256 + index];
        }
    }
}
