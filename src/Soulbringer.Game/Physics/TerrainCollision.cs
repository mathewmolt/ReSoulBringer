// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Map;

namespace Soulbringer.Physics
{
    // Terrain-cell walkability (docs/mechanics/movement.md A7a): every map cell gets a collision shape 0..9
    // (the .spt feature shapes; 9 = open), from invis.dat, the cell's feature and hcoll.dat, and each shape
    // becomes one or two blocking rectangles in the cell. Heights play no part: a feature strip blocks however
    // low it is, and a whole-cell top (shape 9) is open however high it is.
    // was: level_finish_load_and_init (0x58f810), renderer vtable +0x24 ai_grid_cell_store_three_layers
    // (0x10003cc0), +0x28 ai_grid_create_all_obstacles (0x10031750), ai_grid_cell_create_primary_obstacle
    // (0x100313d0), ai_grid_cell_create_secondary_obstacle (0x10031530)
    public static class TerrainCollision
    {
        public const byte Open = 9;
        // Feature height (vertex 0) under which a blocking cell does not obstruct visibility (flag 0x2000 cleared,
        // renderer vtable +0x2c = ai_grid_cell_clear_occupant_flag_2000 0x10003f20). Walking is unaffected.
        public const int LowFeatureHeight = 0x15e;

        // Shape, extent along y (rows) and extent along x (columns) of cell (x, y), extents at least 2.
        // Cells on the last row/column (outside the AI grid of (W-1)x(H-1)) are open.
        public static byte CellShape(MapFile map, MapCellFeature[] features, byte[] hcoll, byte[] invis,
            int x, int y, out int extentY, out int extentX)
        {
            extentY = 2;
            extentX = 2;
            if (x < 0 || y < 0 || x >= map.Width - 1 || y >= map.Height - 1)
                return Open;
            int idx = map.Width * y + x;
            bool flagged = hcoll != null && idx < hcoll.Length && hcoll[idx] != 0;
            if (invis != null && idx * 4 + 3 < invis.Length && invis[idx * 4] != 0)
            {
                extentY = invis[idx * 4 + 2] < 2 ? 2 : invis[idx * 4 + 2];
                extentX = invis[idx * 4 + 3] < 2 ? 2 : invis[idx * 4 + 3];
                return invis[idx * 4 + 1] > 9 ? (byte)9 : invis[idx * 4 + 1];
            }
            MapCell cell = map.Cells[idx];
            if (cell.FeatureMask != 0)
            {
                // A hand-flagged cell with a feature is open (hcoll.dat inverts).
                if (flagged || features == null || cell.FeatureIndex >= features.Length)
                    return Open;
                MapCellFeature f = features[cell.FeatureIndex];
                extentY = f.ExtentY < 2 ? 2 : f.ExtentY;
                extentX = f.ExtentX < 2 ? 2 : f.ExtentX;
                return (byte)f.Shape > 9 ? (byte)9 : (byte)f.Shape;
            }
            return flagged ? (byte)0 : Open;
        }

        // The blocking rectangles of a cell shape as inclusive world bounds x0, y0, x1, y1 (one or two).
        // The ai grid's type is a permutation of the shape (table 0x1007c0e0: 9,1,2,3,4,8,5,6,7,0); written here
        // directly by shape. Extents of 1 count as 2 (ai_grid_cell_create_obstacles 0x10031690).
        public static List<int[]> CellRects(int cx, int cy, byte shape, int extentY, int extentX)
        {
            List<int[]> r = new List<int[]>();
            int x = cx << 8, y = cy << 8;
            int ey = extentY == 1 ? 2 : extentY, ex = extentX == 1 ? 2 : extentX;
            int[] north = { x, y, x + 0xff, y + ey - 1 };
            int[] east = { x + 0x100 - ex, y, x + 0xff, y + 0xff };
            int[] south = { x, y + 0x100 - ey, x + 0xff, y + 0xff };
            int[] west = { x, y, x + ex - 1, y + 0xff };
            switch (shape)
            {
                case 0: r.Add(new[] { x, y, x + 0xff, y + 0xff }); break;
                case 1: r.Add(north); break;
                case 2: r.Add(east); break;
                case 3: r.Add(south); break;
                case 4: r.Add(west); break;
                case 5: r.Add(west); r.Add(new[] { x + ex, y, x + 0xff, y + ey - 1 }); break;            // NW: type 8
                case 6: r.Add(north); r.Add(new[] { x + 0x100 - ex, y + ey, x + 0xff, y + 0xff }); break; // NE: type 5
                case 7: r.Add(east); r.Add(new[] { x, y + 0x100 - ey, x + 0x100 - ex, y + 0xff }); break; // SE: type 6
                case 8: r.Add(south); r.Add(new[] { x, y, x + ex - 1, y + 0x100 - ey }); break;          // SW: type 7
            }
            return r;
        }
    }
}
