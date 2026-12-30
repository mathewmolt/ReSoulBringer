// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Physics;

namespace Soulbringer.World
{
    // The level's sections of s_ai.sav (docs/formats/savegame.md 5.7: 1c the cell grid, 2 the placed colliders and the
    // teleport strips, 4 the cell walk keys) built from the level's own data files as the original builds them when it
    // enters the level, for a level no original save was made on. The parts that do not belong to a level (1 and 1b:
    // globals, motion cache, pathfind pairs) are the persons' file's own. The result has no actors.
    // was: level_finish_load_and_init (0x58f810), xform_place_collision_object (0x67d5c0),
    // level_teleports_clamp_and_register_rects (0x680c60), ai_commit_pending_objects_into_new_group (ai:0x100032f0)
    public static class AiLevelBuilder
    {
        // Cell shape 0..9 -> grid type (ai_grid_cell_store_three_layers ai:0x10003cc0, table 0x1007c0e0).
        static readonly uint[] TypeOfShape = { 9, 1, 2, 3, 4, 8, 5, 6, 7, 0 };
        const float AngleUnits = 325.98386f;    // 0x1007c490 (2048 over the editor's 2 pi, 6.28252)

        // doors: s_main's door records (their state is part of the door colliders' flags). Null when the level's files
        // are missing.
        public static AiSaveFile Build(IFileSystem fs, string level, AiSaveFile source, IList<byte[]> doors)
        {
            LevelObjects o = LevelObjects.Load(fs, level, null);
            string stem = "levels/" + level + "/" + o.MapBaseName;
            if (o.MapBaseName == null || !fs.Exists(stem + ".hed") || !fs.Exists(stem + ".map"))
                return null;
            MapFile map = MapFile.Read(fs.ReadAllBytes(stem + ".map"), HedFile.Parse(fs.ReadAllText(stem + ".hed")));
            MapCellFeature[] features = fs.Exists(stem + ".spt") ? FeatureFile.ReadFeatures(fs.ReadAllBytes(stem + ".spt")) : null;

            AiSaveFile f = Globals(source);
            AiKeyPool pool = new AiKeyPool(source);
            Grid(f, map, features, o);
            f.CellWalkKeys = new uint[WalkCount(f)];
            for (int i = 0; i < f.CellWalkKeys.Length; i++)
                f.CellWalkKeys[i] = pool.Next();

            Dictionary<string, ColFile> cols = new Dictionary<string, ColFile>(StringComparer.OrdinalIgnoreCase);
            uint[] doorFlags = DoorFlags(o, level, doors);
            for (int i = 0; i < o.Placements.Count; i++)
                f.Transforms.Add(Placement(fs, level, o, o.Placements[i], doorFlags[i], cols, pool));
            foreach (PointRecord r in o.Tele)
            {
                if (!AiSaveLayout.IsTeleport(r))
                    continue;
                // the near strip (flag 0x200) is written after the far one (0x100): save_write_game_file, rec +0x4c, +0x48
                f.Teleports.Add(Group(new List<AiRecord> { Strip(r, map, false) }, 0x100, true, pool));
                f.Teleports.Add(Group(new List<AiRecord> { Strip(r, map, true) }, 0x200, true, pool));
            }
            return f;
        }

        static AiSaveFile Globals(AiSaveFile s)
        {
            AiSaveFile f = new AiSaveFile();
            f.Version = s.Version;
            f.LevelField64 = s.LevelField64;
            f.LevelTime = s.LevelTime;
            f.LevelField18 = s.LevelField18;
            f.Global4c = s.Global4c;
            f.Global50 = s.Global50;
            f.Global54 = s.Global54;
            f.Words = (ushort[])s.Words.Clone();
            f.Name = s.Name;
            foreach (AiMotionCacheEntry m in s.Motions)
                f.Motions.Add(new AiMotionCacheEntry { Name = m.Name, Field10 = m.Field10, Field08 = m.Field08, Field0c = m.Field0c });
            f.PathfindPairs = new List<AiKeyPair>(s.PathfindPairs);
            return f;
        }

        static void Grid(AiSaveFile f, MapFile map, MapCellFeature[] features, LevelObjects o)
        {
            int w = map.Width - 1, h = map.Height - 1;
            f.MapWidth = w;
            f.MapHeight = h;
            f.MapArray60 = new uint[w * h];
            f.MapArray64 = new uint[w * h];
            f.MapArray68 = new uint[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int ey, ex;
                    byte shape = TerrainCollision.CellShape(map, features, o.Hcoll, o.Invis, x, y, out ey, out ex);
                    f.MapArray60[y * w + x] = TypeOfShape[shape];
                    f.MapArray64[y * w + x] = (uint)ex;
                    f.MapArray68[y * w + x] = (uint)ey;
                }
        }

        // One key per obstacle of the grid: none in an open cell (type 0), two for the corner types 5..8.
        // was: ai_load_keyed_object_auxiliary_entries (ai:0x1000dc90) over every cell
        static int WalkCount(AiSaveFile f)
        {
            int n = 0;
            foreach (uint t in f.MapArray60)
                n += t == 0 ? 0 : t >= 5 && t <= 8 ? 2 : 1;
            return n;
        }

        // The flags of the placements that are door parts (0 = no door): 0x4cf closed, + 0x400 open, + 0x1fc00 locked.
        // was: door_relink_transforms_for_level (0x48d2d0), door_bind_transforms_and_apply_pose (0x487714)
        static uint[] DoorFlags(LevelObjects o, string level, IList<byte[]> doors)
        {
            uint[] flags = new uint[o.Placements.Count];
            foreach (byte[] d in doors)
            {
                if (!string.Equals(SaveBytes.GetString(d, 0xbd, 0x20), level, StringComparison.OrdinalIgnoreCase))
                    continue;
                int state = d[0x91];
                for (int part = 0; part < (sbyte)d[0x90] && part < 4; part++)
                {
                    int at = part * 0x24;
                    for (int k = o.Placements.Count - 1; k >= 0; k--)
                    {
                        ObjectPlacement p = o.Placements[k];
                        if (p.X != SaveBytes.GetInt(d, at + 4) || p.Height != SaveBytes.GetInt(d, at + 8) || p.Y != SaveBytes.GetInt(d, at + 12))
                            continue;
                        flags[k] = 0x4cfu + (state == 0 ? 0x400u : state == 2 ? 0x1fc00u : 0);
                        break;
                    }
                }
            }
            return flags;
        }

        static AiSpatialEntry Placement(IFileSystem fs, string level, LevelObjects o, ObjectPlacement p, uint door, Dictionary<string, ColFile> cols, AiKeyPool pool)
        {
            string model = p.ModelIndex >= 0 && p.ModelIndex < o.Models.Count ? o.Models[p.ModelIndex] : null;
            if ((p.NoCollision & 1) != 0 || model == null)
                return new AiSpatialEntry();
            if (model.EndsWith(".ob", StringComparison.OrdinalIgnoreCase))
                model = model.Substring(0, model.Length - 3);
            ColFile c;
            if (!cols.TryGetValue(model, out c))
            {
                string path = "levels/" + level + "/" + model + ".col";
                cols[model] = c = fs.Exists(path) ? ColFile.Parse(fs.ReadAllText(path), path) : null;
            }
            if (c == null || !c.CanCollide || c.ShapeCount() == 0)
                return new AiSpatialEntry();
            List<AiRecord> shapes = new List<AiRecord>();
            bool rect = false;
            foreach (ColAxisRect r in c.Rects)
            {
                int x1 = Math.Min(r.X1, r.X2), x2 = Math.Max(r.X1, r.X2), y1 = Math.Min(r.Y1, r.Y2), y2 = Math.Max(r.Y1, r.Y2);
                int sx1 = Scale(x1, p.ScaleX), sx2 = Scale(x2, p.ScaleX), sy1 = Scale(y1, p.ScaleZ), sy2 = Scale(y2, p.ScaleZ);
                if (p.Angle != 0)
                    shapes.Add(Polygon(p, new[] { sx1, sy2, sx2, sy2, sx2, sy1, sx1, sy1 }));
                else
                {
                    shapes.Add(Rect(p.X + sx1, p.Y + sy1, p.X + sx2, p.Y + sy2));
                    rect = true;
                }
            }
            foreach (ColPolygon g in c.Polygons)
            {
                int[] pts = new int[g.Points.Length];
                for (int i = 0; i < pts.Length; i++)
                    pts[i] = Scale(g.Points[i], i % 2 == 0 ? p.ScaleX : p.ScaleZ);
                shapes.Add(Polygon(p, pts));
            }
            foreach (ColCircle k in c.Circles)
            {
                double cos = Math.Cos(p.Angle), sin = Math.Sin(p.Angle);
                int sx = Scale(k.X, p.ScaleX), sy = Scale(k.Y, p.ScaleZ);
                AiRecord r = Base(0, (ushort)(p.X + (int)(cos * sx + sin * sy)) << 6, (ushort)(p.Y + (int)(cos * sy - sin * sx)) << 6, 0);
                Add(r, "+0x98", AiFieldKind.U32, (ulong)((uint)(ushort)k.Radius << 6), null);
                shapes.Add(r);
            }
            uint flags = door != 0 ? door : c.CanRotate ? (c.CanMove ? 0u : 0x86u) : c.CanMove ? 8u : 0xcfu;
            if (string.Equals(model, "ewcart", StringComparison.OrdinalIgnoreCase))
                flags |= 4;
            if (string.Equals(model, "nscart", StringComparison.OrdinalIgnoreCase))
                flags |= 2;
            return Group(shapes, flags, rect, pool);
        }

        static int Scale(int v, float s)
        {
            return (int)((double)v * s);
        }

        // was: ai_commit_pending_objects_into_new_group (ai:0x100032f0): the flags every child gets
        static AiSpatialEntry Group(List<AiRecord> shapes, uint flags, bool rect, AiKeyPool pool)
        {
            if (rect)
                flags |= 8;
            if (shapes.Count > 1)
                flags |= 1;
            if ((flags & 6) == 6 && (flags & 8) != 0)
                flags |= 1;
            if ((flags & 1) != 0 && (flags & 0x20c00) == 0)
                flags |= 0x4000;
            if ((flags & 0x4000) != 0 && (flags & 0x100) == 0)
                flags |= 0x1000;    // ai_obj_update_flag_0x1000_from_0x4000 (ai:0x10063110)
            AiSpatialEntry e = new AiSpatialEntry { Key = pool.Next(), VisitKeys = new uint[shapes.Count] };
            for (int i = 0; i < shapes.Count; i++)
            {
                shapes[i].Set("+0x58", flags);
                e.VisitKeys[i] = pool.Next();
            }
            e.Object = new AiRecord("spatial 4");
            Add(e.Object, "kind", AiFieldKind.U16, 4, null);
            Add(e.Object, "+0x10", AiFieldKind.U32, (ulong)shapes.Count, null);
            Add(e.Object, "children", AiFieldKind.Records, 0, shapes);
            return e;
        }

        static AiRecord Base(int kind, int x, int y, int angle)
        {
            AiRecord r = new AiRecord("spatial " + kind);
            Add(r, "kind", AiFieldKind.U16, (ulong)kind, null);
            Add(r, "pos", AiFieldKind.U32Array, 0, new[] { (uint)x, (uint)y, (uint)angle });
            Add(r, "+0x58", AiFieldKind.U32, 0, null);
            Add(r, "+0x74", AiFieldKind.U32, 0x3f800000, null);
            Add(r, "+0x78", AiFieldKind.U16, 0, null);
            Add(r, "+0x7a", AiFieldKind.U16, 0x7ff, null);
            Add(r, "+0x44", AiFieldKind.U32, 0, null);
            return r;
        }

        static AiRecord Polygon(ObjectPlacement p, int[] pts)
        {
            AiRecord r = Base(1, (ushort)p.X << 6, (ushort)p.Y << 6, (int)((double)p.Angle * AngleUnits) & 0x7ff);
            uint[] v = new uint[pts.Length];
            for (int i = 0; i < pts.Length; i++)
                v[i] = (uint)(pts[i] << 6);
            Add(r, "points", AiFieldKind.U32, (ulong)(pts.Length / 2), null);
            Add(r, "+0x98", AiFieldKind.U32Array, 0, v);
            return r;
        }

        // was: ai_add_rect_obstacle (ai:0x10003240), ai_obj_init_rect (ai:0x100667d0)
        static AiRecord Rect(int ax, int ay, int bx, int by)
        {
            int x0 = Math.Min((ushort)ax, (ushort)bx), x1 = Math.Max((ushort)ax, (ushort)bx);
            int y0 = Math.Min((ushort)ay, (ushort)by), y1 = Math.Max((ushort)ay, (ushort)by);
            if (x0 == x1) { if (x0 == 0) x1++; else x0--; }
            if (y0 == y1) { if (y0 == 0) y1++; else y0--; }
            x0 <<= 6; x1 <<= 6; y0 <<= 6; y1 <<= 6;
            int cx = ((x1 - x0) >> 1) + x0, cy = ((y1 - y0) >> 1) + y0;
            AiRecord r = Base(2, cx, cy, 0);
            int[] c = { x0 - cx, y0 - cy, x0 - cx, y1 - cy, x1 - cx, y1 - cy, x1 - cx, y0 - cy };
            uint[] v = new uint[8];
            for (int i = 0; i < 8; i++)
                v[i] = (uint)c[i];
            Add(r, "corners", AiFieldKind.U32Array, 0, v);
            return r;
        }

        // Half of a teleport's rectangle: the half its angle points to, or the opposite one, clamped to the map.
        // was: gfx_rect_to_edges_halve_by_angle (0x5466a0), .._by_opposite_angle (0x546550)
        static AiRecord Strip(PointRecord r, MapFile map, bool opposite)
        {
            double a = r.Angle;
            if (opposite)
            {
                a += Math.PI;
                if (a >= 2 * Math.PI)
                    a -= 2 * Math.PI;
            }
            int x0 = r.X, y0 = r.Y, x1 = r.X + r.W, y1 = r.Y + r.H;
            const double q = Math.PI / 4;
            if (a <= 3 * q && a >= q) x1 = (x0 + x1) / 2;
            else if (a <= 5 * q && a >= 3 * q) y0 = (y0 + y1) / 2;
            else if (a <= 7 * q && a >= 5 * q) x0 = (x0 + x1) / 2;
            else y1 = (y0 + y1) / 2;
            int mx = map.Width * 256 - 0x101, my = map.Height * 256 - 0x101;
            return Rect(Math.Clamp(x0, 0, mx), Math.Clamp(y0, 0, my), Math.Clamp(x1, 0, mx), Math.Clamp(y1, 0, my));
        }

        static void Add(AiRecord r, string name, AiFieldKind kind, ulong value, object data)
        {
            r.Fields.Add(new AiField { Name = name, Kind = kind, Value = value, Data = data });
        }
    }
}
