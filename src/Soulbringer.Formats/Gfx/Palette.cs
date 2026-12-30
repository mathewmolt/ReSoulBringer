// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Gfx
{
    // RPG.PAL: 256 RGB triplets of 6-bit VGA levels. Index 0 is the transparent colour of 8-bit pages.
    // was: gfx_load_rpg_palette_and_build_tables (0x511c60)
    public class Palette
    {
        public byte[] R = new byte[256];
        public byte[] G = new byte[256];
        public byte[] B = new byte[256];

        public static Palette Read(byte[] d)
        {
            if (d.Length < 0x300)
                throw new FormatException("palette: need 768 bytes");
            Palette p = new Palette();
            for (int i = 0; i < 256; i++)
            {
                p.R[i] = Expand(d[i * 3]);
                p.G[i] = Expand(d[i * 3 + 1]);
                p.B[i] = Expand(d[i * 3 + 2]);
            }
            return p;
        }

        // 6-bit level times 4; the original clamps at 256 and then wraps 256 to 0 in the byte store.
        static byte Expand(byte v)
        {
            int x = v * 4;
            if (x > 256)
                x = 256;
            return (byte)x;
        }
    }
}
