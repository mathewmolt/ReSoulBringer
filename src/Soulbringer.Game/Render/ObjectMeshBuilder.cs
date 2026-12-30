// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Render
{
    // Builds the triangles of every placed model of a level for one current region (docs/formats/level-objects.md).
    // Region filtering includes the original outdoor large-model pass (0x4dcf20); outdoors = region 0.
    // Each vertex is scaled by (SX, SY up, SZ), rotated about the up axis by the angle and moved to (X, Y, Height).
    // The light of a vertex is the terrain light sampled under it.
    // was: map_draw_visible_cells_and_objects (0x50cf60) pass 2, gfx_transform_and_project_vertices (0x67d120),
    // xform_draw_model_with_mouse_pick (0x557384), map_sample_vertex_light_interp (0x41e028)
    public static class ObjectMeshBuilder
    {
        const int Unit = MapFile.UnitsPerCell;

        public static ObjectMesh Build(LevelTerrain level, LevelObjects objects, ObModelCache models, byte currentRegion)
        {
            return Build(level, objects, models, currentRegion, null);
        }

        // As Build, leaving out the placements flagged in `skip` (door parts, drawn by their door).
        // originalRoofHeights / originalTreeHeights / originalPropHeights: the shipped H without the OB-002 / OB-021 /
        // OB-022 correction.
        public static ObjectMesh Build(LevelTerrain level, LevelObjects objects, ObModelCache models, byte currentRegion, bool[] skip,
            bool originalRoofHeights = false, bool originalTreeHeights = false, bool originalPropHeights = false)
        {
            ObjectMesh mesh = new ObjectMesh();
            for (int i = 0; i < objects.Placements.Count; i++)
            {
                ObjectPlacement p = OriginalBugFixes.StaticPlacement(level, objects, i, originalRoofHeights, originalTreeHeights,
                    originalPropHeights);
                if (p.ModelIndex < 0 || p.ModelIndex >= objects.Models.Count)
                    continue;
                if (skip != null && i < skip.Length && skip[i])
                    continue;
                string name = objects.ModelName(p.ModelIndex);
                ObModel model = models.Get(name);
                if (!PlacementVisible(currentRegion, (byte)p.Region, model))
                {
                    mesh.Skipped++;
                    continue;
                }
                if (model == null)
                {
                    mesh.Missing++;
                    continue;
                }
                AddPlacement(mesh, level.Map, model, p,
                    Soulbringer.Camera.OccluderFade.NeverFades(name) ? 0 : Soulbringer.Camera.OccluderFade.PlacementId(i));
                mesh.Placed++;
            }
            return mesh;
        }

        // The cell pass checks DF (0x50cf60). Outdoors, the later candidate pass draws models whose
        // unscaled horizontal radius truncates to >1000, regardless of DF (0x6865e0 -> 0x4dcf20).
        // This includes market's hutr1 at (18688,14848), tagged DF=1 although its roof is visible outside.
        // Distance fading is applied by the renderer; this is the union of both passes, emitted only once.
        public static bool PlacementVisible(byte currentRegion, byte placementRegion, ObModel model)
        {
            if (RomFile.RegionVisible(currentRegion, placementRegion))
                return true;
            if (currentRegion != 0 || model == null)
                return false;
            foreach (ObVertex v in model.Vertices)
            {
                double x = v.X, z = v.Z;
                if ((int)Math.Sqrt(x * x + z * z) > 1000)
                    return true;
            }
            return false;
        }

        public static void AddPlacement(ObjectMesh mesh, MapFile map, ObModel model, ObjectPlacement p, int occluder = 0)
        {
            double s = Math.Sin(p.Angle);
            double c = Math.Cos(p.Angle);
            // NF-036: each disconnected piece of the model is its own occluder box (piece 0 keeps the placement's
            // id), so a low part of a tall model (the slab inside efens' stone ring) can stay opaque while the
            // stones around it fade (OccluderFade.Tick fades the pieces of a model together, except the low ones).
            int[] piece = occluder != 0 ? Pieces(model) : null;
            int t = 0;
            foreach (ObObject obj in model.Objects)
            {
                for (int k = 0; k < obj.TriangleCount; k++, t++)
                    AddFace(mesh, map, model, obj, model.Triangles[obj.FirstTriangle + k], p, s, c,
                        piece != null ? Soulbringer.Camera.OccluderFade.PieceId(occluder, piece[t]) : occluder);
                for (int k = 0; k < obj.QuadCount; k++, t++)
                    AddFace(mesh, map, model, obj, model.Quads[obj.FirstQuad + k], p, s, c,
                        piece != null ? Soulbringer.Camera.OccluderFade.PieceId(occluder, piece[t]) : occluder);
            }
        }

        // The connected piece (0, 1, ...) of each face in AddPlacement's order (objects, their triangles, then
        // quads): faces sharing a vertex index or a vertex position belong to one piece. Pieces are numbered in
        // order of their first face.
        public static int[] Pieces(ObModel model)
        {
            List<int[]> faces = new List<int[]>();
            foreach (ObObject obj in model.Objects)
            {
                for (int k = 0; k < obj.TriangleCount; k++)
                    faces.Add(Corners(model.Triangles[obj.FirstTriangle + k], obj));
                for (int k = 0; k < obj.QuadCount; k++)
                    faces.Add(Corners(model.Quads[obj.FirstQuad + k], obj));
            }
            int n = model.Vertices.Length;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++)
                parent[i] = i;
            Dictionary<long, int> at = new Dictionary<long, int>();
            for (int i = 0; i < n; i++)
            {
                ObVertex v = model.Vertices[i];
                long key = ((long)v.X & 0x1fffff) | (((long)v.Y & 0x1fffff) << 21)
                    | (((long)v.Z & 0x1fffff) << 42);
                int first;
                if (at.TryGetValue(key, out first))
                    Union(parent, first, i);
                else
                    at[key] = i;
            }
            foreach (int[] f in faces)
                for (int k = 1; k < f.Length; k++)
                    Union(parent, f[0], f[k]);
            Dictionary<int, int> number = new Dictionary<int, int>();
            int[] piece = new int[faces.Count];
            for (int i = 0; i < faces.Count; i++)
            {
                int root = Find(parent, faces[i][0]);
                int id;
                if (!number.TryGetValue(root, out id))
                {
                    id = number.Count;
                    number[root] = id;
                }
                piece[i] = id;
            }
            return piece;
        }

        static int[] Corners(ObFace f, ObObject obj)
        {
            int[] c = new int[f.Corners];
            for (int k = 0; k < f.Corners; k++)
                c[k] = obj.FirstVertex + f.Index[k];
            return c;
        }

        static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        static void Union(int[] parent, int a, int b)
        {
            a = Find(parent, a);
            b = Find(parent, b);
            if (a != b)
                parent[b] = a;
        }

        static void AddFace(ObjectMesh mesh, MapFile map, ObModel model, ObObject obj, ObFace f, ObjectPlacement p, double s, double c, int occluder)
        {
            TerrainVertex[] v = new TerrainVertex[f.Corners];
            for (int k = 0; k < f.Corners; k++)
            {
                ObVertex m = model.Vertices[obj.FirstVertex + f.Index[k]];
                double xm = m.X * p.ScaleX;
                double zm = m.Z * p.ScaleZ;
                float wx = (float)(xm * c + zm * s) + p.X;
                float wy = (float)(zm * c - xm * s) + p.Y;
                float wz = (float)(m.Y * p.ScaleY) + p.Height;
                v[k].Position = new Vec3(wx, wy, wz);
                v[k].U = f.U[k] / 256.0f;
                v[k].V = f.V[k] / 256.0f;
                v[k].Shade = SampleShade(map, (int)wx, (int)wy);
                v[k].LightFrom = VertexLight.Sampled;
                v[k].Light = TerrainMeshBuilder.LightOf(v[k].Shade);
                v[k].Occluder = occluder;
            }
            TerrainMesh target = (f.Flags & 3) != 0 ? mesh.TwoSided : mesh.OneSided;
            System.Collections.Generic.List<TerrainVertex> list = target.Triangles[f.Page & (TerrainMesh.PageCount - 1)];
            list.Add(v[0]);
            list.Add(v[1]);
            list.Add(v[2]);
            if (f.Corners == 4)
            {
                list.Add(v[0]);
                list.Add(v[2]);
                list.Add(v[3]);
            }
        }

        static int Blend53(int a, int b)
        {
            return (sbyte)((5 * a + 3 * b) / 8);
        }

        static int Blend211(int a2, int b, int c)
        {
            return (sbyte)((2 * a2 + b + c) / 4);
        }

        // Terrain light under a world point: the four corner lights of the cell, blended in quarter-cell steps.
        // was: map_sample_vertex_light_interp (0x41e028)
        public static int SampleShade(MapFile map, int x, int y)
        {
            if (x < 0 || y < 0 || x >= (map.Width - 1) * Unit || y >= (map.Height - 1) * Unit)
                return -128;
            int col = x / Unit;
            int row = y / Unit;
            int fx = x & 0xff;
            int fy = y & 0xff;
            int a = map.At(col, row).Shade;
            int b = map.At(col + 1, row).Shade;
            int cc = map.At(col, row + 1).Shade;
            int d = map.At(col + 1, row + 1).Shade;
            if (fx < 0x40)
            {
                if (fy < 0x40) return a;
                if (fy < 0x80) return Blend53(a, cc);
                if (fy < 0xc0) return Blend53(cc, a);
                return cc;
            }
            if (fx < 0x80)
            {
                if (fy < 0x40) return Blend53(a, b);
                if (fy < 0x80) return Blend211(a, b, cc);
                if (fy < 0xc0) return Blend211(cc, a, d);
                return Blend53(cc, d);
            }
            if (fx < 0xc0)
            {
                if (fy < 0x40) return Blend53(b, a);
                if (fy < 0x80) return Blend211(b, a, d);
                if (fy < 0xc0) return Blend211(d, b, cc);
                return Blend53(d, cc);
            }
            if (fy < 0x40) return b;
            if (fy < 0x80) return Blend53(b, d);
            if (fy < 0xc0) return Blend53(d, b);
            return d;
        }
    }
}
