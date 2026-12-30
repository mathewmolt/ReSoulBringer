// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;

namespace Soulbringer.Physics
{
    // Static 2D collision of a level (docs/mechanics/movement.md A7a, B4): the terrain cells' blocking
    // rectangles (TerrainCollision) and the .col shapes of placed objects as polygons and circles in world units
    // (x east, y south), in 256-unit buckets. Movement is a swept move-and-slide for a circle (B4): sweep to the
    // first contact, stop a skin short, project the rest onto the contact tangent, at most 3 times; a final
    // push-out handles starting overlaps. Shapes have no z range: the original's are 2D too (A7a).
    public class CollisionWorld
    {
        const int Bucket = 256;
        public const int MaxPolygonPoints = 32;

        public List<float[]> Polygons = new List<float[]>();   // flat x,y lists, closed
        public List<float[]> Circles = new List<float[]>();    // x, y, radius
        public float MinX, MinY, MaxX = float.MaxValue, MaxY = float.MaxValue;   // map edges (walls)
        public CollisionWorld Extra;   // a second shape set tested after this one (the doors' current poses); may be null
        public const float Skin = 0.5f;
        public int GeometryRevision;   // navigation caches invalidate when shapes are added
        // Terrain cell shapes (TerrainCollision, 9 = open), CellsWide per row; null before AddTerrainCells.
        public byte[] CellShapes;
        public int CellsWide, CellsHigh;
        public int TerrainRectCount;
        Dictionary<int, List<int>> polyBuckets = new Dictionary<int, List<int>>();
        Dictionary<int, List<int>> circleBuckets = new Dictionary<int, List<int>>();

        // Adds the shapes of `col` placed at `p`: points scaled by the placement's x/z scale, rotated by its angle
        // like the model vertices, rects become 4-point polygons. was: xform_place_collision_object (0x67d5c0)
        public void AddStatic(ColFile col, ObjectPlacement p, bool moving = false)
        {
            if (col == null || !col.CanCollide || (!moving && (col.CanMove || col.CanRotate)) || (p.NoCollision & 1) != 0)
                return;
            double s = Math.Sin(p.Angle);
            double c = Math.Cos(p.Angle);
            foreach (ColAxisRect r in col.Rects)
            {
                int x1 = Math.Min(r.X1, r.X2), x2 = Math.Max(r.X1, r.X2);
                int y1 = Math.Min(r.Y1, r.Y2), y2 = Math.Max(r.Y1, r.Y2);
                int[] pts = { x1, y1, x2, y1, x2, y2, x1, y2 };
                AddPolygon(Place(pts, p, s, c));
            }
            foreach (ColPolygon poly in col.Polygons)
            {
                if (poly.Points.Length / 2 > MaxPolygonPoints || poly.Points.Length < 4)
                    continue;
                AddPolygon(Place(poly.Points, p, s, c));
            }
            foreach (ColCircle ci in col.Circles)
            {
                double sx = ci.X * p.ScaleX;
                double sy = ci.Y * p.ScaleZ;
                float wx = (float)(sx * c + sy * s) + p.X;
                float wy = (float)(sy * c - sx * s) + p.Y;
                AddCircle(wx, wy, ci.Radius);
            }
        }

        static float[] Place(int[] pts, ObjectPlacement p, double s, double c)
        {
            float[] w = new float[pts.Length];
            for (int i = 0; i < pts.Length; i += 2)
            {
                double xm = (int)(pts[i] * p.ScaleX);
                double zm = (int)(pts[i + 1] * p.ScaleZ);
                w[i] = (float)(xm * c + zm * s) + p.X;
                w[i + 1] = (float)(zm * c - xm * s) + p.Y;
            }
            return w;
        }

        // Blocking rectangles of every terrain cell (hcoll.dat, invis.dat and the .spt features) and the map edges
        // at the AI grid's size, (W-1) x (H-1) cells. was: level_finish_load_and_init (0x58f810)
        public void AddTerrainCells(MapFile map, MapCellFeature[] features, byte[] hcoll, byte[] invis)
        {
            CellsWide = map.Width - 1;
            CellsHigh = map.Height - 1;
            CellShapes = new byte[CellsWide * CellsHigh];
            MinX = 0;
            MinY = 0;
            MaxX = CellsWide * 256;
            MaxY = CellsHigh * 256;
            for (int cy = 0; cy < CellsHigh; cy++)
            {
                for (int cx = 0; cx < CellsWide; cx++)
                {
                    int ey, ex;
                    byte shape = TerrainCollision.CellShape(map, features, hcoll, invis, cx, cy, out ey, out ex);
                    CellShapes[cy * CellsWide + cx] = shape;
                    foreach (int[] r in TerrainCollision.CellRects(cx, cy, shape, ey, ex))
                    {
                        AddPolygon(new float[] { r[0], r[1], r[2] + 1, r[1], r[2] + 1, r[3] + 1, r[0], r[3] + 1 });
                        TerrainRectCount++;
                    }
                }
            }
        }

        // Shape of the terrain cell under world point (x, y); 9 (open) outside or before AddTerrainCells.
        public byte CellShapeAt(float x, float y)
        {
            int cx = (int)Math.Floor(x / 256), cy = (int)Math.Floor(y / 256);
            if (CellShapes == null || cx < 0 || cy < 0 || cx >= CellsWide || cy >= CellsHigh)
                return TerrainCollision.Open;
            return CellShapes[cy * CellsWide + cx];
        }

        public void AddPolygon(float[] pts)
        {
            int index = Polygons.Count;
            Polygons.Add(pts);
            GeometryRevision++;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < pts.Length; i += 2)
            {
                x0 = Math.Min(x0, pts[i]); x1 = Math.Max(x1, pts[i]);
                y0 = Math.Min(y0, pts[i + 1]); y1 = Math.Max(y1, pts[i + 1]);
            }
            AddToBuckets(polyBuckets, index, x0, y0, x1, y1);
        }

        public void AddCircle(float x, float y, float radius)
        {
            int index = Circles.Count;
            Circles.Add(new float[] { x, y, radius });
            GeometryRevision++;
            AddToBuckets(circleBuckets, index, x - radius, y - radius, x + radius, y + radius);
        }

        static int Key(int bx, int by)
        {
            return by * 65536 + bx;
        }

        static void AddToBuckets(Dictionary<int, List<int>> buckets, int index, float x0, float y0, float x1, float y1)
        {
            for (int by = (int)Math.Floor(y0 / Bucket); by <= (int)Math.Floor(y1 / Bucket); by++)
            {
                for (int bx = (int)Math.Floor(x0 / Bucket); bx <= (int)Math.Floor(x1 / Bucket); bx++)
                {
                    List<int> l;
                    if (!buckets.TryGetValue(Key(bx, by), out l))
                    {
                        l = new List<int>();
                        buckets[Key(bx, by)] = l;
                    }
                    l.Add(index);
                }
            }
        }

        // Moves a circle from (x, y) by (dx, dy) with sliding; returns the new position in x, y.
        public void MoveAndSlide(ref float x, ref float y, float radius, float dx, float dy)
        {
            for (int k = 0; k < 3 && (dx != 0 || dy != 0); k++)
            {
                float t, nx, ny;
                if (!Sweep(x, y, radius, dx, dy, out t, out nx, out ny))
                {
                    x += dx;
                    y += dy;
                    break;
                }
                x += dx * t + nx * Skin;
                y += dy * t + ny * Skin;
                float rx = dx * (1 - t), ry = dy * (1 - t);
                float dot = rx * nx + ry * ny;
                dx = rx - nx * dot;
                dy = ry - ny * dot;
            }
            for (int k = 0; k < 3; k++)
            {
                if (!PushOut(ref x, ref y, radius))
                    break;
            }
        }

        // First contact of a circle at (x, y) moving by (dx, dy): fraction t in [0, 1] and the contact normal
        // (pointing away from the shape). Shapes the circle already overlaps are ignored (PushOut handles them).
        public bool Sweep(float x, float y, float radius, float dx, float dy, out float t, out float nx, out float ny)
        {
            t = 2;
            nx = ny = 0;
            float x0 = Math.Min(x, x + dx) - radius, x1 = Math.Max(x, x + dx) + radius;
            float y0 = Math.Min(y, y + dy) - radius, y1 = Math.Max(y, y + dy) + radius;
            HashSet<int> seen = new HashSet<int>();
            for (int by = (int)Math.Floor(y0 / Bucket); by <= (int)Math.Floor(y1 / Bucket); by++)
            {
                for (int bx = (int)Math.Floor(x0 / Bucket); bx <= (int)Math.Floor(x1 / Bucket); bx++)
                {
                    List<int> l;
                    if (circleBuckets.TryGetValue(Key(bx, by), out l))
                    {
                        foreach (int ci in l)
                        {
                            if (seen.Add(-1 - ci))
                            {
                                float[] c = Circles[ci];
                                SweepCircle(x, y, dx, dy, c[0], c[1], c[2] + radius, ref t, ref nx, ref ny);
                            }
                        }
                    }
                    if (polyBuckets.TryGetValue(Key(bx, by), out l))
                    {
                        foreach (int pi in l)
                        {
                            if (!seen.Add(pi))
                                continue;
                            float[] p = Polygons[pi];
                            int n = p.Length / 2;
                            for (int i = 0, j = n - 1; i < n; j = i++)
                                SweepCapsule(x, y, dx, dy, p[j * 2], p[j * 2 + 1], p[i * 2], p[i * 2 + 1], radius, ref t, ref nx, ref ny);
                        }
                    }
                }
            }
            float et, enx, eny;
            if (Extra != null && Extra.Sweep(x, y, radius, dx, dy, out et, out enx, out eny) && et < t)
            {
                t = et;
                nx = enx;
                ny = eny;
            }
            return t <= 1;
        }

        // Swept axis-aligned body against convex level shapes. Carts keep their full .col rectangle,
        // rather than approximating the long body by the character movement circle.
        public float SweepBox(float x, float y, float hx, float hy, float dx, float dy)
        {
            float hit = 1;
            HashSet<int> seen = new HashSet<int>();
            int x0 = (int)Math.Floor((Math.Min(x, x + dx) - hx) / Bucket);
            int x1 = (int)Math.Floor((Math.Max(x, x + dx) + hx) / Bucket);
            int y0 = (int)Math.Floor((Math.Min(y, y + dy) - hy) / Bucket);
            int y1 = (int)Math.Floor((Math.Max(y, y + dy) + hy) / Bucket);
            for (int by = y0; by <= y1; by++)
            for (int bx = x0; bx <= x1; bx++)
            {
                List<int> indices;
                if (polyBuckets.TryGetValue(Key(bx, by), out indices))
                foreach (int i in indices)
                {
                    if (!seen.Add(i)) continue;
                    float[] p = Polygons[i];
                    float enter = 0, leave = 1;
                    bool clear = false;
                    for (int k = -2; k < p.Length / 2; k++)
                    {
                        float nx, ny;
                        if (k == -2) { nx = 1; ny = 0; }
                        else if (k == -1) { nx = 0; ny = 1; }
                        else
                        {
                            int j = (k + 1) % (p.Length / 2);
                            nx = p[j * 2 + 1] - p[k * 2 + 1];
                            ny = p[k * 2] - p[j * 2];
                        }
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (int j = 0; j < p.Length; j += 2)
                        {
                            float v = p[j] * nx + p[j + 1] * ny;
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                        }
                        float extent = Math.Abs(nx) * hx + Math.Abs(ny) * hy;
                        float a = x * nx + y * ny, speed = dx * nx + dy * ny;
                        lo -= extent; hi += extent;
                        if (Math.Abs(speed) < 0.00001f)
                        {
                            if (a <= lo || a >= hi) { clear = true; break; }
                        }
                        else
                        {
                            float t0 = (lo - a) / speed, t1 = (hi - a) / speed;
                            enter = Math.Max(enter, Math.Min(t0, t1));
                            leave = Math.Min(leave, Math.Max(t0, t1));
                            if (enter >= leave) { clear = true; break; }
                        }
                    }
                    if (!clear) hit = Math.Min(hit, enter);
                }
                if (circleBuckets.TryGetValue(Key(bx, by), out indices))
                foreach (int i in indices)
                {
                    if (!seen.Add(-1 - i)) continue;
                    float[] c = Circles[i];
                    // A circle versus a swept box is a point versus a rounded rectangle.
                    float t = 2, nx = 0, ny = 0;
                    SweepCapsule(c[0], c[1], -dx, -dy, x-hx, y-hy, x+hx, y-hy, c[2], ref t, ref nx, ref ny);
                    SweepCapsule(c[0], c[1], -dx, -dy, x+hx, y-hy, x+hx, y+hy, c[2], ref t, ref nx, ref ny);
                    SweepCapsule(c[0], c[1], -dx, -dy, x+hx, y+hy, x-hx, y+hy, c[2], ref t, ref nx, ref ny);
                    SweepCapsule(c[0], c[1], -dx, -dy, x-hx, y+hy, x-hx, y-hy, c[2], ref t, ref nx, ref ny);
                    hit = Math.Min(hit, t);
                }
            }
            if (Extra != null) hit = Math.Min(hit, Extra.SweepBox(x, y, hx, hy, dx, dy));
            return hit;
        }

        // Moving point (x, y) + s (dx, dy) against a circle of radius r: keeps the earliest hit in t, n.
        static void SweepCircle(float x, float y, float dx, float dy, float cx, float cy, float r,
            ref float t, ref float nx, ref float ny)
        {
            float fx = x - cx, fy = y - cy;
            float a = dx * dx + dy * dy;
            float b = fx * dx + fy * dy;
            float c = fx * fx + fy * fy - r * r;
            if (a <= 0 || c < 0 || b >= 0)
                return;
            float disc = b * b - a * c;
            if (disc < 0)
                return;
            float s = (-b - (float)Math.Sqrt(disc)) / a;
            if (s < 0) s = 0;
            if (s >= t || s > 1)
                return;
            float hx = x + dx * s - cx, hy = y + dy * s - cy;
            float len = (float)Math.Sqrt(hx * hx + hy * hy);
            if (len < 1e-4f)
                return;
            t = s;
            nx = hx / len;
            ny = hy / len;
        }

        // Moving point against the capsule of radius r around segment a-b (an edge swept by the circle).
        static void SweepCapsule(float x, float y, float dx, float dy, float ax, float ay, float bx, float by, float r,
            ref float t, ref float nx, ref float ny)
        {
            float ex = bx - ax, ey = by - ay;
            float l2 = ex * ex + ey * ey;
            if (l2 > 0)
            {
                float len = (float)Math.Sqrt(l2);
                float px = -ey / len, py = ex / len;
                float side = (x - ax) * px + (y - ay) * py;
                if (side < 0)
                {
                    px = -px;
                    py = -py;
                    side = -side;
                }
                float dn = dx * px + dy * py;
                if (side >= r && dn < 0)
                {
                    float s = (side - r) / -dn;
                    if (s < t && s <= 1)
                    {
                        float hx = x + dx * s - ax, hy = y + dy * s - ay;
                        float u = (hx * ex + hy * ey) / l2;
                        if (u >= 0 && u <= 1)
                        {
                            t = s;
                            nx = px;
                            ny = py;
                        }
                    }
                }
            }
            SweepCircle(x, y, dx, dy, ax, ay, r, ref t, ref nx, ref ny);
            SweepCircle(x, y, dx, dy, bx, by, r, ref t, ref nx, ref ny);
        }

        // Occupancy used by routes and reject-on-contact movement, including live door bodies.
        public bool MovementOverlaps(float x, float y, float radius)
        {
            return Overlaps(x, y, radius) || (Extra != null && Extra.MovementOverlaps(x, y, radius));
        }

        // True if a circle at (x, y) overlaps any shape (this set only, not Extra or the map edges).
        public bool Overlaps(float x, float y, float radius)
        {
            float px = x, py = y;
            CollisionWorld extra = Extra;
            float minX = MinX, minY = MinY, maxX = MaxX, maxY = MaxY;
            Extra = null;
            MinX = MinY = float.MinValue;
            MaxX = MaxY = float.MaxValue;
            bool hit = PushOut(ref px, ref py, radius);
            Extra = extra;
            MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
            return hit;
        }

        // Pushes the circle out of every overlapping shape; true if it moved.
        public bool PushOut(ref float x, ref float y, float radius)
        {
            bool moved = false;
            if (x < MinX + radius) { x = MinX + radius; moved = true; }
            if (y < MinY + radius) { y = MinY + radius; moved = true; }
            if (x > MaxX - radius) { x = MaxX - radius; moved = true; }
            if (y > MaxY - radius) { y = MaxY - radius; moved = true; }
            List<int> seen = new List<int>();
            for (int by = (int)Math.Floor((y - radius) / Bucket); by <= (int)Math.Floor((y + radius) / Bucket); by++)
            {
                for (int bx = (int)Math.Floor((x - radius) / Bucket); bx <= (int)Math.Floor((x + radius) / Bucket); bx++)
                {
                    List<int> l;
                    if (circleBuckets.TryGetValue(Key(bx, by), out l))
                    {
                        foreach (int ci in l)
                        {
                            if (seen.Contains(-1 - ci))
                                continue;
                            seen.Add(-1 - ci);
                            if (PushOutCircle(Circles[ci], ref x, ref y, radius))
                                moved = true;
                        }
                    }
                    if (polyBuckets.TryGetValue(Key(bx, by), out l))
                    {
                        foreach (int pi in l)
                        {
                            if (seen.Contains(pi))
                                continue;
                            seen.Add(pi);
                            if (PushOutPolygon(Polygons[pi], ref x, ref y, radius))
                                moved = true;
                        }
                    }
                }
            }
            if (Extra != null && Extra.PushOut(ref x, ref y, radius))
                moved = true;
            return moved;
        }

        static bool PushOutCircle(float[] c, ref float x, ref float y, float radius)
        {
            float dx = x - c[0];
            float dy = y - c[1];
            float r = c[2] + radius;
            float d2 = dx * dx + dy * dy;
            if (d2 >= r * r)
                return false;
            float d = (float)Math.Sqrt(d2);
            if (d < 0.001f)
            {
                dx = 1;
                dy = 0;
                d = 1;
            }
            x = c[0] + dx / d * r;
            y = c[1] + dy / d * r;
            return true;
        }

        // Circle against a polygon: nearest point on the outline; if the centre is inside, push out through the
        // nearest edge, else push away from the nearest point when closer than the radius.
        static bool PushOutPolygon(float[] p, ref float x, ref float y, float radius)
        {
            int n = p.Length / 2;
            float bestD2 = float.MaxValue, bx = 0, by = 0, bex = 0, bey = 0, mx = 0, my = 0;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float ax = p[j * 2], ay = p[j * 2 + 1];
                float cx = p[i * 2], cy = p[i * 2 + 1];
                if ((ay > y) != (cy > y) && x < (cx - ax) * (y - ay) / (cy - ay) + ax)
                    inside = !inside;
                float ex = cx - ax, ey = cy - ay;
                float l2 = ex * ex + ey * ey;
                float t = l2 > 0 ? ((x - ax) * ex + (y - ay) * ey) / l2 : 0;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                float qx = ax + ex * t, qy = ay + ey * t;
                float d2 = (x - qx) * (x - qx) + (y - qy) * (y - qy);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bx = qx;
                    by = qy;
                    bex = ex;
                    bey = ey;
                }
                mx += cx;
                my += cy;
            }
            if (!inside && bestD2 >= radius * radius)
                return false;
            float d = (float)Math.Sqrt(bestD2);
            float nx, ny;
            if (d < 0.001f)
            {
                // Centre exactly on the outline (e.g. the seam between two blocked terrain cells): it overlaps; push
                // out along the edge normal facing away from the polygon's centre. Treating this as free let routes
                // and walkers slip along cell seams straight through walls (Allis through his house).
                float el = (float)Math.Sqrt(bex * bex + bey * bey);
                if (el < 0.001f)
                    return true;
                nx = bey / el;
                ny = -bex / el;
                if (nx * (bx - mx / n) + ny * (by - my / n) < 0)
                {
                    nx = -nx;
                    ny = -ny;
                }
                x = bx + nx * radius;
                y = by + ny * radius;
                return true;
            }
            nx = (x - bx) / d;
            ny = (y - by) / d;
            if (inside)
            {
                nx = -nx;
                ny = -ny;
            }
            x = bx + nx * radius;
            y = by + ny * radius;
            return true;
        }
    }
}
