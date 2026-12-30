// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Map
{
    // <map>.map: the terrain grid, width*height cells of 0x38 bytes in row-major order.
    // was: map_load_level_files (0x4c2a00), .hed VER 2..4 branch
    public class MapFile
    {
        public const int CellSize = 0x38;
        public const int UnitsPerCell = 256;

        public int Width;
        public int Height;
        public MapCell[] Cells;

        public MapCell At(int col, int row)
        {
            return Cells[row * Width + col];
        }

        public static MapFile Read(byte[] data, HedFile hed)
        {
            if (hed.Version < 2 || hed.Version > 4)
                throw new NotSupportedException("map: version " + hed.Version + " (0x68-byte records) not supported");
            int count = hed.Width * hed.Height;
            if (data.Length < count * CellSize)
                throw new FormatException("map: " + data.Length + " bytes, need " + count * CellSize);
            MapFile m = new MapFile();
            m.Width = hed.Width;
            m.Height = hed.Height;
            m.Cells = new MapCell[count];
            for (int i = 0; i < count; i++)
                m.Cells[i] = ReadCell(data, i * CellSize);
            return m;
        }

        static MapCell ReadCell(byte[] d, int o)
        {
            MapCell c = new MapCell();
            for (int k = 0; k < 4; k++)
            {
                c.U[k] = SnapTexel(ByteReader.Int32(d, o + k * 4));
                c.V[k] = SnapTexel(ByteReader.Int32(d, o + 0x10 + k * 4));
            }
            c.Page = d[o + 0x20];
            c.Height = ByteReader.Int32(d, o + 0x24);
            c.Shade = (sbyte)d[o + 0x28];
            c.Flags = (MapCellFlags)d[o + 0x29];
            c.FeatureMask = d[o + 0x2a];
            c.Unknown2B = d[o + 0x2b];
            c.FeatureIndex = ByteReader.UInt16(d, o + 0x2c);
            c.Unknown2E = d[o + 0x2e];
            c.HideGround = d[o + 0x2f];
            c.XformHead = ByteReader.Int32(d, o + 0x30);
            // Bits 1..2 are authored compass north, not transient renderer flags (ui_compass_update 0x62a410).
            c.RegionFlags = (uint)ByteReader.Int32(d, o + 0x34) & 6;
            return c;
        }

        // The loader rounds every corner UV to a whole texel (the driver-specific edge inset is 0 here).
        // was: gfx_quad_uv_snap_inset (0x4c355c)
        public static int SnapTexel(int v)
        {
            return unchecked((int)(((uint)v + 0x8000u) & 0xffff0000u));
        }
    }
}
