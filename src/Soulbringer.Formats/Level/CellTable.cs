// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Level
{
    // A raw per-cell byte table of a level directory: hcoll.dat (1 byte per cell, always 64 KB), invis.dat (4 bytes per
    // cell, W*H*4) and gmats.dat (2 bytes per cell, 32 KB; never read by the game). Index = (row * width + col) * BytesPerCell.
    // was: FUN_0049f040 (hcoll.dat, 0x34ea0f4), FUN_00486a00 / level_finish_load_and_init (0x58f810) (invis.dat)
    public class CellTable
    {
        public int BytesPerCell;
        public byte[] Data;

        public static CellTable Read(byte[] data, int bytesPerCell)
        {
            CellTable t = new CellTable();
            t.BytesPerCell = bytesPerCell;
            t.Data = data;
            return t;
        }

        public int Get(int cell, int k)
        {
            int i = cell * BytesPerCell + k;
            return i < Data.Length ? Data[i] : 0;
        }

        // Cells whose first byte is non-zero.
        public int CountSet()
        {
            int n = 0;
            for (int i = 0; i < Data.Length; i += BytesPerCell)
            {
                if (Data[i] != 0)
                    n++;
            }
            return n;
        }
    }
}
