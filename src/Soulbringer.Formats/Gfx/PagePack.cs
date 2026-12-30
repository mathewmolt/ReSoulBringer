// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Gfx
{
    // bins.bin (8-bit paletted) / b16s.b16 (16-bit) texture page pack of a level: 256x256 pages.
    // was: gfx_tex_load_level_page_pack (0x4c40d4)
    public class PagePack
    {
        public const int PageSide = 256;
        public const int SlotTableOffset = 1;
        public const int SlotTableSize = 0x80;
        public const int DataOffset = 0x81;

        public bool Is16Bit;
        public byte Header;            // byte 0, meaning unknown
        public sbyte[] SlotOfPage = new sbyte[SlotTableSize];   // -1 = page absent
        public byte[] Data;

        public int SlotSize
        {
            get { return Is16Bit ? PageSide * PageSide * 2 : PageSide * PageSide; }
        }

        public int SlotCount
        {
            get { return (Data.Length - DataOffset) / SlotSize; }
        }

        public static PagePack Read(byte[] d, bool is16Bit)
        {
            if (d.Length < DataOffset)
                throw new FormatException("page pack: too short");
            PagePack p = new PagePack();
            p.Is16Bit = is16Bit;
            p.Header = d[0];
            for (int i = 0; i < SlotTableSize; i++)
                p.SlotOfPage[i] = (sbyte)d[SlotTableOffset + i];
            p.Data = d;
            if ((d.Length - DataOffset) % p.SlotSize != 0)
                throw new FormatException("page pack: data not a whole number of pages");
            for (int i = 0; i < SlotTableSize; i++)
            {
                if (p.SlotOfPage[i] >= p.SlotCount)
                    throw new FormatException("page pack: page " + i + " points past the data");
            }
            return p;
        }

        public bool HasPage(int page)
        {
            return page >= 0 && page < SlotTableSize && SlotOfPage[page] >= 0;
        }

        // 256x256 RGBA (row-major, 4 bytes per texel). 8-bit index 0 and 16-bit texels without the
        // top bit are transparent.
        public byte[] DecodeRgba(int page, Palette palette)
        {
            int src = DataOffset + SlotOfPage[page] * SlotSize;
            if (Is16Bit)
                return PixelDecoder.Decode1555(Data, src, PageSide, PageSide);
            return PixelDecoder.DecodeIndexed(Data, src, PageSide, PageSide, palette);
        }
    }
}
