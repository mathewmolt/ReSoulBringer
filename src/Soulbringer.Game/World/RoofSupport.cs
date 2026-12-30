// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;
using Soulbringer.Render;

namespace Soulbringer.World
{
    // OB-002 survey geometry. The lowest 16 model units include hand-modelled, uneven eave rings.
    // Check raised wall edges within one half-cell of the eave, rather than unrelated furniture / floors
    // inside a roof's bounding box. Measurements never change placements; runtime patches are explicit.
    public static class RoofSupport
    {
        static readonly string[] roofFamilies = {
            "apothr", "barnr1", "chantr", "farmr3", "fishr", "gettr", "gullr", "hallr", "hamrof",
            "hutr1", "jroof", "manroof", "melisr", "miscr2", "nftop", "nortop2", "prisr", "pubr",
            "roof", "roof1", "roruin", "roruin2", "sbarn", "skiffr", "smithr", "towert", "troof", "wmtop"
        };

        public static bool IsRoof(string name)
        {
            if (name.StartsWith("hutr", StringComparison.OrdinalIgnoreCase) || name.StartsWith("roof", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string family in roofFamilies)
                if (string.Equals(name, family, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static int MinimumWallHeight(string name)
        {
            // Tower roofs sit on the tower, not its adjacent lower battlement. Ruined roof caps sit
            // on the 416-unit walls, not the 208-unit interior feature at ravcar placement 167.
            if (string.Equals(name, "towert", StringComparison.OrdinalIgnoreCase)) return 1000;
            if (string.Equals(name, "roruin2", StringComparison.OrdinalIgnoreCase)) return 300;
            return 128;
        }

        public static List<Vec3> BottomRing(ObModel model, ObjectPlacement p, out double eave)
        {
            double bottom = double.MaxValue;
            foreach (ObVertex v in model.Vertices) bottom = Math.Min(bottom, v.Y);
            eave = p.Height + (float)(bottom * p.ScaleY);
            List<Vec3> points = new List<Vec3>();
            double s = Math.Sin(p.Angle), c = Math.Cos(p.Angle);
            foreach (ObVertex v in model.Vertices)
            {
                if (v.Y > bottom + 16) continue;
                Vec3 q = new Vec3((float)(v.X * p.ScaleX * c + v.Z * p.ScaleZ * s) + p.X,
                    (float)(v.Z * p.ScaleZ * c - v.X * p.ScaleX * s) + p.Y, 0);
                bool found = false;
                foreach (Vec3 a in points) if (a.X == q.X && a.Y == q.Y) found = true;
                if (!found) points.Add(q);
            }
            points.Sort(ComparePoints);
            if (points.Count < 3) return points;
            List<Vec3> hull = new List<Vec3>();
            foreach (Vec3 q in points)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], q) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(q);
            }
            int lower = hull.Count;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                Vec3 q = points[i];
                while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], q) <= 0)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(q);
            }
            hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        static int ComparePoints(Vec3 a, Vec3 b)
        {
            int x = a.X.CompareTo(b.X);
            return x != 0 ? x : a.Y.CompareTo(b.Y);
        }

        static double Cross(Vec3 a, Vec3 b, Vec3 p)
        {
            return (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
        }

        // Wall top segments clipped to the actual eave footprint. All enabled wall endpoints count,
        // including differing heights on sloping ground. WholeCellTop is a platform, not a wall.
        public static bool WallTops(LevelTerrain level, List<Vec3> ring, out double lowest, out double highest, int minimumWallHeight = 128)
        {
            lowest = double.MaxValue; highest = double.MinValue;
            if (ring.Count < 3) return false;
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (Vec3 p in ring)
            {
                x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X);
                y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y);
            }
            int[] xs = new int[6], ys = new int[6];
            for (int row = Math.Max(0, (int)Math.Floor(y0 / 256)); row <= Math.Min(level.Map.Height - 1, (int)(y1 / 256)); row++)
                for (int col = Math.Max(0, (int)Math.Floor(x0 / 256)); col <= Math.Min(level.Map.Width - 1, (int)(x1 / 256)); col++)
                {
                    MapCell cell = level.Map.At(col, row);
                    if (cell.FeatureMask == 0 || cell.FeatureIndex >= level.Features.Length) continue;
                    MapCellFeature f = level.Features[cell.FeatureIndex];
                    if (f.Shape == FeatureShape.WholeCellTop) continue;
                    int n = TerrainMeshBuilder.TopPolygon(f, xs, ys);
                    for (int k = 0; k < n; k++)
                    {
                        int next = (k + 1) % n;
                        if ((cell.FeatureMask & (1 << k)) == 0) continue;
                        // Steps and low furniture are not house walls.
                        if (f.VertexHeight[k] < minimumWallHeight || f.VertexHeight[next] < minimumWallHeight) continue;
                        Vec3 a = new Vec3(col * 256 + xs[k], row * 256 + ys[k], cell.Height + f.VertexHeight[k]);
                        Vec3 b = new Vec3(col * 256 + xs[next], row * 256 + ys[next], cell.Height + f.VertexHeight[next]);
                        if (!Clip(ring, ref a, ref b)) continue;
                        // Sample the clipped edge to catch crossings even when its endpoints are interior.
                        int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)) / 16));
                        for (int j = 0; j <= steps; j++)
                        {
                            float t = (float)j / steps;
                            Vec3 p = new Vec3(a.X+(b.X-a.X)*t, a.Y+(b.Y-a.Y)*t, a.Z+(b.Z-a.Z)*t);
                            if (DistanceToRing(ring, p) > 128.01) continue;
                            lowest = Math.Min(lowest, p.Z); highest = Math.Max(highest, p.Z);
                        }
                    }
                }
            return lowest != double.MaxValue;
        }

        static bool Clip(List<Vec3> ring, ref Vec3 a, ref Vec3 b)
        {
            double start = 0, end = 1;
            for (int i = 0; i < ring.Count; i++)
            {
                Vec3 u = ring[i], v = ring[(i + 1) % ring.Count];
                double ca = Cross(u, v, a), cb = Cross(u, v, b);
                if (ca < 0 && cb < 0) return false;
                if (ca < 0) start = Math.Max(start, ca / (ca - cb));
                if (cb < 0) end = Math.Min(end, ca / (ca - cb));
            }
            if (start > end) return false;
            Vec3 original = a;
            a = new Vec3((float)(original.X + (b.X-original.X)*start), (float)(original.Y + (b.Y-original.Y)*start), (float)(original.Z + (b.Z-original.Z)*start));
            b = new Vec3((float)(original.X + (b.X-original.X)*end), (float)(original.Y + (b.Y-original.Y)*end), (float)(original.Z + (b.Z-original.Z)*end));
            return true;
        }

        static double DistanceToRing(List<Vec3> ring, Vec3 p)
        {
            double distance = double.MaxValue;
            for (int i = 0; i < ring.Count; i++)
            {
                Vec3 a = ring[i], b = ring[(i + 1) % ring.Count];
                double dx = b.X-a.X, dy = b.Y-a.Y;
                double t = Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/(dx*dx+dy*dy), 0, 1);
                double x = p.X-a.X-t*dx, y = p.Y-a.Y-t*dy;
                distance = Math.Min(distance, Math.Sqrt(x*x+y*y));
            }
            return distance;
        }
    }
}
