// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Gfx
{
    // Raw pixel data of the texture pages, decoded to RGBA (row-major, 4 bytes per texel, alpha baked in).
    // See docs/formats/texture-pages.md.
    public static class PixelDecoder
    {
        // 8-bit palette indices -> RGBA. Index 0 is the transparent colour (the original builds its 16-bit
        // palette with entry 0 = 0, top bit clear).
        // was: gfx_tex_convert_8bpp_to_16bpp (0x4c48f8), gfx_load_rpg_palette_and_build_tables (0x511c60)
        public static byte[] DecodeIndexed(byte[] data, int offset, int width, int height, Palette palette)
        {
            int count = width * height;
            if (offset + count > data.Length)
                throw new FormatException("indexed image: data too short");
            byte[] rgba = new byte[count * 4];
            for (int i = 0; i < count; i++)
            {
                byte index = data[offset + i];
                rgba[i * 4] = palette.R[index];
                rgba[i * 4 + 1] = palette.G[index];
                rgba[i * 4 + 2] = palette.B[index];
                rgba[i * 4 + 3] = (byte)(index == 0 ? 0 : 255);
            }
            return rgba;
        }

        // 16-bit A1R5G5B5 little-endian texels -> RGBA. Alpha is the top bit (set = opaque).
        // was: gfx_tex_load_b16 (0x492868)
        public static byte[] Decode1555(byte[] data, int offset, int width, int height)
        {
            int count = width * height;
            if (offset + count * 2 > data.Length)
                throw new FormatException("16-bit image: data too short");
            byte[] rgba = new byte[count * 4];
            for (int i = 0; i < count; i++)
            {
                int t = data[offset + i * 2] | (data[offset + i * 2 + 1] << 8);
                rgba[i * 4] = Expand5((t >> 10) & 31);
                rgba[i * 4 + 1] = Expand5((t >> 5) & 31);
                rgba[i * 4 + 2] = Expand5(t & 31);
                rgba[i * 4 + 3] = (byte)((t & 0x8000) != 0 ? 255 : 0);
            }
            return rgba;
        }

        // 5 bits to 8 by bit replication, like the D3D layer's converter (v << 3) | (v >> 2).
        // was: d3d_convert_argb1555_to_4byte_scaled (0x100102b0)
        static byte Expand5(int v)
        {
            return (byte)((v << 3) | (v >> 2));
        }
    }
}
