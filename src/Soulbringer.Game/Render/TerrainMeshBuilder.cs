// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Map;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Render
{
    // Builds the terrain triangles of a level as the original draws them for one current region:
    // the ground quad of every cell plus the raised feature faces (docs/formats/terrain.md).
    // was: map_draw_visible_cells_and_objects (0x50cf60), pass 1; map_draw_cell_feature (0x4fb4fc)
    public static class TerrainMeshBuilder
    {
        const int Unit = MapFile.UnitsPerCell;

        public static bool KeepGroundUnderBlocks = true;   // NF-036 underlay under whole-cell blocks; false: none

        public static TerrainMesh Build(LevelTerrain level, byte currentRegion)
        {
            TerrainMesh mesh = new TerrainMesh();
            MapFile map = level.Map;
            // The last row and column only hold corner heights for their neighbours.
            for (int row = 0; row < map.Height - 1; row++)
            {
                for (int col = 0; col < map.Width - 1; col++)
                {
                    int idx = row * map.Width + col;
                    MapCell cell = map.Cells[idx];
                    bool regionOk = RomFile.RegionVisible(currentRegion, level.Rom.Region[idx]);
                    MapCellFeature feature = null;
                    if (cell.FeatureMask != 0 && cell.FeatureIndex < level.Features.Length)
                        feature = level.Features[cell.FeatureIndex];

                    bool showGround = regionOk && cell.HideGround == 0;
                    if (feature != null && feature.Shape == FeatureShape.WholeCellBlock)
                    {
                        // NF-036: the original drops the ground under a block; it goes to the underlay, drawn only
                        // while the block is faded (a faded wall otherwise showed the empty, black inside).
                        if (showGround && KeepGroundUnderBlocks)
                            AddGround(mesh, map, col, row, Soulbringer.Camera.OccluderFade.FeatureId(idx));
                        showGround = false;
                    }
                    if (showGround)
                        AddGround(mesh, map, col, row);
                    if (feature != null)
                    {
                        // A feature of another region still shows its faces on the region border (the outer
                        // walls of a hut seen from outdoors).
                        byte mask = regionOk ? cell.FeatureMask : (byte)(BorderFaces(level, idx, feature.Shape) & cell.FeatureMask);
                        if (mask != 0)
                            AddFeature(mesh, level, col, row, feature, mask, Soulbringer.Camera.OccluderFade.FeatureId(idx));
                    }
                }
            }
            return mesh;
        }

        // Faces of a feature that lie on a region border: the north/east/south/west wall bits of the shape for
        // each neighbour cell in another region. Left/right neighbours are linear indices (no column-edge check),
        // as in the original. Used as the face mask of features outside the current region.
        // was: map_compute_cell_region_border_flags (0x4ad228), map_draw_cell_feature (0x4fb4fc) table 0x34acefc
        public static byte BorderFaces(LevelTerrain level, int cell, FeatureShape shape)
        {
            int left, right, down;
            switch (shape)
            {
                case FeatureShape.CornerNorthWest: left = 0x20; right = 2; down = 0x10; break;
                case FeatureShape.CornerNorthEast: left = 0x20; right = 2; down = 4; break;
                case FeatureShape.CornerSouthWest: left = 0x20; right = 8; down = 0x10; break;
                case FeatureShape.WholeCellTop: return 0;
                default: left = 8; right = 2; down = 4; break;
            }
            byte[] region = level.Rom.Region;
            int width = level.Map.Width;
            int count = width * level.Map.Height;
            int flags = 0;
            if (cell > 0 && region[cell - 1] != region[cell])
                flags += left;
            if (cell + 1 < region.Length && region[cell + 1] != region[cell])
                flags += right;
            if (cell - width >= 0 && region[cell - width] != region[cell])
                flags += 1;
            if (cell + width < count && region[cell + width] != region[cell])
                flags += down;
            return (byte)flags;
        }

        static TerrainVertex Corner(MapFile map, int col, int row, int u, int v)
        {
            MapCell c = map.At(col, row);
            TerrainVertex t = new TerrainVertex();
            t.Position = new Vec3(col * Unit, row * Unit, c.Height);
            t.U = u / 65536.0f / 256.0f;
            t.V = v / 65536.0f / 256.0f;
            t.Light = LightOf(c.Shade);
            t.Shade = c.Shade;
            t.LightFrom = VertexLight.GridVertex;
            t.LightVertex = row * map.Width + col;
            return t;
        }

        // Shade -> grey level: ramp index shade+128; up to 128 it is the index, above it is scaled by 1.5
        // and clamped. 128 means "texture colour unchanged".
        // was: gfx_init_renderer (0x597110), intensity ramp
        public static Color32 LightOf(int shade)
        {
            int i = shade + 128;
            if (i > 128)
            {
                i = (int)(i * 1.5f);
                if (i > 255)
                    i = 255;
            }
            return new Color32((byte)i, (byte)i, (byte)i, 255);
        }

        // Whether the original draws a cell (ground and feature) at all: the four corner lights, faded, add up to more
        // than -507, i.e. not all four are black. A single face that is black at every vertex is still drawn, black:
        // moon's railing piece (52,76) between two lit ones. Lights null: the map's own shades.
        // was: map_draw_visible_cells_and_objects (0x50cf60), sum > -0x1fb
        public const int DarkCellSum = -0x1fb;

        public static bool CellDrawn(MapFile map, Soulbringer.World.LightGrid lights, Soulbringer.Atmosphere.DistanceFade fade, int cell)
        {
            int sum = 0;
            for (int k = 0; k < 4; k++)
            {
                int i = cell + (k & 1) + (k >> 1) * map.Width;
                int s = lights != null ? lights.Shade[i] : map.Cells[i].Shade;
                if (fade != null)
                    s = fade.FadeShade(s, i % map.Width * Unit, i / map.Width * Unit);
                sum += s;
            }
            return sum > DarkCellSum;
        }

        static void AddGround(TerrainMesh mesh, MapFile map, int col, int row, int underlayOf = 0)
        {
            MapCell c = map.At(col, row);
            int[] u = Inset(c.U);
            int[] v = Inset(c.V);
            // Corners in UV order: TL (this cell), TR (+1 column), BR (+1 both), BL (+1 row).
            TerrainVertex tl = Corner(map, col, row, u[0], v[0]);
            TerrainVertex tr = Corner(map, col + 1, row, u[1], v[1]);
            TerrainVertex br = Corner(map, col + 1, row + 1, u[2], v[2]);
            TerrainVertex bl = Corner(map, col, row + 1, u[3], v[3]);
            tl.Cell = tr.Cell = br.Cell = bl.Cell = row * map.Width + col + 1;
            if (underlayOf != 0)
                tl.Occluder = tr.Occluder = br.Occluder = bl.Occluder = underlayOf;
            var list = underlayOf != 0 ? mesh.Underlay[c.Page] : mesh.Triangles[c.Page];
            if ((c.Flags & MapCellFlags.AltDiagonal) != 0 && (c.Flags & MapCellFlags.DrawAsQuad) == 0)
            {
                AddTri(list, tl, tr, bl);
                AddTri(list, tr, br, bl);
            }
            else
            {
                AddTri(list, tl, tr, br);
                AddTri(list, tl, br, bl);
            }
            if (underlayOf == 0)
                mesh.GroundQuads++;
        }

        // Half a texel (16.16) inward at the quad's min and max u (or v). The tiles sit side by side in the 256x256
        // pages and bilinear filtering at the exact tile edge blends in the neighbour tile (the white seams between
        // cells). The original has the same mechanism for its non-order-table path (min +0x8001, max -2) but sets
        // it to 0 for the order-table renderer; we keep the inset for both edges because we always filter.
        // was: gfx_quad_uv_snap_inset (0x4c355c), gfx_init_renderer (0x597110)
        public const int UvInset = 0x8000;

        public static int[] Inset(int[] c)
        {
            int min = c[0], max = c[0];
            for (int i = 1; i < 4; i++)
            {
                if (c[i] < min) min = c[i];
                if (c[i] > max) max = c[i];
            }
            int[] r = new int[4];
            for (int i = 0; i < 4; i++)
            {
                r[i] = c[i];
                if (max - min < 2 * UvInset)
                    continue;
                if (c[i] == min) r[i] += UvInset;
                else if (c[i] == max) r[i] -= UvInset;
            }
            return r;
        }

        static void AddTri(System.Collections.Generic.List<TerrainVertex> list, TerrainVertex a, TerrainVertex b, TerrainVertex c)
        {
            list.Add(a);
            list.Add(b);
            list.Add(c);
        }

        // In-cell (x, y) of the top-polygon vertices of a feature shape. Strips are extent deep from their
        // edge; corner (L) shapes go around the cell edges and back through the inner corner.
        public static int TopPolygon(MapCellFeature f, int[] xs, int[] ys)
        {
            int ex = f.ExtentX;
            int ey = f.ExtentY;
            int fx = Unit - ex;
            int fy = Unit - ey;
            switch (f.Shape)
            {
                case FeatureShape.WholeCellBlock:
                case FeatureShape.WholeCellTop:
                    return Set(xs, ys, 0, 0, Unit, 0, Unit, Unit, 0, Unit);
                case FeatureShape.StripNorth:
                    return Set(xs, ys, 0, 0, Unit, 0, Unit, ey, 0, ey);
                case FeatureShape.StripEast:
                    return Set(xs, ys, fx, 0, Unit, 0, Unit, Unit, fx, Unit);
                case FeatureShape.StripSouth:
                    return Set(xs, ys, 0, fy, Unit, fy, Unit, Unit, 0, Unit);
                case FeatureShape.StripWest:
                    return Set(xs, ys, 0, 0, ex, 0, ex, Unit, 0, Unit);
                case FeatureShape.CornerNorthWest:
                    return Set6(xs, ys, 0, 0, Unit, 0, Unit, ey, ex, ey, ex, Unit, 0, Unit);
                case FeatureShape.CornerNorthEast:
                    return Set6(xs, ys, 0, 0, Unit, 0, Unit, Unit, fx, Unit, fx, ey, 0, ey);
                case FeatureShape.CornerSouthEast:
                    return Set6(xs, ys, fx, 0, Unit, 0, Unit, Unit, 0, Unit, 0, fy, fx, fy);
                case FeatureShape.CornerSouthWest:
                    return Set6(xs, ys, 0, 0, ex, 0, ex, fy, Unit, fy, Unit, Unit, 0, Unit);
            }
            return 0;
        }

        static int Set(int[] xs, int[] ys, int x0, int y0, int x1, int y1, int x2, int y2, int x3, int y3)
        {
            xs[0] = x0; ys[0] = y0; xs[1] = x1; ys[1] = y1;
            xs[2] = x2; ys[2] = y2; xs[3] = x3; ys[3] = y3;
            return 4;
        }

        static int Set6(int[] xs, int[] ys, int x0, int y0, int x1, int y1, int x2, int y2,
                        int x3, int y3, int x4, int y4, int x5, int y5)
        {
            Set(xs, ys, x0, y0, x1, y1, x2, y2, x3, y3);
            xs[4] = x4; ys[4] = y4; xs[5] = x5; ys[5] = y5;
            return 6;
        }

        static void AddFeature(TerrainMesh mesh, LevelTerrain level, int col, int row, MapCellFeature f, byte mask, int occluder)
        {
            MapFile map = level.Map;
            MapCell cell = map.At(col, row);
            int[] xs = new int[6];
            int[] ys = new int[6];
            int n = TopPolygon(f, xs, ys);
            if (n == 0)
                return;
            int cellId = row * map.Width + col + 1;
            float baseX = col * Unit;
            float baseY = row * Unit;

            Vec3[] top = new Vec3[6];
            Vec3[] ground = new Vec3[6];
            int[] light = new int[6];
            for (int i = 0; i < n; i++)
            {
                top[i] = new Vec3(baseX + xs[i], baseY + ys[i], cell.Height + f.VertexHeight[i]);
                ground[i] = new Vec3(baseX + xs[i], baseY + ys[i], GroundHeight(map, col, row, xs[i], ys[i]));
                light[i] = LightCorner(map, col, row, f.Shape, xs[i], ys[i]);
            }

            // Walls: face k joins top edge k -> k+1 down to the ground under it. Shape 9 has no walls: its only face is
            // the top (mask bit 0x10, UV slot 4; k_faces_shape9 of map_draw_cell_feature 0x4fb4fc). Drawing walls
            // from its UV slots 0..3 put stray records on screen: shdock's ship cells hold page 71 there, the red
            // square of the spell sheet tpage71, under the hull (playtest 2026-11-03).
            for (int k = 0; k < n && f.Shape != FeatureShape.WholeCellTop; k++)
            {
                if ((mask & (1 << k)) == 0)
                    continue;
                int k1 = (k + 1) % n;
                AddFace(mesh, level, f.FaceUv[k], top[k1], top[k], ground[k], ground[k1],
                    light[k1], light[k], light[k], light[k1], occluder, cellId);
            }
            if (n == 4)
            {
                if ((mask & 0x10) != 0)
                    AddFace(mesh, level, f.FaceUv[4], top[0], top[1], top[2], top[3], light[0], light[1], light[2], light[3], occluder, cellId);
                return;
            }
            // L shapes: the top is two quads split at the inner corner r.
            int r = InnerCorner(xs, ys);
            int[] q1 = { r, (r + 1) % 6, (r + 2) % 6, (r + 3) % 6 };
            int[] q2 = { (r + 3) % 6, (r + 4) % 6, (r + 5) % 6, r };
            int[] first = Contains(q1, 0) && Contains(q1, 1) ? q1 : q2;
            int[] second = first == q1 ? q2 : q1;
            RotateToStart(first, 0);
            RotateToStart(second, Smallest(second));
            if ((mask & 0x40) != 0)
                AddFace(mesh, level, f.FaceUv[6], top[first[0]], top[first[1]], top[first[2]], top[first[3]],
                    light[first[0]], light[first[1]], light[first[2]], light[first[3]], occluder, cellId);
            if ((mask & 0x80) != 0)
                AddFace(mesh, level, f.FaceUv[7], top[second[0]], top[second[1]], top[second[2]], top[second[3]],
                    light[second[0]], light[second[1]], light[second[2]], light[second[3]], occluder, cellId);
        }

        // The light grid vertex (a corner of the cell) whose light a feature vertex at in-cell (x, y) takes: corners
        // are their own; a coordinate inside the cell goes to the side the shape stands on (east strips and corners to
        // x = 256, north ones to y = 0, ...). Each face vertex of the original names its corner (PV(k, corner) /
        // TV(corner) in the per-shape face tables); this rule gives the same corner for every one of them. Using the
        // cell's own corner for all four (as before) made walls dark or light from the wrong end.
        // was: map_draw_cell_feature (0x4fb4fc), light dword +0x14 of terrain vertex record 0x2f33f4c
        static int LightCorner(MapFile map, int col, int row, FeatureShape shape, int x, int y)
        {
            if (x != 0 && x != Unit)
            {
                bool east = shape == FeatureShape.StripEast || shape == FeatureShape.CornerNorthEast
                    || shape == FeatureShape.CornerSouthEast;
                x = east ? Unit : 0;
            }
            if (y != 0 && y != Unit)
            {
                bool south = shape == FeatureShape.StripSouth || shape == FeatureShape.CornerSouthEast
                    || shape == FeatureShape.CornerSouthWest;
                y = south ? Unit : 0;
            }
            return (row + y / Unit) * map.Width + col + x / Unit;
        }

        // Ground under a top vertex: the terrain corner, or the terrain interpolated along the cell (the
        // file also stores these as extra vertex heights; they are the same linear interpolation).
        static float GroundHeight(MapFile map, int col, int row, int x, int y)
        {
            if ((x == 0 || x == Unit) && (y == 0 || y == Unit))
                return map.At(col + x / Unit, row + y / Unit).Height;
            return TerrainHeight.Bilinear(map, col * Unit + x, row * Unit + y);
        }

        static int InnerCorner(int[] xs, int[] ys)
        {
            for (int i = 0; i < 6; i++)
            {
                if (xs[i] != 0 && xs[i] != Unit && ys[i] != 0 && ys[i] != Unit)
                    return i;
            }
            return 3;
        }

        static bool Contains(int[] a, int v)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == v)
                    return true;
            }
            return false;
        }

        static int Smallest(int[] a)
        {
            int m = a[0];
            for (int i = 1; i < a.Length; i++)
            {
                if (a[i] < m)
                    m = a[i];
            }
            return m;
        }

        static void RotateToStart(int[] a, int v)
        {
            while (a[0] != v)
            {
                int t = a[0];
                a[0] = a[1];
                a[1] = a[2];
                a[2] = a[3];
                a[3] = t;
            }
        }

        // One textured quad with the face's 4 corner UVs (corner k of the quad takes UV k).
        // l0..l3: the light grid vertex of each corner (LightCorner).
        static void AddFace(TerrainMesh mesh, LevelTerrain level, int faceUv, Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3,
                            int l0, int l1, int l2, int l3, int occluder, int cellId)
        {
            if (faceUv >= level.FaceUvs.Length)
                return;
            FaceUv uv = level.FaceUvs[faceUv];
            int[] us = Inset(uv.U);
            int[] vs = Inset(uv.V);
            MapCell[] cells = level.Map.Cells;
            TerrainVertex a = MakeVertex(p0, us, vs, 0, cells[l0].Shade, l0);
            TerrainVertex b = MakeVertex(p1, us, vs, 1, cells[l1].Shade, l1);
            TerrainVertex c = MakeVertex(p2, us, vs, 2, cells[l2].Shade, l2);
            TerrainVertex d = MakeVertex(p3, us, vs, 3, cells[l3].Shade, l3);
            a.Occluder = b.Occluder = c.Occluder = d.Occluder = occluder;
            a.Cell = b.Cell = c.Cell = d.Cell = cellId;
            var list = mesh.Triangles[uv.Page & 0x7f];
            AddTri(list, a, b, c);
            AddTri(list, a, c, d);
            mesh.FeatureFaces++;
        }

        static TerrainVertex MakeVertex(Vec3 p, int[] us, int[] vs, int k, int shade, int lightVertex)
        {
            TerrainVertex t = new TerrainVertex();
            t.Position = p;
            t.U = us[k] / 65536.0f / 256.0f;
            t.V = vs[k] / 65536.0f / 256.0f;
            t.Light = LightOf(shade);
            t.Shade = shade;
            t.LightFrom = VertexLight.GridVertex;
            t.LightVertex = lightVertex;
            return t;
        }
    }
}
