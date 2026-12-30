// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // Fresh object keys for records copied into a file (docs/formats/savegame.md 5.7). A key is only a lookup value for
    // the loader (5.4), so any non-zero value no other object of the file uses will do; every value the file holds as
    // a key (shared objects of every family, spatial keys and visit keys, pathfind pairs, motion cache entries, cell
    // walk keys, list nodes) is avoided, so the new keys are unique across families too.
    public class AiKeyPool
    {
        readonly HashSet<uint> used = new HashSet<uint>();
        uint next = 0x40000010;

        public AiKeyPool() { }

        public AiKeyPool(AiSaveFile f)
        {
            Reserve(f);
        }

        public void Reserve(AiSaveFile f)
        {
            foreach (AiKeyPair p in f.PathfindPairs) { used.Add(p.A); used.Add(p.B); }
            foreach (AiMotionCacheEntry m in f.Motions) { used.Add((uint)m.Field08); used.Add((uint)m.Field0c); }
            foreach (uint k in f.CellWalkKeys) used.Add(k);
            foreach (AiSpatialEntry e in f.Transforms) Reserve(e);
            foreach (AiSpatialEntry e in f.Teleports) Reserve(e);
            HashSet<AiShared> seen = new HashSet<AiShared>();
            foreach (AiActorEntry a in f.Actors)
            {
                Reserve(a.Link);
                used.Add(a.ListNode);
                ReserveRefs(a.Actor, seen);
            }
        }

        void Reserve(AiSpatialEntry e)
        {
            if (e == null) return;
            used.Add(e.Key);
            foreach (uint k in e.VisitKeys) used.Add(k);
        }

        void ReserveRefs(AiRecord r, HashSet<AiShared> seen)
        {
            if (r == null) return;
            foreach (AiField f in r.Fields)
            {
                if (f.Kind == AiFieldKind.Record) ReserveRefs((AiRecord)f.Data, seen);
                else if (f.Kind == AiFieldKind.Records) foreach (AiRecord c in (List<AiRecord>)f.Data) ReserveRefs(c, seen);
                else if (f.Kind == AiFieldKind.Ref)
                {
                    AiRef x = (AiRef)f.Data;
                    used.Add(x.Key);
                    if (x.Target != null && seen.Add(x.Target)) ReserveRefs(x.Target.Body, seen);
                }
            }
        }

        public uint Next()
        {
            while (used.Contains(next) || next == 0)
                next += 0x10;
            uint k = next;
            used.Add(k);
            next += 0x10;
            return k;
        }
    }

    // Copies actor records from one parsed s_ai.sav (the source) into another (the destination) the way the
    // destination's loader needs them (docs/formats/savegame.md 5.7):
    //  - every shared object the record reaches is copied once per source object and gets a fresh key (one map per
    //    family; a dword that repeats a reference's key right before it is renamed with it), spatial links too;
    //  - the keys that name ai.dll's static motion data are translated: resource "source" keys (pathfind motion
    //    keys, pair index -> the destination's pair) or motion cache entries (by name; a missing entry is appended),
    //    and the aux keys (resource aux, poly aux+0x34, actor +0xa0 when +0xa8 != 0, +0x194) the same way.
    // Valid is false when the two files' pathfind pairs do not have the same shape; a key that cannot be translated
    // makes Clone return null (Problem says why).
    public class AiKeyRemap
    {
        readonly AiSaveFile src, dst;
        readonly AiKeyPool pool;
        readonly Dictionary<uint, uint> pairA = new Dictionary<uint, uint>(), pairB = new Dictionary<uint, uint>();
        readonly Dictionary<uint, AiMotionCacheEntry> motion08 = new Dictionary<uint, AiMotionCacheEntry>(), motion0c = new Dictionary<uint, AiMotionCacheEntry>();
        readonly Dictionary<AiMotionCacheEntry, AiMotionCacheEntry> motions = new Dictionary<AiMotionCacheEntry, AiMotionCacheEntry>();
        readonly Dictionary<AiShared, AiShared> shared = new Dictionary<AiShared, AiShared>();
        readonly Dictionary<uint, uint>[] keys;
        readonly Dictionary<uint, uint> spatial = new Dictionary<uint, uint>();
        public bool Valid = true;
        public string Problem;

        public AiKeyRemap(AiSaveFile src, AiSaveFile dst, AiKeyPool pool)
        {
            this.src = src;
            this.dst = dst;
            this.pool = pool;
            int n = Enum.GetValues(typeof(AiFamily)).Length;
            keys = new Dictionary<uint, uint>[n];
            for (int i = 0; i < n; i++) keys[i] = new Dictionary<uint, uint>();
            if (src.PathfindPairs.Count != dst.PathfindPairs.Count)
            {
                Valid = false;
                Problem = "pathfind pair counts differ (" + src.PathfindPairs.Count + ", " + dst.PathfindPairs.Count + ")";
                return;
            }
            // the pairs come from the same mcap data in every session (5.5): the same node at the same index; a key
            // that repeats in one file must repeat at the same indices in the other
            for (int i = 0; i < src.PathfindPairs.Count; i++)
            {
                if (!Bind(pairA, src.PathfindPairs[i].A, dst.PathfindPairs[i].A) || !Bind(pairB, src.PathfindPairs[i].B, dst.PathfindPairs[i].B))
                {
                    Valid = false;
                    Problem = "pathfind pair " + i + " does not match";
                    return;
                }
            }
            foreach (AiMotionCacheEntry m in src.Motions)
            {
                if (!motion08.ContainsKey((uint)m.Field08)) motion08[(uint)m.Field08] = m;
                if (!motion0c.ContainsKey((uint)m.Field0c)) motion0c[(uint)m.Field0c] = m;
            }
        }

        static bool Bind(Dictionary<uint, uint> map, uint a, uint b)
        {
            uint have;
            if (map.TryGetValue(a, out have)) return have == b;
            map[a] = b;
            return true;
        }

        // A copy of src's actor entry with every key translated; null when one cannot be (Problem).
        public AiActorEntry Clone(AiActorEntry a)
        {
            if (!Valid) return null;
            Problem = null;
            AiActorEntry e = new AiActorEntry();
            e.Link = CloneSpatial(a.Link);
            e.ListNode = a.ListNode;
            e.PointCount = a.PointCount;
            e.Actor = CloneRecord(a.Actor);
            return Problem == null ? e : null;
        }

        AiSpatialEntry CloneSpatial(AiSpatialEntry s)
        {
            AiSpatialEntry e = new AiSpatialEntry();
            if (s == null || s.Key == 0)
                return e;
            e.Key = SpatialKey(s.Key);
            e.Object = CloneRecord(s.Object);
            e.VisitKeys = new uint[s.VisitKeys.Length];
            for (int i = 0; i < s.VisitKeys.Length; i++)
                e.VisitKeys[i] = SpatialKey(s.VisitKeys[i]);
            return e;
        }

        uint SpatialKey(uint k)
        {
            if (k == 0) return 0;
            uint v;
            if (!spatial.TryGetValue(k, out v))
                spatial[k] = v = pool.Next();
            return v;
        }

        AiRecord CloneRecord(AiRecord r)
        {
            if (r == null) return null;
            AiRecord c = new AiRecord(r.Type);
            for (int i = 0; i < r.Fields.Count; i++)
            {
                AiField f = r.Fields[i];
                AiField g = new AiField { Name = f.Name, Kind = f.Kind, Value = f.Value, Data = f.Data };
                switch (f.Kind)
                {
                    case AiFieldKind.U32:
                        {
                            AiField next = i + 1 < r.Fields.Count ? r.Fields[i + 1] : null;
                            if (f.Value != 0 && next != null && next.Kind == AiFieldKind.Ref && ((AiRef)next.Data).Key == (uint)f.Value)
                                g.Value = Key((AiRef)next.Data);   // the optional reference's dword, written before it
                            else
                                g.Value = Static(r, f);
                        }
                        break;
                    case AiFieldKind.U16Array:
                        g.Data = ((ushort[])f.Data).Clone();
                        break;
                    case AiFieldKind.U32Array:
                        g.Data = ((uint[])f.Data).Clone();
                        break;
                    case AiFieldKind.Record:
                        g.Data = CloneRecord((AiRecord)f.Data);
                        break;
                    case AiFieldKind.Records:
                        {
                            List<AiRecord> list = new List<AiRecord>();
                            foreach (AiRecord x in (List<AiRecord>)f.Data) list.Add(CloneRecord(x));
                            g.Data = list;
                        }
                        break;
                    case AiFieldKind.TimedNames:
                        {
                            List<AiTimedName> list = new List<AiTimedName>();
                            foreach (AiTimedName t in (List<AiTimedName>)f.Data) list.Add(new AiTimedName { Name = t.Name, Bits = t.Bits });
                            g.Data = list;
                        }
                        break;
                    case AiFieldKind.Ref:
                        {
                            AiRef x = (AiRef)f.Data;
                            AiRef y = new AiRef { Family = x.Family, Key = Key(x), Target = CloneShared(x.Target) };
                            g.Data = y;
                            g.Value = y.Key;
                        }
                        break;
                }
                c.Fields.Add(g);
            }
            return c;
        }

        uint Key(AiRef x)
        {
            if (x.Key == 0) return 0;
            Dictionary<uint, uint> map = keys[(int)x.Family];
            uint v;
            if (!map.TryGetValue(x.Key, out v))
                map[x.Key] = v = pool.Next();
            return v;
        }

        AiShared CloneShared(AiShared s)
        {
            if (s == null) return null;
            AiShared c;
            if (shared.TryGetValue(s, out c)) return c;
            c = new AiShared { Family = s.Family, ClassId = s.ClassId };
            shared[s] = c;
            Dictionary<uint, uint> map = keys[(int)s.Family];
            uint v;
            if (!map.TryGetValue(s.Key, out v))
                map[s.Key] = v = pool.Next();
            c.Key = v;
            c.Body = CloneRecord(s.Body);
            return c;
        }

        // A dword that names ai.dll's static motion data (5.7), translated; anything else is kept.
        uint Static(AiRecord r, AiField f)
        {
            uint v = (uint)f.Value;
            if (v == 0) return 0;
            bool source = f.Name == "source" && r.Type.StartsWith("resource", StringComparison.Ordinal);
            bool aux = f.Name.StartsWith("aux", StringComparison.Ordinal)
                || (r.Type == "actor" && f.Name == "+0x194")
                || (r.Type == "actor" && f.Name == "+0xa0" && r.U32("+0xa8") != 0);
            if (!source && !aux) return v;
            uint m;
            if ((source ? pairA : pairB).TryGetValue(v, out m)) return m;
            AiMotionCacheEntry e;
            if ((source ? motion08 : motion0c).TryGetValue(v, out e))
            {
                AiMotionCacheEntry d = Motion(e);
                return (uint)(source ? d.Field08 : d.Field0c);
            }
            Problem = r.Type + " " + f.Name + " 0x" + v.ToString("x") + " names no motion of the source file";
            return v;
        }

        // The destination's motion cache entry for src entry e: the one with the same name (its count raised by
        // e's), else a copy of e with fresh keys appended (ai_named_entry_list_save / the loader's reload by name).
        AiMotionCacheEntry Motion(AiMotionCacheEntry e)
        {
            AiMotionCacheEntry d;
            if (motions.TryGetValue(e, out d)) return d;
            foreach (AiMotionCacheEntry x in dst.Motions)
            {
                if (string.Equals(x.Name, e.Name, StringComparison.OrdinalIgnoreCase))
                {
                    d = x;
                    d.Field10 += e.Field10;
                    break;
                }
            }
            if (d == null)
            {
                d = new AiMotionCacheEntry { Name = e.Name, Field10 = e.Field10, Field08 = (int)pool.Next(), Field0c = (int)pool.Next() };
                dst.Motions.Add(d);
            }
            motions[e] = d;
            return d;
        }
    }

    // The forms a person's actor record takes (docs/formats/savegame.md 5.7), from the samples and the loader
    // (ai_load_actor_with_optional_spatial_link_and_register ai:0x1000a0d0):
    //  - current level, living: a collision link (kind-0 box), no list node written;
    //  - current level, dead body: no link, a non-zero list node (the loader puts the actor on the bodies list
    //    *(map+0x48)), +0xe0/+0xe2 = its place, the death motion at its last frame, no AI task (+0x12c..+0x134 = 0);
    //  - another level (LSTART): no link, list node 0 (the loader parks it at 100, 100 and lists it nowhere); the
    //    record itself is kept as it was (task, motion), dead bodies keep +0xe0/+0xe2.
    public static class AiActorForm
    {
        public const int LinkHalfSide = 3200;   // +0x98 of every person's link in the samples (half side 50 map units)

        public static bool IsDeadBody(AiActorEntry a)
        {
            return a.Link.Key == 0 && a.ListNode != 0;
        }

        // A current-level living person: gives a link-less record a kind-0 box at its snapshot's x/y (AiActorPlacement
        // then moves it). The link's fields are those every person link has in the samples (pos[2] is not used: it
        // holds stale values in the samples).
        public static void Link(AiActorEntry a, AiKeyPool pool)
        {
            Away(a, -1, -1);
            if (a.Link.Key != 0)
                return;
            uint x = a.Position.U32("+0x28"), y = a.Position.U32("+0x2a");
            AiRecord o = new AiRecord("spatial 0");
            o.Fields.Add(new AiField { Name = "kind", Kind = AiFieldKind.U16, Value = 0 });
            o.Fields.Add(new AiField { Name = "pos", Kind = AiFieldKind.U32Array, Data = new uint[] { x << 6, y << 6, 0 } });
            o.Fields.Add(new AiField { Name = "+0x58", Kind = AiFieldKind.U32, Value = 0 });
            o.Fields.Add(new AiField { Name = "+0x74", Kind = AiFieldKind.U32, Value = 0x3f800000 });
            o.Fields.Add(new AiField { Name = "+0x78", Kind = AiFieldKind.U16, Value = 0 });
            o.Fields.Add(new AiField { Name = "+0x7a", Kind = AiFieldKind.U16, Value = 0x7ff });
            o.Fields.Add(new AiField { Name = "+0x44", Kind = AiFieldKind.U32, Value = 0 });
            o.Fields.Add(new AiField { Name = "+0x98", Kind = AiFieldKind.U32, Value = LinkHalfSide });
            uint k = pool.Next();
            a.Link = new AiSpatialEntry { Key = k, Object = o, VisitKeys = new[] { k } };
            a.ListNode = 0;
        }

        // A current-level dead body at its record's place (+0xe0/+0xe2; from the snapshot when they are 0). The list
        // node is only tested for 0 by the loader; a fresh key stands in for the pointer.
        public static void Body(AiActorEntry a, AiKeyPool pool)
        {
            Away(a, -1, -1);
            a.Link = new AiSpatialEntry();
            if (a.ListNode == 0)
                a.ListNode = pool.Next();
            if (a.Actor.U32("+0xe0") == 0 && a.Actor.U32("+0xe2") == 0)
            {
                a.Actor.Set("+0xe0", a.Position.U32("+0x28"));
                a.Actor.Set("+0xe2", a.Position.U32("+0x2a"));
            }
        }

        // Another level's person: no link, no list node, and what the original reads when it brings the person back
        // (obj_place_at_map_pos 0x54bc80): +0x0 dead or not (a living one marked otherwise would come back as a body at
        // the map's corner), +0x4 the level it was left on, -1 for a dead one or one a script took away (RemoveC), whose
        // orders are gone. was: ai_obj_update_component_status (ai:0x10004380), ai_obj_set_owner_id (ai:0x10004710)
        public static void Limbo(AiActorEntry a, bool dead, int levelSlot)
        {
            a.Link = new AiSpatialEntry();
            a.ListNode = 0;
            Away(a, dead ? 1 : 0, dead ? -1 : levelSlot);
            if (!dead && levelSlot < 0)
                DropTasks(a);
        }

        static void Away(AiActorEntry a, int dead, int levelSlot)
        {
            a.Actor.Set("+0x0", (uint)dead);
            a.Actor.Set("+0x4", (uint)levelSlot);
        }

        public static void DropTasks(AiActorEntry a)
        {
            foreach (string n in new[] { "+0x12c", "+0x130", "+0x134" })
            {
                a.Actor.Set(n, 0);
                a.Actor.Fields.RemoveAll(f => f.Name == "obj" + n);
            }
        }

        // Has the record an AI task (the poly slots +0x12c..+0x134)?
        public static bool HasTask(AiActorEntry a)
        {
            return a.Actor.U32("+0x12c") != 0 || a.Actor.U32("+0x130") != 0 || a.Actor.U32("+0x134") != 0;
        }
    }

    // A dead body of an original save, usable as the record of a person killed in the rebuild.
    public class AiDeadBodySample
    {
        public AiSaveFile File;
        public AiActorEntry Actor;
        public string Name;
        public string Level;      // the level the body lies on
        public string Source;     // where it comes from (for reports)
        public int CharacterType { get { return Actor.CharacterType; } }

        // Every dead body (s_main hp <= 0) of a parsed file; names[i] / levels[i] / dead[i] per actor in file order.
        public static List<AiDeadBodySample> Collect(AiSaveFile f, IList<string> names, IList<string> levels, IList<bool> dead, string source)
        {
            List<AiDeadBodySample> list = new List<AiDeadBodySample>();
            for (int i = 0; i < f.Actors.Count && i < dead.Count; i++)
            {
                if (!dead[i]) continue;
                AiActorEntry a = f.Actors[i];
                // the dead form: no link, no task (every dead body of the samples)
                if (a.Link.Key != 0 || AiActorForm.HasTask(a)) continue;
                list.Add(new AiDeadBodySample { File = f, Actor = a, Name = names[i], Level = levels[i], Source = source });
            }
            return list;
        }

        // The best sample for a person: the same name on the same level, the same name, then any of the type
        // (its death motion and frame are the type's). Null when no sample has the type.
        public static AiDeadBodySample Pick(IEnumerable<AiDeadBodySample> samples, string name, string level, int type, int points)
        {
            AiDeadBodySample best = null;
            int score = -1;
            foreach (AiDeadBodySample s in samples)
            {
                if (s.CharacterType != type || s.Actor.PointCount != points) continue;
                bool sameName = string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase);
                bool sameLevel = string.Equals(s.Level, level, StringComparison.OrdinalIgnoreCase);
                int sc = sameName ? (sameLevel ? 3 : 2) : 1;
                if (sc > score)
                {
                    best = s;
                    score = sc;
                }
            }
            return best;
        }
    }
}
