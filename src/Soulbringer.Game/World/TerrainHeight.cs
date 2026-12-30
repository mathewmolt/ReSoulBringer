// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Map;

namespace Soulbringer.World
{
    // Terrain height lookups on the ground grid (features not included yet).
    public static class TerrainHeight
    {
        const int Unit = MapFile.UnitsPerCell;

        // Plain bilinear blend of the four corner heights (used for feature edge points).
        public static float Bilinear(MapFile map, float x, float y)
        {
            int col = (int)(x / Unit);
            int row = (int)(y / Unit);
            if (col < 0) col = 0;
            if (row < 0) row = 0;
            if (col > map.Width - 2) col = map.Width - 2;
            if (row > map.Height - 2) row = map.Height - 2;
            float fx = x / Unit - col;
            float fy = y / Unit - row;
            float h00 = map.At(col, row).Height;
            float h10 = map.At(col + 1, row).Height;
            float h01 = map.At(col, row + 1).Height;
            float h11 = map.At(col + 1, row + 1).Height;
            float top = h00 + (h10 - h00) * fx;
            float bottom = h01 + (h11 - h01) * fx;
            return top + (bottom - top) * fy;
        }

        // Height on the ground triangles as drawn: split TL-BR, or TR-BL when the cell has AltDiagonal.
        // was: map_get_height_at (0x692460) (ground part, without features)
        public static float OnGround(MapFile map, float x, float y)
        {
            float maxX = (map.Width - 2) * Unit;
            float maxY = (map.Height - 2) * Unit;
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x > maxX) x = maxX;
            if (y > maxY) y = maxY;
            int col = (int)(x / Unit);
            int row = (int)(y / Unit);
            float fx = x / Unit - col;
            float fy = y / Unit - row;
            MapCell c = map.At(col, row);
            float h00 = c.Height;
            float h10 = map.At(col + 1, row).Height;
            float h01 = map.At(col, row + 1).Height;
            float h11 = map.At(col + 1, row + 1).Height;
            if ((c.Flags & MapCellFlags.AltDiagonal) != 0)
            {
                if (fx + fy <= 1.0f)
                    return h00 + (h10 - h00) * fx + (h01 - h00) * fy;
                return h11 + (h01 - h11) * (1.0f - fx) + (h10 - h11) * (1.0f - fy);
            }
            if (fx >= fy)
                return h00 + (h10 - h00) * fx + (h11 - h10) * fy;
            return h00 + (h01 - h00) * fy + (h11 - h01) * fx;
        }

        // The game's height function (docs/mechanics/movement.md A6): a raised feature's flat top where the point
        // is inside the feature's shape, else the ground triangles in 1/256 fixed point, truncated toward zero.
        // was: map_get_height_at (0x692460)
        public static int HeightAt(MapFile map, MapCellFeature[] features, float xf, float yf)
        {
            int x = (int)xf;
            int y = (int)yf;
            int maxX = (map.Width - 2) * Unit;
            int maxY = (map.Height - 2) * Unit;
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x > maxX) x = maxX;
            if (y > maxY) y = maxY;
            int cx = x / Unit;
            int cy = y / Unit;
            int fx = x - cx * Unit;
            int fy = y - cy * Unit;
            MapCell cell = map.At(cx, cy);
            if (cell.FeatureMask != 0 && features != null && cell.FeatureIndex < features.Length)
            {
                MapCellFeature f = features[cell.FeatureIndex];
                if (InsideFeature(f, fx, fy))
                    return cell.Height + f.VertexHeight[0];
            }
            int h00 = cell.Height;
            int h10 = map.At(cx + 1, cy).Height;
            int h01 = map.At(cx, cy + 1).Height;
            int h11 = map.At(cx + 1, cy + 1).Height;
            int r;
            if ((cell.Flags & MapCellFlags.AltDiagonal) != 0)
            {
                if (fx + fy > Unit)
                    r = (h01 - h11) * (Unit - fx) + (h10 - h11) * (Unit - fy) + h11 * Unit;
                else
                    r = (h01 - h00) * fy + (h10 - h00) * fx + h00 * Unit;
            }
            else
            {
                if (fx > fy)
                    r = (h00 - h10) * (Unit - fx) + (h11 - h10) * fy + h10 * Unit;
                else
                    r = (h00 - h01) * (Unit - fy) + (h11 - h01) * fx + h01 * Unit;
            }
            return r / Unit;
        }

        static bool InsideFeature(MapCellFeature f, int fx, int fy)
        {
            bool n = fy < f.ExtentY;
            bool e = fx > Unit - f.ExtentX;
            bool s = fy > Unit - f.ExtentY;
            bool w = fx < f.ExtentX;
            switch (f.Shape)
            {
                case FeatureShape.WholeCellBlock:
                case FeatureShape.WholeCellTop: return true;
                case FeatureShape.StripNorth: return n;
                case FeatureShape.StripEast: return e;
                case FeatureShape.StripSouth: return s;
                case FeatureShape.StripWest: return w;
                case FeatureShape.CornerNorthWest: return n || w;
                case FeatureShape.CornerNorthEast: return n || e;
                case FeatureShape.CornerSouthEast: return s || e;
                case FeatureShape.CornerSouthWest: return s || w;
                default: return false;
            }
        }
    }
}
