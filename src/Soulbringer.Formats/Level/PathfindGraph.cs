// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Level
{
    // levels/<level>/pathfind.tyy + pathfind.tyz: ai.dll's path-finding data (docs/formats/pathfind.md).
    // .tyy (ai_pathfind_grid_read ai 0x10031260): i32 nIdx, nSeg, nRec, W, H; nSeg x 10-byte wall segments
    // (u8 flags, u8 dir, u16 x0 y0 x1 y1); nRec x 0x30 corner records (+0x18 face byte, +0x1a u16 x, +0x1c u16 y);
    // nIdx x u32 segment indices; W*H u32 counts; W*H u32 first (row-major cells of 256 units).
    // .tyz (ai_load_object_indexed_data ai 0x10033bd0): u32 N vertices, u32 E edges, E x u16 neighbour, E x u32 cost,
    // 4 blocks x (N-1) u16 edge-range offsets for vertices 2..N-1. Vertex v = 2 + corner record (v < 2 + nRec); the
    // rest (object-footprint corners made at load by ai_scan_cells_for_polygon_edges ai 0x10060600) are not decoded.
    public class PathfindGraph
    {
        public const int VertexPush = 0x44;   // a vertex stands this far out from its corner (ai_grid_pos_offset_by_facing ai 0x10036480, d+1)
        public int Width, Height;
        public int VertexCount;               // N (including scratch slots 0, 1 and the undecoded object corners)
        public int StaticCount;               // nRec: vertices 2 .. 2 + nRec - 1 have positions
        public float[] X, Y;                  // per vertex (index 0, 1 unused; NaN when unknown)
        public List<int>[] Neighbours;        // per vertex, edges of all four blocks (positioned vertices only)
        public List<int[]> Walls = new List<int[]>();   // x0 y0 x1 y1

        static readonly int[,] Off = { { -1, -1 }, { 1, -1 }, { 1, 1 }, { -1, 1 }, { 0, -1 }, { 1, 0 }, { 0, 1 }, { -1, 0 } };

        public static PathfindGraph Parse(byte[] tyy, byte[] tyz)
        {
            PathfindGraph g = new PathfindGraph();
            int nIdx = I32(tyy, 0), nSeg = I32(tyy, 4), nRec = I32(tyy, 8);
            g.Width = I32(tyy, 12);
            g.Height = I32(tyy, 16);
            int o = 20;
            for (int i = 0; i < nSeg; i++, o += 10)
                g.Walls.Add(new int[] { U16(tyy, o + 2), U16(tyy, o + 4), U16(tyy, o + 6), U16(tyy, o + 8) });
            int recs = o;
            o += nRec * 0x30 + nIdx * 4 + g.Width * g.Height * 8;
            if (o != tyy.Length)
                throw new FormatException("pathfind.tyy: size " + tyy.Length + ", expected " + o);
            int n = (int)BitConverter.ToUInt32(tyz, 0), e = (int)BitConverter.ToUInt32(tyz, 4);
            if (8 + e * 6 + 8 * (n - 1) != tyz.Length)
                throw new FormatException("pathfind.tyz: size mismatch");
            g.VertexCount = n;
            g.StaticCount = nRec;
            g.X = new float[n];
            g.Y = new float[n];
            for (int v = 0; v < n; v++)
                g.X[v] = g.Y[v] = float.NaN;
            for (int r = 0; r < nRec && 2 + r < n; r++)
            {
                int b = recs + r * 0x30;
                int face = tyy[b + 0x18];
                int x = U16(tyy, b + 0x1a), y = U16(tyy, b + 0x1c);
                if ((face & 0x10) != 0)
                {
                    int f = face & 15;
                    if (f > 7) f = 0;
                    x += Off[f, 0] * VertexPush;
                    y += Off[f, 1] * VertexPush;
                }
                g.X[2 + r] = x;
                g.Y[2 + r] = y;
            }
            g.Neighbours = new List<int>[n];
            int nb = 8, tbl = 8 + e * 6;
            for (int v = 2; v < n; v++)
            {
                g.Neighbours[v] = new List<int>();
                if (!g.Has(v))
                    continue;
                for (int blk = 0; blk < 4; blk++)
                {
                    int s = U16(tyz, tbl + 2 * (blk * (n - 1) + v - 2)), t = U16(tyz, tbl + 2 * (blk * (n - 1) + v - 1));
                    for (int k = s; k < t && k < e; k++)
                    {
                        int u = U16(tyz, nb + 2 * k);
                        if (g.Has(u) && !g.Neighbours[v].Contains(u))
                            g.Neighbours[v].Add(u);
                    }
                }
            }
            return g;
        }

        public bool Has(int v)
        {
            return v >= 2 && v < VertexCount && !float.IsNaN(X[v]);
        }

        static int I32(byte[] d, int o) { return BitConverter.ToInt32(d, o); }
        static int U16(byte[] d, int o) { return BitConverter.ToUInt16(d, o); }
    }
}
