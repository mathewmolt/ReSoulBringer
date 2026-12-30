// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Map
{
    // <map>.rom: per-cell region bytes. Cells of another region than the camera's (except shared region 5)
    // are not drawn: this is how interiors share the outdoor grid.
    // was: misc_load_rom_tables_or_reset_defaults (0x4c4d40)
    public class RomFile
    {
        public const byte SharedRegion = 5;
        public const int TableSize = 0x10000;

        public byte[] Region = new byte[TableSize];      // indexed like the cell grid
        public byte[] FaceMask = new byte[TableSize];    // second table; absent in every shipped file

        public static RomFile Read(byte[] d)
        {
            RomFile r = new RomFile();
            Array.Copy(d, 0, r.Region, 0, Math.Min(d.Length, TableSize));
            if (d.Length > TableSize)
                Array.Copy(d, TableSize, r.FaceMask, 0, Math.Min(d.Length - TableSize, TableSize));
            return r;
        }

        public static bool RegionVisible(byte current, byte cell)
        {
            return current == cell || current == SharedRegion || cell == SharedRegion;
        }
    }
}
