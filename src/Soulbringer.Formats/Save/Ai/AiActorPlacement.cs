// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // Moving a person in a parsed s_ai.sav so that the ORIGINAL loader puts it at the new spot
    // (docs/formats/savegame.md 5.6). What the loader uses (ai_load_actor_with_optional_spatial_link_and_register
    // ai:0x1000a0d0, then ai_obj_restart_snapshots_and_point_buffers ai:0x100582c0 -> ai_obj_create_state_snapshot
    // ai:0x10052e10):
    //  - map x/y: the collision link's position >> 6 (link "pos", 1/64 map units); without a link and with a non-zero
    //    list node (a dead body) the actor's u16 +0xe0/+0xe2; without both, 100, 100;
    //  - heading: ai_obj_angle_0_2pi ai:0x10054700 = (motion +0xa4 vtable +0x10 at frame +0x168) + float +0x16c;
    //  - both snapshots (+0x28, +0x2c) are rebuilt from those, so their x/y/heading in the file are not read. They are
    //    still written to match (the rebuild reads positions from them).
    // The link is registered in the map (ai_obj_register_in_map_cells_and_list ai:0x10009fe0); a link whose box
    // overlaps another collider is deleted and flagged there, so a moved person must not overlap another person
    // (no sample has two linked persons closer than 100 on both axes).
    public static class AiActorPlacement
    {
        // Only the kind-0 box link (every living person in the samples) and the link-less dead body are moved.
        public static bool CanMove(AiActorEntry a)
        {
            if (a == null || a.Actor == null || a.Position == null || a.Goal == null)
                return false;
            if (a.Link == null || a.Link.Key == 0)
                return a.ListNode != 0 && a.Actor.Find("+0xe0") != null;
            AiRecord o = a.Link.Object;
            return o != null && o.U32("kind") == 0 && o.Find("pos") != null && o.Find("+0x98") != null;
        }

        public static bool HasBox(AiActorEntry a)
        {
            return a != null && a.Link != null && a.Link.Key != 0 && a.Link.Object != null && a.Link.Object.U32("kind") == 0
                && a.Link.Object.Find("pos") != null;
        }

        // The map position the original loader gives the actor.
        public static int MapX(AiActorEntry a)
        {
            if (HasBox(a))
                return (int)((uint[])a.Link.Object.Find("pos").Data)[0] >> 6;
            return a.ListNode != 0 ? (int)a.Actor.U32("+0xe0") : 100;
        }

        public static int MapY(AiActorEntry a)
        {
            if (HasBox(a))
                return (int)((uint[])a.Link.Object.Find("pos").Data)[1] >> 6;
            return a.ListNode != 0 ? (int)a.Actor.U32("+0xe2") : 100;
        }

        // Half the box side in 1/64 units: ai_file_read_obj builds the box with ai_obj_init_box(x, y, +0x98 >> 6),
        // corners at +-(+0x98 >> 6) * 0x40.
        static long Half(AiActorEntry a)
        {
            return (long)(a.Link.Object.U32("+0x98") >> 6) << 6;
        }

        // Would a's box at (x, y) (map units) overlap b's box (both kind-0 links)? Touching counts as overlapping.
        public static bool Overlaps(AiActorEntry a, float x, float y, AiActorEntry b)
        {
            if (!HasBox(a) || !HasBox(b) || ReferenceEquals(a, b))
                return false;
            uint[] q = (uint[])b.Link.Object.Find("pos").Data;
            long ax = (long)Math.Round(x * 64.0), ay = (long)Math.Round(y * 64.0);
            long r = Half(a) + Half(b);
            return Math.Abs(ax - (int)q[0]) <= r && Math.Abs(ay - (int)q[1]) <= r;
        }

        // Moves the actor to map (x, y) with the given heading (radians). False (nothing changed) when CanMove is false.
        public static bool Move(AiActorEntry a, float x, float y, float heading)
        {
            if (!CanMove(a))
                return false;
            ushort ux = Clamp(x), uy = Clamp(y);
            float h = Wrap(heading);
            AiRecord pos = a.Position;
            float oldH = pos.F32("+0x24");
            int oldX = (int)pos.U32("+0x28"), oldY = (int)pos.U32("+0x2a");
            if (HasBox(a))
            {
                uint[] p = (uint[])a.Link.Object.Find("pos").Data;
                // keep the sub-unit bits when the map unit does not change (a turn only)
                if ((int)p[0] >> 6 != ux)
                    p[0] = (uint)(ux << 6);
                if ((int)p[1] >> 6 != uy)
                    p[1] = (uint)(uy << 6);
            }
            else
            {
                a.Actor.Set("+0xe0", ux);
                a.Actor.Set("+0xe2", uy);
            }
            // heading = motion term (unchanged: same motion and frame) + +0x16c
            float delta = h - Wrap(oldH);
            if (Math.Abs(delta) > 1e-6f)
                SetF32(a.Actor, "+0x16c", Wrap(a.Actor.F32("+0x16c") + delta));
            foreach (AiRecord s in new[] { pos, a.Goal })
            {
                SetF32(s, "+0x24", h);
                s.Set("+0x28", ux);
                s.Set("+0x2a", uy);
            }
            // the capture points are world positions (x, height, y): moved along (not rotated)
            float dx = ux - oldX, dy = uy - oldY;
            foreach (string n in new[] { "array+0xe4", "array+0xe8" })
            {
                AiField f = a.Actor.Find(n);
                uint[] arr = f != null ? f.Data as uint[] : null;
                if (arr == null || (dx == 0 && dy == 0))
                    continue;
                for (int i = 0; i + 2 < arr.Length; i += 3)
                {
                    if (arr[i] == 0 && arr[i + 1] == 0 && arr[i + 2] == 0)
                        continue;   // never-ran actors keep all-zero arrays
                    arr[i] = Bits(BitConverter.Int32BitsToSingle((int)arr[i]) + dx);
                    arr[i + 2] = Bits(BitConverter.Int32BitsToSingle((int)arr[i + 2]) + dy);
                }
            }
            return true;
        }

        // Places the wanted moves (actor index -> x, y, heading) so that no two linked persons overlap: moves that would
        // overlap are retried after the others, then at the nearest free spot 1..2 box sides away (8 directions);
        // a person with no free spot keeps the file's position. Order: `first` (the hero), then by index.
        // Returns the indices actually moved and the spot each got.
        public static Dictionary<int, float[]> Place(AiSaveFile f, IDictionary<int, float[]> want, int first)
        {
            Dictionary<int, float[]> done = new Dictionary<int, float[]>();
            placed = null;
            List<int> order = new List<int>(want.Keys);
            order.Sort();
            if (order.Remove(first))
                order.Insert(0, first);
            List<int> later = new List<int>();
            foreach (int i in order)
            {
                float[] w = want[i];
                if (TryMove(f, i, w[0], w[1], w[2]))
                    done[i] = w;
                else
                    later.Add(i);
            }
            List<int> last = new List<int>();
            foreach (int i in later)
            {
                float[] w = want[i];
                if (TryMove(f, i, w[0], w[1], w[2]))
                    done[i] = w;
                else
                    last.Add(i);
            }
            foreach (int i in last)
            {
                float[] w = want[i];
                AiActorEntry a = f.Actors[i];
                if (!HasBox(a))
                    continue;
                float side = 2 * (a.Link.Object.U32("+0x98") >> 6) + 2;
                bool ok = false;
                for (int k = 1; k <= 2 && !ok; k++)
                {
                    for (int d = 0; d < 8 && !ok; d++)
                    {
                        double ang = d * Math.PI / 4;
                        float x = w[0] + (float)(Math.Cos(ang) * side * k), y = w[1] + (float)(Math.Sin(ang) * side * k);
                        if (TryMove(f, i, x, y, w[2]))
                        {
                            done[i] = new[] { x, y, w[2] };
                            ok = true;
                        }
                    }
                }
            }
            return done;
        }


        // The static grid obstacles the original builds from section 1c before it loads the actors
        // (ai_level_load_from_open_file ai:0x1000a290 -> ai_grid_create_all_obstacles ai:0x10031750 ->
        // ai_grid_cell_create_obstacles ai:0x10031690): per cell (column j, row i; index i * w + j) type = +0x60,
        // sx = +0x64, sy = +0x68 (a 1 becomes 2), up to two rects (ai_grid_cell_create_primary_obstacle /
        // _secondary_obstacle, ai_obj_init_rect(x0, y0, x1, y1) in map units, flags 0x60c1: they collide with persons).
        // Rects of cell (j, i) as {x0, y0, x1, y1}.
        public static List<int[]> CellObstacles(AiSaveFile f, int j, int i)
        {
            List<int[]> list = new List<int[]>();
            if (f.MapArray60 == null || j < 0 || i < 0 || j >= f.MapWidth || i >= f.MapHeight)
                return list;
            int k = i * f.MapWidth + j;
            int t = (int)f.MapArray60[k], sx = (int)f.MapArray64[k], sy = (int)f.MapArray68[k];
            if (t < 1 || t > 9)
                return list;
            if (sx == 1) sx = 2;
            if (sy == 1) sy = 2;
            int x = j * 256, y = i * 256;
            switch (t)
            {
                case 1: case 5: list.Add(new[] { x, y, x + 255, y + sy - 1 }); break;
                case 2: case 6: list.Add(new[] { x + 256 - sx, y, x + 255, y + 255 }); break;
                case 3: case 7: list.Add(new[] { x, y + 256 - sy, x + 255, y + 255 }); break;
                case 4: case 8: list.Add(new[] { x, y, x + sx - 1, y + 255 }); break;
                case 9: list.Add(new[] { x, y, x + 255, y + 255 }); break;
            }
            switch (t)
            {
                case 5: list.Add(new[] { x + 256 - sx, y + sy, x + 255, y + 255 }); break;
                case 6: list.Add(new[] { x, y + 256 - sy, x + 256 - sx, y + 255 }); break;
                case 7: list.Add(new[] { x, y, x + sx - 1, y + 256 - sy }); break;
                case 8: list.Add(new[] { x + sx, y, x + 255, y + sy - 1 }); break;
            }
            return list;
        }

        // Would a box of half side `half` (map units) centred at (x, y) overlap a grid obstacle? Touching counts.
        public static bool HitsObstacle(AiSaveFile f, int x, int y, int half)
        {
            if (f.MapArray60 == null || f.MapWidth <= 0)
                return false;
            int bx0 = x - half, by0 = y - half, bx1 = x + half, by1 = y + half;
            for (int j = Math.Max(0, (bx0 >> 8) - 1); j <= Math.Min(f.MapWidth - 1, (bx1 >> 8) + 1); j++)
                for (int i = Math.Max(0, (by0 >> 8) - 1); i <= Math.Min(f.MapHeight - 1, (by1 >> 8) + 1); i++)
                    foreach (int[] r in CellObstacles(f, j, i))
                        if (bx0 <= r[2] && r[0] <= bx1 && by0 <= r[3] && r[1] <= by1)
                            return true;
            return false;
        }


        // The level's placed colliders (section 2: transforms and teleports, groups expanded) as map-unit boxes
        // {x0, y0, x1, y1}: pos (1/64 units) plus the geometry's offsets (kind 0: +-(+0x98 >> 6); kind 1 points, kind 2
        // corners), an axis-aligned hull when the angle +0x78 is 0, else a square of the farthest offset. Objects whose
        // flags +0x58 have 0x800 or 0x300 never collide (ai_collision_filter_accept_candidate_vs_global_obj ai:0x1001a850).
        public static List<int[]> PlacedColliders(AiSaveFile f)
        {
            List<int[]> list = new List<int[]>();
            List<AiRecord> todo = new List<AiRecord>();
            foreach (AiSpatialEntry e in f.Transforms) if (e.Object != null) todo.Add(e.Object);
            foreach (AiSpatialEntry e in f.Teleports) if (e.Object != null) todo.Add(e.Object);
            while (todo.Count > 0)
            {
                AiRecord r = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                AiField kids = r.Find("children");
                if (kids != null) { todo.AddRange((List<AiRecord>)kids.Data); continue; }
                AiField pf = r.Find("pos");
                if (pf == null || (r.U32("+0x58") & 0xb00) != 0)
                    continue;
                uint[] pos = (uint[])pf.Data;
                long cx = (int)pos[0], cy = (int)pos[1];
                long minx, miny, maxx, maxy;
                int kind = (int)r.U32("kind");
                if (kind == 0)
                {
                    long h = (long)(r.U32("+0x98") >> 6) << 6;
                    minx = miny = -h; maxx = maxy = h;
                }
                else
                {
                    AiField g = r.Find(kind == 1 ? "+0x98" : "corners");
                    if (g == null || !(g.Data is uint[])) continue;
                    uint[] v = (uint[])g.Data;
                    minx = miny = long.MaxValue; maxx = maxy = long.MinValue;
                    for (int i = 0; i + 1 < v.Length; i += 2)
                    {
                        minx = Math.Min(minx, (int)v[i]); maxx = Math.Max(maxx, (int)v[i]);
                        miny = Math.Min(miny, (int)v[i + 1]); maxy = Math.Max(maxy, (int)v[i + 1]);
                    }
                    if (minx == long.MaxValue) continue;
                }
                if (r.U32("+0x78") != 0)
                {
                    long m = Math.Max(Math.Max(Math.Abs(minx), Math.Abs(maxx)), Math.Max(Math.Abs(miny), Math.Abs(maxy)));
                    minx = miny = -m; maxx = maxy = m;
                }
                list.Add(new[] { (int)((cx + minx) >> 6), (int)((cy + miny) >> 6), (int)((cx + maxx) >> 6), (int)((cy + maxy) >> 6) });
            }
            return list;
        }

        public static bool HitsPlaced(List<int[]> placed, int x, int y, int half)
        {
            foreach (int[] r in placed)
                if (x - half <= r[2] && r[0] <= x + half && y - half <= r[3] && r[1] <= y + half)
                    return true;
            return false;
        }

        public static int HalfSide(AiActorEntry a)
        {
            return (int)(a.Link.Object.U32("+0x98") >> 6);
        }

        [ThreadStatic] static List<int[]> placed;

        static bool TryMove(AiSaveFile f, int i, float x, float y, float h)
        {
            AiActorEntry a = f.Actors[i];
            if (!CanMove(a))
                return false;
            if (HasBox(a))
            {
                if (x < 1 || y < 1 || x > 0xfffe || y > 0xfffe)
                    return false;
                if (HitsObstacle(f, Clamp(x), Clamp(y), HalfSide(a)))
                    return false;
                if (placed == null)
                    placed = PlacedColliders(f);
                if (HitsPlaced(placed, Clamp(x), Clamp(y), HalfSide(a)))
                    return false;
                foreach (AiActorEntry b in f.Actors)
                {
                    if (Overlaps(a, Clamp(x), Clamp(y), b))
                        return false;
                }
            }
            return Move(a, x, y, h);
        }

        static ushort Clamp(float v)
        {
            return (ushort)Math.Max(1, Math.Min(0xfffe, (int)Math.Round(v)));
        }

        public static float Wrap(float h)
        {
            double t = h % (2 * Math.PI);
            if (t < 0)
                t += 2 * Math.PI;
            return (float)t;
        }

        static uint Bits(float v)
        {
            return (uint)BitConverter.SingleToInt32Bits(v);
        }

        static void SetF32(AiRecord r, string name, float v)
        {
            r.Set(name, Bits(v));
        }
    }
}
