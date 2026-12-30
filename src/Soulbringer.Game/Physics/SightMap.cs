// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Map;

namespace Soulbringer.Physics
{
    // What blocks a person's view (docs/mechanics/person-control.md C). Only ai objects with flag 0x2000
    // (OBSTRUCTSVISIBILITY) do, and only the terrain cells' rectangles get it: not water and other hand-flagged
    // cells, invisible walls, features lower than 350, placed objects (.col), doors or persons.
    // was: level_finish_load_and_init (0x58f810), second pass; ai_obj_get_flag_bit13_of_58_stdcall (ai 0x10032360)
    public class SightMap
    {
        public const float Clearance = 67.0f;   // the ai map's +0x88 (ai 0x10003d30): blocks count this much larger

        readonly Dictionary<int, List<int[]>> cells = new Dictionary<int, List<int[]>>();
        public int RectCount;

        public static SightMap Build(MapFile map, MapCellFeature[] features, byte[] hcoll, byte[] invis)
        {
            SightMap s = new SightMap();
            for (int cy = 0; cy < map.Height - 1; cy++)
            {
                for (int cx = 0; cx < map.Width - 1; cx++)
                {
                    if (!Obstructs(map, features, invis, cx, cy))
                        continue;
                    int extentY, extentX;
                    byte shape = TerrainCollision.CellShape(map, features, hcoll, invis, cx, cy, out extentY, out extentX);
                    foreach (int[] r in TerrainCollision.CellRects(cx, cy, shape, extentY, extentX))
                        s.Add(cx, cy, r);
                }
            }
            return s;
        }

        // A drawn feature of at least LowFeatureHeight outside the invisible walls. A hand-flagged feature cell is
        // open already (TerrainCollision.CellShape).
        static bool Obstructs(MapFile map, MapCellFeature[] features, byte[] invis, int cx, int cy)
        {
            int idx = map.Width * cy + cx;
            if (invis != null && idx * 4 + 3 < invis.Length && invis[idx * 4] != 0)
                return false;
            MapCell cell = map.Cells[idx];
            return cell.FeatureMask != 0 && features != null && cell.FeatureIndex < features.Length
                && features[cell.FeatureIndex].VertexHeight[0] >= TerrainCollision.LowFeatureHeight;
        }

        // A blocking rectangle (inclusive world bounds x0, y0, x1, y1) inside cell (cx, cy).
        public void Add(int cx, int cy, int[] rect)
        {
            List<int[]> l;
            if (!cells.TryGetValue(Key(cx, cy), out l))
            {
                l = new List<int[]>();
                cells[Key(cx, cy)] = l;
            }
            l.Add(rect);
            RectCount++;
        }

        static int Key(int cx, int cy)
        {
            return cy * 65536 + cx;
        }

        // True if nothing blocks the view between two points.
        // was: ai_spatial_segment_query (ai 0x1005ef60), ai_raycast_polygon_edges (ai 0x1005ed70)
        // The original's people keep farther from walls than the rebuild's 32-unit bodies may: an end standing
        // closer to a block than Clearance reduces it to that distance, or hugging a wall would hide a person.
        public bool Clear(float x0, float y0, float x1, float y1)
        {
            if (RectCount == 0)
                return true;
            List<int[]> near = Near(x0, y0, x1, y1);
            float clearance = Clearance;
            foreach (int[] r in near)
                clearance = Math.Min(clearance, Math.Min(Distance(r, x0, y0), Distance(r, x1, y1)));
            foreach (int[] r in near)
            {
                if (Crosses(r, clearance, x0, y0, x1, y1))
                    return false;
            }
            return true;
        }

        List<int[]> Near(float x0, float y0, float x1, float y1)
        {
            List<int[]> near = new List<int[]>();
            int cx0 = Cell(Math.Min(x0, x1) - Clearance), cx1 = Cell(Math.Max(x0, x1) + Clearance);
            int cy0 = Cell(Math.Min(y0, y1) - Clearance), cy1 = Cell(Math.Max(y0, y1) + Clearance);
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    List<int[]> l;
                    if (cells.TryGetValue(Key(cx, cy), out l))
                        near.AddRange(l);
                }
            }
            return near;
        }

        static int Cell(float v)
        {
            return (int)Math.Floor(v / 256);
        }

        // Distance from a point to the rectangle along the farther axis (the size of the square grown around it).
        static float Distance(int[] r, float x, float y)
        {
            float dx = Math.Max(0, Math.Max(r[0] - x, x - (r[2] + 1)));
            float dy = Math.Max(0, Math.Max(r[1] - y, y - (r[3] + 1)));
            return Math.Max(dx, dy);
        }

        // The segment passes through the inside of the rectangle grown by `grow` on every side.
        static bool Crosses(int[] r, float grow, float x0, float y0, float x1, float y1)
        {
            float enter = 0, leave = 1;
            return Clip(x0, x1 - x0, r[0] - grow, r[2] + 1 + grow, ref enter, ref leave)
                && Clip(y0, y1 - y0, r[1] - grow, r[3] + 1 + grow, ref enter, ref leave)
                && enter < leave;
        }

        static bool Clip(float from, float delta, float min, float max, ref float enter, ref float leave)
        {
            if (delta == 0)
                return from > min && from < max;
            float a = (min - from) / delta, b = (max - from) / delta;
            enter = Math.Max(enter, Math.Min(a, b));
            leave = Math.Min(leave, Math.Max(a, b));
            return enter < leave;
        }
    }
}
