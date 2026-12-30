// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Save.Ai
{
    // Sequential s_ai.sav parser (docs/formats/savegame.md 5). Every class reader mirrors the ai.dll load constructor
    // named next to it; the writer (AiSaveWriter) emits the parsed fields in the same order.
    public class AiSaveReader
    {
        readonly byte[] d;
        int o;
        readonly Dictionary<uint, AiShared>[] shared;
        readonly List<KeyValuePair<AiFamily, uint>> added = new List<KeyValuePair<AiFamily, uint>>();
        AiSaveLayout layout;

        AiSaveReader(byte[] data, AiSaveLayout layout)
        {
            d = data;
            this.layout = layout;
            int n = Enum.GetValues(typeof(AiFamily)).Length;
            shared = new Dictionary<uint, AiShared>[n];
            for (int i = 0; i < n; i++)
                shared[i] = new Dictionary<uint, AiShared>();
        }

        public static AiSaveFile Read(byte[] data, AiSaveLayout layout)
        {
            AiSaveReader r = new AiSaveReader(data, layout);
            return r.ReadFile();
        }

        // null (and the reason) when the file does not parse with this layout.
        public static AiSaveFile TryRead(byte[] data, AiSaveLayout layout, out string error)
        {
            error = null;
            try
            {
                return Read(data, layout);
            }
            catch (FormatException e)
            {
                error = e.Message;
                return null;
            }
        }

        AiSaveFile ReadFile()
        {
            AiSaveFile f = new AiSaveFile();
            ReadHeader(f);
            for (int i = 0; i < layout.TransformCount; i++)
                f.Transforms.Add(Spatial());
            for (int i = 0; i < 2 * layout.TeleportCount; i++)
                f.Teleports.Add(Spatial());
            ReadActors(f);
            return f;
        }

        // ---- 1: ai_save_state_file (ai:0x100098b0); read back by ai_load_level_file_create_level_and_map ai:0x10009c40

        void ReadHeader(AiSaveFile f)
        {
            f.Version = (int)U32();
            f.LevelField64 = (int)U32();
            f.LevelTime = U64();
            f.LevelField18 = (int)U32();
            f.Global4c = (int)U32();
            f.Global50 = (int)U32();
            f.Global54 = (int)U32();
            for (int i = 0; i < 4; i++)
                f.Words[i] = U16();
            f.Name = Str();
            // ai_named_entry_list_save ai:0x1005df30
            uint n = Count(U32(), 16);
            for (uint i = 0; i < n; i++)
            {
                AiMotionCacheEntry e = new AiMotionCacheEntry();
                e.Name = Str();
                e.Field10 = (int)U32();
                e.Field08 = (int)U32();
                e.Field0c = (int)U32();
                f.Motions.Add(e);
            }
            int pairs = layout.PathfindPairs > 0 ? layout.PathfindPairs : FindPathfindPairs();
            Need(pairs * 8);
            for (int i = 0; i < pairs; i++)
                f.PathfindPairs.Add(new AiKeyPair(U32(), U32()));
            f.MapWidth = (int)U32();
            f.MapHeight = (int)U32();
            long cells = (long)f.MapWidth * f.MapHeight;
            if (f.MapWidth <= 0 || f.MapHeight <= 0 || cells * 12 > d.Length - o)
                throw Bad("map size " + f.MapWidth + " x " + f.MapHeight);
            f.MapArray60 = U32s((int)cells);
            f.MapArray64 = U32s((int)cells);
            f.MapArray68 = U32s((int)cells);
            int at = o;
            if (U32() != (uint)at)
                throw Bad("header byte count");
        }

        // The pathfind block is followed by u32 w, u32 h, 3 * w*h dwords and the byte count written so far (its own
        // offset): the first pair count where that holds.
        int FindPathfindPairs()
        {
            for (int p = 0; o + p * 8 + 12 <= d.Length; p++)
            {
                int q = o + p * 8;
                long w = (uint)Get32(q), h = (uint)Get32(q + 4);
                if (w == 0 || h == 0 || w > 4096 || h > 4096)
                    continue;
                long end = q + 8 + w * h * 12;
                if (end + 4 <= d.Length && (uint)Get32((int)end) == end)
                    return p;
            }
            throw Bad("no pathfind block");
        }

        // ---- 2 / 3: spatial objects

        // ai_load_optional_spatial_object_and_register (ai:0x10009ed0): u32 key, the object, its visitor keys.
        AiSpatialEntry Spatial()
        {
            AiSpatialEntry e = new AiSpatialEntry();
            e.Key = U32();
            if (e.Key != 0)
            {
                int leaves;
                e.Object = SpatialObject(out leaves);
                e.VisitKeys = U32s(leaves);
            }
            return e;
        }

        // ai_file_read_obj (ai:0x10066f20): u16 kind; leaves = the keys its vtable +0x1c visitor writes.
        AiRecord SpatialObject(out int leaves)
        {
            int kind = U16();
            AiRecord r = new AiRecord("spatial " + kind);
            Field(r, "kind", AiFieldKind.U16, (ulong)kind);
            leaves = 1;
            switch (kind)
            {
                case 1:     // ai_polygon_read ai:0x10067550 (written by 0x10067470)
                    SpatialBase(r);
                    {
                        uint n = Count(U32(), 8);
                        Field(r, "points", AiFieldKind.U32, n);
                        U32Array(r, "+0x98", (int)n * 2);
                    }
                    break;
                case 2:     // ai_obj_read_box ai:0x10067880 (0x10067780)
                    SpatialBase(r);
                    U32Array(r, "corners", 8);
                    break;
                case 3:     // four dwords +0x98..+0xa4 (0x10067a80)
                    U32Array(r, "+0x98", 4);
                    break;
                case 4:     // group (0x10067ba0): count, children; the visitor writes each child
                    {
                        uint n = Count(U32(), 2);
                        Field(r, "+0x10", AiFieldKind.U32, n);
                        List<AiRecord> kids = new List<AiRecord>();
                        for (uint i = 0; i < n; i++)
                        {
                            int dummy;
                            kids.Add(SpatialObject(out dummy));
                        }
                        Field(r, "children", AiFieldKind.Records, 0, kids);
                        leaves = (int)n;
                    }
                    break;
                case 0:     // box-backed record (0x100672c0): base + size +0x98
                    SpatialBase(r);
                    U32(r, "+0x98");
                    break;
                default:
                    throw Bad("spatial kind " + kind);
            }
            return r;
        }

        // ai_file_record_load_fields (ai:0x10067260): position (3 dwords), +0x58, +0x74, u16 +0x78, +0x7a, +0x44.
        void SpatialBase(AiRecord r)
        {
            U32Array(r, "pos", 3);
            U32(r, "+0x58");
            U32(r, "+0x74");
            U16(r, "+0x78");
            U16(r, "+0x7a");
            U32(r, "+0x44");
        }

        // ---- 3: actors

        // The arrays' length depends on the actor's character type, which is only written after them (+0x13c). Each
        // candidate type is tried (a hint first); a choice that later stops the parse is undone. The walk section
        // that ends the file must account for every byte.
        void ReadActors(AiSaveFile f)
        {
            List<int> types = CandidateTypes();
            List<Choice> stack = new List<Choice>();
            while (true)
            {
                if (f.Actors.Count == layout.ActorCount)
                {
                    if (TryCellWalk(f))
                        return;
                }
                else
                {
                    Choice c = new Choice();
                    c.Offset = o;
                    c.Mark = added.Count;
                    c.Types = OrderFor(types, f.Actors.Count);
                    stack.Add(c);
                    if (NextChoice(c, f))
                        continue;
                    stack.RemoveAt(stack.Count - 1);
                }
                // back up to the last actor with an untried type
                while (true)
                {
                    if (stack.Count == 0)
                        throw Bad("actors: no consistent parse (" + f.Actors.Count + " of " + layout.ActorCount + ")");
                    Choice top = stack[stack.Count - 1];
                    f.Actors.RemoveRange(stack.Count - 1, f.Actors.Count - (stack.Count - 1));
                    if (NextChoice(top, f))
                        break;
                    stack.RemoveAt(stack.Count - 1);
                }
            }
        }

        class Choice
        {
            public int Offset, Mark, Next;
            public List<int> Types;
        }

        bool NextChoice(Choice c, AiSaveFile f)
        {
            while (c.Next < c.Types.Count)
            {
                int type = c.Types[c.Next++];
                Undo(c.Mark);
                o = c.Offset;
                try
                {
                    f.Actors.Add(Actor(type));
                    return true;
                }
                catch (FormatException)
                {
                }
                catch (IndexOutOfRangeException)
                {
                }
            }
            Undo(c.Mark);
            o = c.Offset;
            return false;
        }

        List<int> CandidateTypes()
        {
            List<int> t = new List<int>();
            for (int i = 0; i < layout.CharacterPoints.Count; i++)
                t.Add(i);
            return t;
        }

        List<int> OrderFor(List<int> types, int actor)
        {
            List<int> list = new List<int>();
            if (layout.ActorTypes != null && actor < layout.ActorTypes.Count && layout.ActorTypes[actor] >= 0)
                list.Add(layout.ActorTypes[actor]);
            // one try per distinct point count; the type field read after the arrays decides between equal ones
            HashSet<int> seen = new HashSet<int>();
            foreach (int t in list)
                seen.Add(layout.CharacterPoints[t]);
            foreach (int t in types)
            {
                if (seen.Add(layout.CharacterPoints[t]))
                    list.Add(t);
            }
            return list;
        }

        // ai_save_object_state (ai:0x10009a80) + ai_save_actor_full_state_record (ai:0x10051390); read back by
        // ai_load_actor_with_optional_spatial_link_and_register (ai:0x1000a0d0) and ai_actor_load_from_file (ai:0x10051a60).
        AiActorEntry Actor(int type)
        {
            AiActorEntry e = new AiActorEntry();
            e.Link = Spatial();
            if (e.Link.Key == 0)
                e.ListNode = U32();
            int points = layout.CharacterPoints[type];
            AiRecord a = new AiRecord("actor");
            ResourceRef(a, "+0xa4");                    // character / motion resource
            Str(a, "+0xc0");
            Str(a, "+0x128");
            U16(a, "+0xe0");
            U16(a, "+0xe2");
            for (int off = 0; off <= 0x24; off += 4)
                U32(a, Off(off));
            int at = o;
            Field(a, "+0x28", AiFieldKind.Record, 0, Snapshot(), at);
            at = o;
            Field(a, "+0x2c", AiFieldKind.Record, 0, Snapshot(), at);
            for (int off = 0x30; off <= 0x5c; off += 4)
                U32(a, Off(off));
            for (int off = 0x70; off <= 0x90; off += 4)
                U32(a, Off(off));
            U16(a, "+0xf4");
            U16(a, "+0xf6");
            U32(a, "+0xe4");                            // array pointers: equal = not swapped (+0xec = +0xe4)
            U32(a, "+0xec");
            Need(points * 24);
            U32Array(a, "array+0xe4", points * 3);      // 3 floats per capture point
            U32Array(a, "array+0xe8", points * 3);
            U32(a, "+0xf8");
            U32(a, "+0xfc");
            U32Array(a, "+0x100", 3);
            U32(a, "+0x120");
            U32(a, "+0x124");
            for (int off = 0x12c; off <= 0x134; off += 4)
                OptPoly(a, Off(off));
            U32(a, "+0x138");
            uint ct = U32(a, "+0x13c");                 // character type (ai_pathfind_rebuild_runtime_group)
            if (ct >= layout.CharacterPoints.Count || layout.CharacterPoints[(int)ct] != points)
                throw Bad("actor type " + ct + " does not have " + points + " points");
            for (int off = 0x140; off <= 0x158; off += 4)
                U32(a, Off(off));
            U32(a, "+0xc4");
            U32(a, "+0x15c");
            Str(a, "+0x160");
            Str(a, "+0x164");
            for (int off = 0x168; off <= 0x174; off += 4)
                U32(a, Off(off));
            U32(a, "+0xa8");
            U32(a, "+0xa0");                            // a pathfind aux key when +0xa8 != 0
            for (int off = 0xac; off <= 0xb8; off += 4)
                U32(a, Off(off));
            Str(a, "+0x178");
            U32(a, "+0x17c");
            U32(a, "+0xbc");
            uint n = Count(U32(a, "+0x60"), 20);
            if (n != 0)
            {
                U32(a, "+0x64");
                U32Array(a, "+0x68", (int)n);
                List<AiRecord> list = new List<AiRecord>();
                for (uint i = 0; i < n; i++)
                    list.Add(NameAndThree());
                Field(a, "+0x6c", AiFieldKind.Records, 0, list);
            }
            U32(a, "+0xc8");
            Str(a, "+0xcc");
            Str(a, "+0xd0");
            U32(a, "+0x180");
            OptResource(a, "+0x190");
            for (int off = 0x194; off <= 0x1b8; off += 4)
                U32(a, Off(off));
            OptResource(a, "+0x1bc");
            U32(a, "+0x1c0");
            U32(a, "+0x1c4");
            // +0x9c: list of (name, 8 bytes)
            uint m = Count(U32(), 12);
            List<AiTimedName> names = new List<AiTimedName>((int)m);
            for (uint i = 0; i < m; i++)
            {
                AiTimedName t = new AiTimedName();
                t.Name = Str();
                t.Bits = U64();
                names.Add(t);
            }
            Field(a, "+0x9c", AiFieldKind.TimedNames, m, names);
            e.Actor = a;
            e.PointCount = points;
            return e;
        }

        // ai_state_snapshot_save (ai:0x10033d80) / ai_load_keyed_record_fields (ai:0x10033e60).
        AiRecord Snapshot()
        {
            AiRecord s = new AiRecord("snapshot");
            ResourceRef(s, "+0x0");                     // the motion being played
            U32(s, "+0x4");
            U32(s, "+0xc");
            if (U32(s, "+0x10") != 0)
                U32Array(s, "+0x14", 3);
            U32(s, "+0x20");
            U32(s, "+0x24");                            // heading (float, radians)
            U16(s, "+0x28");                            // map x
            U16(s, "+0x2a");                            // map y
            if (U32(s, "+0x2c") != 0)
            {
                ResourceRef(s, "res+0x2c");
                U32(s, "+0x34");
            }
            U32(s, "+0x30");
            U32(s, "+0x38");
            U32(s, "+0x3c");
            return s;
        }

        // ai_obj_write_name_and_3_fields ai:0x1004f160 / ai_load_name_and_three_dwords ai:0x1004f1a0.
        AiRecord NameAndThree()
        {
            AiRecord r = new AiRecord("name3");
            Str(r, "+0x0");
            U32(r, "+0x4");
            U32(r, "+0x8");
            U32(r, "+0xc");
            return r;
        }

        // ---- 4: ai_save_run_cell_walk_and_close_file (ai:0x10009af0): u32 count, the keys, u32 byte count, u32 0

        bool TryCellWalk(AiSaveFile f)
        {
            if (o + 12 > d.Length)
                return false;
            uint n = (uint)Get32(o);
            long end = o + 4 + (long)n * 4;
            if (end + 8 != d.Length || (uint)Get32((int)end) != end || Get32((int)end + 4) != 0)
                return false;
            o += 4;
            f.CellWalkKeys = U32s((int)n);
            o += 8;
            return true;
        }

        // ---- shared objects

        bool Cached(AiFamily fam, uint key, out AiShared s)
        {
            return shared[(int)fam].TryGetValue(key, out s);
        }

        AiShared Register(AiFamily fam, uint key, int classId, AiRecord body)
        {
            AiShared s = new AiShared { Family = fam, Key = key, ClassId = classId, Body = body };
            shared[(int)fam][key] = s;
            added.Add(new KeyValuePair<AiFamily, uint>(fam, key));
            return s;
        }

        void Undo(int mark)
        {
            for (int i = added.Count - 1; i >= mark; i--)
                shared[(int)added[i].Key].Remove(added[i].Value);
            added.RemoveRange(mark, added.Count - mark);
        }

        AiRef RefField(AiRecord r, string name, AiFamily fam, uint key)
        {
            AiRef x = new AiRef { Family = fam, Key = key };
            Field(r, name, AiFieldKind.Ref, key, x, o - 4);
            return x;
        }

        // ai_file_read_shared_named_resource (ai:0x10049ab0); written by ai_save_obj_ref_once_b (vtable +0x30).
        void ResourceRef(AiRecord r, string name)
        {
            uint key = U32();
            AiRef x = RefField(r, name, AiFamily.Resource, key);
            AiShared s;
            if (Cached(AiFamily.Resource, key, out s))
            {
                x.Target = s;
                return;
            }
            int type = (sbyte)U8();
            AiRecord b = new AiRecord("resource " + type);
            Str(b, "name");                             // +0x18
            U32(b, "+0x14");
            if (U8(b, "nested") == 0)
                U32(b, "source");                       // a pathfind motion key (the motion the wrapper plays)
            else
                ResourceRef(b, "source");
            switch (type)
            {
                case 3: case 4: case 5: case 0x14: case 0x1b: case 0x1f:
                case 0x15: case 0x16: case 0x17: case 0x18: case 0x1c:
                    U32(b, "+0x1c");
                    break;
                case 0x19:
                    U32(b, "+0x1c");
                    U32(b, "+0x20");
                    break;
                case 6:     // count + count * 3 dwords
                    {
                        uint n = Count(U32(b, "count"), 12);
                        U32Array(b, "+0x1c", (int)n * 3);
                    }
                    break;
                case 7:     // ai_load_named_resource_three_arrays ai:0x1004ae30
                    {
                        uint n = Count(U32(b, "count"), 28);
                        U32Array(b, "+0x1c", (int)n * 3);
                        U32Array(b, "+0x20", (int)n * 3);
                        U32Array(b, "+0x24", (int)n);
                    }
                    break;
                case 8: case 9: case 10:   // ai_load_named_resource_owner ai:0x1004acb0, then the type's fields
                    {
                        uint n = Count(U32(b, "count"), 12);
                        U32Array(b, "+0x1c", (int)n * 3);
                        if (type == 10)
                            U32(b, "+0x20");
                        U32(b, "aux");                  // a pathfind aux key
                        uint k = Count(U32(b, "count2"), 4);
                        U32Array(b, "array", (int)k);
                    }
                    break;
                case 0xb:   // ai_record_ctor_from_file ai:0x1004b5f0
                    U32(b, "aux+0x34");
                    for (int off = 0x1c; off <= 0x2c; off += 4)
                        U32(b, Off(off));
                    break;
                case 0xc:
                    U32(b, "aux+0x1c");
                    U32(b, "+0x20");
                    U32(b, "+0x24");
                    break;
                case 0xe:   // ai_load_named_resource_seven_records ai:0x1004ba60: a count (no data), 7 x 8 dwords
                    U32(b, "count");
                    U32Array(b, "records", 7 * 8);
                    break;
                case 0x12:  // ai_named_resource_buffer_table_ctor_read ai:0x1004c050
                    U32(b, "+0x6c");
                    U32Array(b, "records", 20 * 8);
                    break;
                case 0x13:  // ai_load_named_resource_arrays ai:0x1004c680
                    {
                        U32(b, "+0x28");
                        uint n = Count(U32(b, "+0x2c"), 28);
                        U32Array(b, "+0x1c", (int)n * 3);
                        U32Array(b, "+0x20", (int)n);
                        U32Array(b, "+0x24", (int)n * 3);
                    }
                    break;
                default:    // 0, 1, 2, 0xd, 0xf, 0x10, 0x11, 0x1a, 0x1d, 0x1e, 0x20 read nothing more
                    break;
            }
            x.Target = Register(AiFamily.Resource, key, type, b);
            x.Defines = true;
        }

        void OptResource(AiRecord r, string name)
        {
            uint v = U32(r, name);
            if (v != 0)
            {
                CheckRepeat(v);
                ResourceRef(r, "res" + name);
            }
        }

        // ai_file_read_shared_polymorphic_node (ai:0x1005d320); written by ai_save_obj_ref_once (ai:0x1005d2c0):
        // key, then (first time) u32 class id (vtable +0xc) and the body (vtable +8).
        void Poly(AiRecord r, string name)
        {
            uint key = U32();
            AiRef x = RefField(r, name, AiFamily.Poly, key);
            AiShared s;
            if (Cached(AiFamily.Poly, key, out s))
            {
                x.Target = s;
                return;
            }
            int cls = (int)U32();
            AiRecord b = new AiRecord("poly 0x" + cls.ToString("x"));
            // the original registers the key after the constructor, so a body never refers to its own key
            PolyBody(cls, b);
            x.Target = Register(AiFamily.Poly, key, cls, b);
            x.Defines = true;
        }

        // A dword that, when non-zero, is the key of a following poly node (written twice: the field, then the ref).
        void OptPoly(AiRecord r, string name)
        {
            uint v = U32(r, name);
            if (v != 0)
            {
                CheckRepeat(v);
                Poly(r, "obj" + name);
            }
        }

        void CheckRepeat(uint v)
        {
            if (o + 4 > d.Length || (uint)Get32(o) != v)
                throw Bad("reference 0x" + v.ToString("x") + " not repeated");
        }

        void PolyBody(int cls, AiRecord b)
        {
            switch (cls)
            {
                case 2:     // ai_child_node_obj_ctor_read ai:0x100179b0
                    KeyedNode(b, "+0x4");
                    break;
                case 3:     // ai_dword_node_obj_d490_ctor_read ai:0x10017a80
                case 0x33:  // ai_dword_node_obj_dd88_ctor_read ai:0x100256e0
                    U32(b, "+0x8");
                    KeyedNode(b, "+0x4");
                    break;
                case 4:     // ai_record_init_read_dword ai:0x10017be0
                case 6:     // ai_record_init_read_dword_b ai:0x10017d50
                case 0x1b:  // ai_file_record_init_read4 ai:0x10068cc0
                    U32(b, "+0x4");
                    break;
                case 5:     // ai_string_pair_load_constructor ai:0x10017c80
                    Str(b, "+0x4");
                    Str(b, "+0x8");
                    break;
                case 7:     // ai_record_init_read_3dword_qword ai:0x10017dd0
                    U32(b, "+0x4");
                    U32(b, "+0x8");
                    U32(b, "+0xc");
                    U64(b, "+0x10");
                    break;
                case 8:     // ai_obj_load_name_and_u32 ai:0x10017ec0
                case 0x40:  // ai_obj_load_name_and_u32_b ai:0x1002e600
                    Str(b, "+0x4");
                    U32(b, "+0x8");
                    break;
                case 9: case 10: case 0xc: case 0xd: case 0x16: case 0x18:
                case 0x39:  // ai_gated_obj_ctor_read ai:0x1006e6d0 (+ derived vtables; 0x39 ai_gated_obj_load_derived_record)
                    Gated(b);
                    break;
                case 0xb:   // ai_obj_ctor_read_ids_from_file ai:0x1006e760
                case 0x17:  // ai_obj_gated_b_load_from_stream ai:0x1006f530
                    Gated(b);
                    U32(b, "+0xc");
                    break;
                case 0xe:   // ai_obj_list_owner_base_load_ctor ai:0x1006e980
                    ListOwner(b);
                    break;
                case 0xf:   // ai_owned_object_list_ctor_from_file ai:0x1006eda0
                    {
                        U32(b, "current");
                        uint n = Count(U32(b, "count"), 4);
                        for (uint i = 0; i < n; i++)
                            Poly(b, "item");
                        U32(b, "+0xc");
                    }
                    break;
                case 0x10:  // ai_obj_ctor_vtbl_1007f5e8 ai:0x1006f0a0: no fields
                case 0x2f:  // inline constructor: no fields
                case 0x41:  // vtable only
                    break;
                case 0x11:  // ai_gated_interface_load_from_file ai:0x1002b420
                    Gated(b);
                    U16(b, "+0xc");
                    U16(b, "+0xe");
                    U32(b, "+0x10");
                    if (U32(b, "+0x14") == 0xbf800000u)
                    {
                        U32(b, "+0x14b");
                        U32(b, "+0x18");
                    }
                    OptPoly(b, "+0x1c");
                    break;
                case 0x12:  // ai_load_two_interface_owner_record ai:0x1006f230
                    TwoOwner(b);
                    break;
                case 0x13:  // ai_two_interface_owner_ctor_read ai:0x1006f290
                    TwoOwner(b);
                    Str(b, "+0x10");
                    break;
                case 0x14:  // ai_obj_ctor_read_from_file ai:0x1006e7d0
                case 0x15:  // ai_obj_gated_release_ctor ai:0x1006e890
                    Gated(b);
                    Str(b, "+0xc");
                    break;
                case 0x19:  // ai_two_buffer_record_ctor_read_extension ai:0x10068420
                    TwoBuffer(b, "+0x4");
                    U32(b, "+0x14");
                    U32(b, "+0x18");
                    U32(b, "+0x1c");
                    break;
                case 0x1a:  // ai_gated_obj_load_extended_record ai:0x10068910
                    Gated(b);
                    U32(b, "+0xc");
                    U32(b, "+0x10");
                    break;
                case 0x1c: case 0x1d:   // ai_obj_with_sub4_ctor_read ai:0x10068e70
                    Sub4(b);
                    break;
                case 0x1e:  // ai_obj_with_sub4_ctor_read_array ai:0x10069d90: +0x30 has the sub-record's count
                    {
                        int n = Sub4(b);
                        U32Array(b, "+0x30", n);
                    }
                    break;
                case 0x1f:  // ai_buffer_interface_owner_load_ctor ai:0x1006a350
                    Sub4(b);
                    OptResourceWithAux(b, 1);
                    break;
                case 0x20:  // ai_obj_load_ctor_read_with_list_ref ai:0x1006a730
                    Sub4(b);
                    OptResourceWithAux(b, 2);
                    break;
                case 0x21:  // ai_obj_load_ctor_read_with_list_ref_b ai:0x1006ab60
                    Sub4(b);
                    OptResourceWithAux(b, 3);
                    break;
                case 0x22:  // ai_buffer_interface_owner_ctor_read ai:0x1006afb0
                    Sub4(b);
                    Poly(b, "+0x30");
                    break;
                case 0x23:  // ai_obj_list_owner_load_ctor ai:0x1006b040
                    ListOwner(b);
                    TwoBuffer(b, "+0x10");
                    U64(b, "+0x18");
                    U32(b, "+0x20");
                    break;
                case 0x24: case 0x25:   // ai_node_ref_obj_d430_ctor_read ai:0x1001d830
                    U32(b, "+0xc");
                    KeyedNode(b, "+0x8");
                    U32(b, "+0x14");
                    U32(b, "+0x18");
                    break;
                case 0x26:  // ai_string_pair_record_ctor_read ai:0x1001ded0
                    {
                        uint n = Count(U32(b, "+0x4"), 20);
                        if (n != 0)
                        {
                            U32Array(b, "+0x8", (int)n);
                            List<AiRecord> list = new List<AiRecord>();
                            for (uint i = 0; i < n; i++)
                                list.Add(NameAndThree());
                            Field(b, "+0xc", AiFieldKind.Records, 0, list);
                        }
                        U32(b, "+0x10");
                        Str(b, "+0x14");
                        Str(b, "+0x18");
                        U32(b, "+0x1c");
                        U32(b, "+0x20");
                        Str(b, "+0x24");
                        if (U32(b, "+0x28") != 0)
                        {
                            U32(b, "+0x2c");
                            U32(b, "+0x30");
                        }
                    }
                    break;
                case 0x27:  // ai_record_init_read_dword_pair_qword ai:0x1001e520
                    U32(b, "+0x4");
                    U32(b, "+0x8");
                    U64(b, "+0x10");
                    break;
                case 0x28:  // ai_obj_gated_load_from_stream ai:0x1001e6d0
                    U32(b, "+0x8");
                    Poly(b, "+0x4");
                    break;
                case 0x29:  // ai_component_with_path_d9fc_ctor_read ai:0x100207d0
                    EntityComponent(b);
                    U32(b, "+0x80");
                    U16(b, "+0x84");
                    U16(b, "+0x86");
                    for (int off = 0x88; off <= 0x94; off += 4)
                        U32(b, Off(off));
                    TwoBuffer(b, "+0x98");
                    break;
                case 0x2a:  // ai_component_with_path_da70_ctor_read ai:0x10021050
                    EntityComponent(b);
                    for (int off = 0x80; off <= 0x8c; off += 4)
                        U32(b, Off(off));
                    TwoBuffer(b, "+0x90");
                    break;
                case 0x2b:  // ai_component_with_path_dae4_ctor_read ai:0x10021980
                    EntityComponent(b);
                    for (int off = 0x80; off <= 0x86; off += 2)
                        U16(b, Off(off));
                    for (int off = 0x88; off <= 0x94; off += 4)
                        U32(b, Off(off));
                    TwoBuffer(b, "+0x98");
                    break;
                case 0x2c:  // ai_component_with_node_path_db58_ctor_read ai:0x10022340
                    EntityComponent(b);
                    TypedNode(b, "+0x88");
                    U64(b, "+0x80");
                    for (int off = 0x8c; off <= 0x98; off += 4)
                        U32(b, Off(off));
                    TwoBuffer(b, "+0x9c");
                    break;
                case 0x2d:  // ai_obj_load_ctor_keyed_with_ref ai:0x10022f20
                    KeyedRef(b);
                    break;
                case 0x2e:  // ai_buffer_iface_load_from_file ai:0x10023a50
                    KeyedRef(b);
                    U32(b, "+0x48");
                    break;
                case 0x30:  // ai_resource_load_from_file ai:0x10023ca0
                    {
                        OptPoly(b, "+0x4");
                        uint n = Count(U32(b, "+0x8"), 4);
                        U32Array(b, "+0xc", (int)n);
                        U32(b, "+0x10");
                        Str(b, "+0x14");
                        U32(b, "+0x18");
                        if (U32(b, "+0x1c") != 0)
                            U32(b, "+0x20");
                    }
                    break;
                case 0x31:  // ai_obj_load_from_stream_b ai:0x10023fe0
                    U32(b, "+0x8");
                    KeyedName(b, "+0x4");
                    U32(b, "+0xc");
                    U32(b, "+0x10");
                    KindParam(b, "+0x20");
                    U32(b, "+0x1c");
                    U32(b, "+0x14");
                    break;
                case 0x32:  // ai_file_entry_init_read ai:0x10024ff0
                    U32(b, "+0x8");
                    U32(b, "+0xc");
                    U32(b, "+0x10");
                    U16(b, "+0x4");
                    U16(b, "+0x6");
                    break;
                case 0x34:  // ai_load_object_record ai:0x10025800
                    U16(b, "+0x4");
                    U16(b, "+0x6");
                    U32(b, "+0x8");
                    U32(b, "+0xc");
                    Str(b, "+0x14");
                    U32(b, "+0x18");
                    U32(b, "+0x1c");
                    U32(b, "+0x20");
                    U32(b, "+0x10");
                    break;
                case 0x35:  // ai_two_interface_owner_ctor ai:0x10025ae0
                    U32(b, "+0xc");
                    TypedNode(b, "+0x4");
                    Poly(b, "+0x8");
                    break;
                case 0x36:  // ai_load_keyed_reference_record ai:0x10025c10
                    U16(b, "+0x4");
                    U16(b, "+0x6");
                    {
                        uint v = U32(b, "+0x8");
                        if (v == 0)
                            U32(b, "+0xc");
                        else
                        {
                            CheckRepeat(v);
                            KeyedName(b, "name+0x8");
                        }
                    }
                    U32(b, "+0x20");
                    break;
                case 0x37:  // ai_script_node_ctor_from_file ai:0x10026b30
                    ScriptNode(b);
                    break;
                case 0x38:  // ai_record_init_read_5dword ai:0x1002b0e0
                    for (int off = 4; off <= 0x14; off += 4)
                        U32(b, Off(off));
                    break;
                case 0x3a:  // ai_gated_obj_load_record_with_u16_pair ai:0x1002bb60
                    Gated(b);
                    U16(b, "+0x10");
                    U16(b, "+0x12");
                    U32(b, "+0x14");
                    U32(b, "+0x18");
                    break;
                case 0x3b:  // ai_load_object_collection ai:0x1002be40
                    {
                        Gated(b);
                        U32(b, "+0x1c");
                        Str(b, "+0x18");
                        uint n = Count(U32(b, "+0xc"), 8);
                        U32Array(b, "+0x14", (int)n * 2);
                        List<AiRecord> list = new List<AiRecord>();
                        for (uint i = 0; i < n; i++)
                            list.Add(CollectionEntry());
                        Field(b, "+0x10", AiFieldKind.Records, 0, list);
                    }
                    break;
                case 0x3c:  // ai_obj_gated_release_ctor_read ai:0x1006f340
                    Gated(b);
                    U32(b, "+0xc");
                    U64(b, "+0x10");
                    break;
                case 0x3d:  // ai_record_load_name_3dword ai:0x1002c4a0
                    Str(b, "+0x4");
                    U32(b, "+0x8");
                    U32(b, "+0xc");
                    U32(b, "+0x10");
                    break;
                case 0x3e:  // ai_load_extended_two_interface_owner_record ai:0x1002c5b0
                    TwoOwner(b);
                    U16(b, "+0x10");
                    U16(b, "+0x12");
                    for (int off = 0x14; off <= 0x28; off += 4)
                        U32(b, Off(off));
                    break;
                case 0x3f:  // ai_file_load_record ai:0x1002c920
                    U32(b, "+0x10");
                    U32(b, "+0x4");
                    U32(b, "+0x8");
                    U32(b, "+0xc");
                    U32(b, "+0x14");
                    U64(b, "+0x18");
                    U64(b, "+0x20");
                    U64(b, "+0x28");
                    U64(b, "+0x30");
                    U32(b, "+0x38");
                    break;
                case 0x42:  // ai_load_extended_buffer_owner_record ai:0x1001e9b0
                    BufferOwner(b);
                    U32(b, "+0x28");
                    U16(b, "+0x2c");
                    U16(b, "+0x2e");
                    U16(b, "+0x30");
                    U64(b, "+0x38");
                    U32(b, "+0x40");
                    U32(b, "+0x44");
                    break;
                default:    // 0, 1, > 0x42: ai_reversed_two_interface_owner_ctor ai:0x10017810
                    KeyedNode(b, "+0x4");
                    Poly(b, "+0x8");
                    break;
            }
        }

        // ai_gated_obj_ctor_read (ai:0x1006e6d0): +4, poly +8.
        void Gated(AiRecord b)
        {
            U32(b, "+0x4");
            Poly(b, "+0x8");
        }

        void TwoOwner(AiRecord b)
        {
            Poly(b, "+0x4");
            Poly(b, "+0x8");
            U32(b, "+0xc");
        }

        void ListOwner(AiRecord b)
        {
            uint n = Count(U32(b, "count"), 4);
            for (uint i = 0; i < n; i++)
                Poly(b, "item");
            U32(b, "+0xc");
        }

        // ai_two_buffer_record_ctor_read (ai:0x1004f210): count, pointer (non-zero: count dwords), count x 2 u16.
        int TwoBuffer(AiRecord b, string name)
        {
            AiRecord t = new AiRecord("buffers");
            uint n = Count(U32(t, "count"), 4);
            if (U32(t, "dwords") != 0)
                U32Array(t, "+0xc", (int)n);
            if (n != 0)
                U16Array(t, "+0x4", (int)n * 2);
            Field(b, name, AiFieldKind.Record, 0, t);
            return (int)n;
        }

        // ai_obj_with_sub4_ctor_read (ai:0x10068e70); returns the sub-record's count.
        int Sub4(AiRecord b)
        {
            int n = TwoBuffer(b, "+0x4");
            U32(b, "+0x14");
            U32(b, "+0x18");
            U32(b, "+0x1c");
            U32(b, "+0x20");
            U32(b, "+0x24");
            U32(b, "+0x2c");
            U32(b, "+0x28");
            return n;
        }

        void OptResourceWithAux(AiRecord b, int extra)
        {
            uint v = U32(b, "+0x30");
            if (v == 0)
                return;
            CheckRepeat(v);
            ResourceRef(b, "res+0x30");
            U32(b, "aux+0x34");
            for (int i = 0; i < extra; i++)
                U32(b, "extra" + i);
        }

        // ai_load_buffer_owner_record_with_reference (ai:0x1006b4e0).
        void BufferOwner(AiRecord b)
        {
            TwoBuffer(b, "+0x4");
            U32(b, "+0x18");
            U32(b, "+0x1c");
            uint v = U32(b, "+0x20");
            if (v == 0xffffffffu)
            {
                U32(b, "+0x14");
                v = U32(b, "+0x20b");
            }
            if (v != 0)
            {
                CheckRepeat(v);
                Poly(b, "obj+0x20");
            }
            U32(b, "+0x24");
        }

        // ai_load_entity_component_record (ai:0x1001f260).
        void EntityComponent(AiRecord b)
        {
            BufferOwner(b);
            U32(b, "+0x28");
            if (Str(b, "+0x54").Length != 0)
            {
                U16(b, "+0x58");
                U16(b, "+0x5a");
                U32(b, "+0x5c");
            }
            U64(b, "+0x30");
            string[] names = { "+0x38", "+0x68", "+0x6c", "+0x3c", "+0x40", "+0x44", "+0x70", "+0x74", "+0x78", "+0x48" };
            foreach (string n in names)
                U32(b, n);
            if (U32(b, "+0x60") != 0)
                U32(b, "+0x64");
            U32(b, "+0x4c");
            U32(b, "+0x50");
            U16(b, "+0x2c");
            U16(b, "+0x2e");
        }

        // ai_obj_load_ctor_keyed_with_ref (ai:0x10022f20).
        void KeyedRef(AiRecord b)
        {
            BufferOwner(b);
            KeyedName(b, "+0x40");
            OptPoly(b, "+0x2c");
            U64(b, "+0x30");
            U32(b, "+0x38");
            U32(b, "+0x3c");
        }

        // ai_script_node_ctor_from_file (ai:0x10026b30).
        void ScriptNode(AiRecord b)
        {
            U32(b, "+0x4");
            U64(b, "+0x8");
            U32(b, "+0x10");
            U32(b, "+0x14");
            U32(b, "+0x18");
            Str(b, "+0x1c");
            U32(b, "+0x2c");
            uint a20 = U32(b, "+0x20");
            uint a28 = U32(b, "+0x28");
            U32(b, "+0x24");
            if (a28 == 2 || a28 == 3 || a20 != 0)
            {
                U16(b, "+0x30");
                U16(b, "+0x32");
                U32(b, "+0x34");
            }
            if (a28 == 3)
            {
                U16(b, "+0x38");
                U16(b, "+0x3a");
            }
            U32(b, "+0x3c");
            if (U32(b, "+0x40") != 0)
            {
                U32(b, "+0x44");
                Str(b, "+0x48");
            }
            U32(b, "+0x4c");
            U32(b, "+0x50");
            U32(b, "+0x54");
            U32(b, "+0x58");
            uint v = U32(b, "+0x5c");
            if (v != 0)
            {
                CheckRepeat(v);
                Poly(b, "obj+0x5c");
                U32(b, "+0x60");
                U32(b, "+0x64");
            }
            OptPoly(b, "+0x68");
            ObjectRef(b, "+0x6c");
            ObjectRef(b, "+0x70");
        }

        // ai_load_object_collection_entry (ai:0x1000de90).
        AiRecord CollectionEntry()
        {
            AiRecord e = new AiRecord("entry");
            Str(e, "+0x0");
            if (U32(e, "+0x4") != 0)
            {
                U32(e, "+0x8");
                U32(e, "+0xc");
            }
            Str(e, "+0x10");
            U32(e, "+0x14");
            U32(e, "+0x18");
            U32(e, "+0x1c");
            Str(e, "+0x20");
            return e;
        }

        // ai_load_object_ref (ai:0x1004e4a0): u32 (0 = none), u32 type, the type's fields; not shared.
        void ObjectRef(AiRecord b, string name)
        {
            AiRecord r = new AiRecord("objref");
            if (U32(r, "value") != 0)
            {
                uint type = U32(r, "type");
                if (type == 7)
                {
                    // ai_pointer_array_owner_load ai:0x1004ebc0
                    uint n = Count(U32(r, "count"), 24);
                    List<AiRecord> list = new List<AiRecord>();
                    for (uint i = 0; i < n; i++)
                    {
                        AiRecord e = new AiRecord("entry");
                        U32(e, "+0x8");
                        U32(e, "+0xc");
                        U32(e, "+0x10");
                        Str(e, "+0x14");
                        U32(e, "+0x18");
                        U32(e, "+0x1c");
                        list.Add(e);
                    }
                    Field(r, "entries", AiFieldKind.Records, 0, list);
                    U32(r, "+0x20");
                    U32(r, "+0x24");
                    U32(r, "+0x28");
                }
                else if (type == 2)
                    U32(r, "+0x4");
                else if (type == 5 || type == 8)
                    U64(r, "+0x8");
                else if (type != 3 && type != 4 && type != 6)
                {
                    U32(r, "+0x4");
                    U64(r, "+0x8");
                }
            }
            Field(b, name, AiFieldKind.Record, 0, r);
        }

        // ai_file_read_kind_param_obj (ai:0x1001cd90): u32 kind; 2: two dwords, 3: three.
        void KindParam(AiRecord b, string name)
        {
            AiRecord r = new AiRecord("kindparam");
            uint k = U32(r, "kind");
            if (k == 2)
                U32Array(r, "values", 2);
            else if (k == 3)
                U32Array(r, "values", 3);
            Field(b, name, AiFieldKind.Record, 0, r);
        }

        // ai_file_read_shared_keyed_node (ai:0x10070560).
        void KeyedNode(AiRecord r, string name)
        {
            uint key = U32();
            AiRef x = RefField(r, name, AiFamily.KeyedNode, key);
            AiShared s;
            if (Cached(AiFamily.KeyedNode, key, out s))
            {
                x.Target = s;
                return;
            }
            int tag = (int)U32();
            AiRecord b = new AiRecord("keyed " + tag);
            switch (tag)
            {
                case 2: case 7:
                    U32(b, "+0x4");
                    break;
                case 3:     // ai_load_string_integer_record ai:0x10070430 + a dword
                    Str(b, "+0x8");
                    U32(b, "+0x10");
                    U32(b, "+0x14");
                    break;
                case 4:
                    U16(b, "+0x4");
                    U16(b, "+0x6");
                    break;
                case 5:
                    U32(b, "+0xc");
                    KeyedNode(b, "+0x4");
                    U32(b, "+0x10");
                    KeyedNode(b, "+0x8");
                    break;
                case 6:
                    U32(b, "+0x8");
                    TypedNode(b, "+0x4");
                    break;
                case 8:
                    U32(b, "+0x8");
                    KeyedName(b, "+0x4");
                    break;
                case 9:
                    break;
                case 10:
                    KeyedNode(b, "+0x4");
                    U32(b, "+0x8");
                    break;
                default:    // 11 and the default class: a string and a dword
                    Str(b, "+0x8");
                    U32(b, "+0x10");
                    break;
            }
            x.Target = Register(AiFamily.KeyedNode, key, tag, b);
            x.Defines = true;
        }

        // ai_file_read_shared_typed_node (ai:0x10070860).
        void TypedNode(AiRecord r, string name)
        {
            uint key = U32();
            AiRef x = RefField(r, name, AiFamily.TypedNode, key);
            AiShared s;
            if (Cached(AiFamily.TypedNode, key, out s))
            {
                x.Target = s;
                return;
            }
            int tag = (int)U32();
            AiRecord b = new AiRecord("typed " + tag);
            switch (tag)
            {
                case 2:
                    Str(b, "+0x8");
                    U32(b, "+0x10");
                    U32(b, "+0x14");
                    break;
                case 3:
                    U16(b, "+0x4");
                    U16(b, "+0x6");
                    break;
                case 4:
                    U32(b, "+0x4");
                    TypedNode(b, "+0x8");
                    break;
                default:
                    Str(b, "+0x8");
                    U32(b, "+0x10");
                    break;
            }
            x.Target = Register(AiFamily.TypedNode, key, tag, b);
            x.Defines = true;
        }

        // ai_load_keyed_object_b (ai:0x100704c0): key, (first time) a string and a dword.
        void KeyedName(AiRecord r, string name)
        {
            uint key = U32();
            AiRef x = RefField(r, name, AiFamily.KeyedName, key);
            AiShared s;
            if (Cached(AiFamily.KeyedName, key, out s))
            {
                x.Target = s;
                return;
            }
            AiRecord b = new AiRecord("name");
            Str(b, "+0x8");
            U32(b, "+0x10");
            x.Target = Register(AiFamily.KeyedName, key, 0, b);
            x.Defines = true;
        }

        // ---- primitives

        static string Off(int off)
        {
            return "+0x" + off.ToString("x");
        }

        void Field(AiRecord r, string name, AiFieldKind kind, ulong value, object data = null, int at = -1)
        {
            r.Fields.Add(new AiField { Name = name, Kind = kind, Value = value, Data = data, Offset = at });
        }

        uint U8(AiRecord r, string name)
        {
            int at = o;
            uint v = U8();
            Field(r, name, AiFieldKind.U8, v, null, at);
            return v;
        }

        uint U16(AiRecord r, string name)
        {
            int at = o;
            uint v = U16();
            Field(r, name, AiFieldKind.U16, v, null, at);
            return v;
        }

        uint U32(AiRecord r, string name)
        {
            int at = o;
            uint v = U32();
            Field(r, name, AiFieldKind.U32, v, null, at);
            return v;
        }

        void U64(AiRecord r, string name)
        {
            int at = o;
            Field(r, name, AiFieldKind.U64, U64(), null, at);
        }

        string Str(AiRecord r, string name)
        {
            int at = o;
            string s = Str();
            Field(r, name, AiFieldKind.Str, 0, s, at);
            return s;
        }

        void U32Array(AiRecord r, string name, int n)
        {
            int at = o;
            Field(r, name, AiFieldKind.U32Array, (ulong)n, U32s(n), at);
        }

        void U16Array(AiRecord r, string name, int n)
        {
            Need(n * 2);
            ushort[] a = new ushort[n];
            for (int i = 0; i < n; i++)
                a[i] = U16();
            Field(r, name, AiFieldKind.U16Array, (ulong)n, a);
        }

        void Need(long bytes)
        {
            if (bytes < 0 || o + bytes > d.Length)
                throw Bad("needs " + bytes + " bytes");
        }

        // A count read from the file, checked against what is left (each element at least minBytes).
        uint Count(uint n, int minBytes)
        {
            if ((long)n * minBytes > d.Length - o)
                throw Bad("count " + n);
            return n;
        }

        int Get32(int at)
        {
            return d[at] | (d[at + 1] << 8) | (d[at + 2] << 16) | (d[at + 3] << 24);
        }

        uint U8()
        {
            Need(1);
            return d[o++];
        }

        ushort U16()
        {
            Need(2);
            ushort v = (ushort)(d[o] | (d[o + 1] << 8));
            o += 2;
            return v;
        }

        uint U32()
        {
            Need(4);
            uint v = (uint)Get32(o);
            o += 4;
            return v;
        }

        ulong U64()
        {
            uint lo = U32();
            uint hi = U32();
            return lo | ((ulong)hi << 32);
        }

        uint[] U32s(int n)
        {
            Need((long)n * 4);
            uint[] a = new uint[n];
            Buffer.BlockCopy(d, o, a, 0, n * 4);
            o += n * 4;
            return a;
        }

        // sys_file_write_string_checked (ai:0x10031d10): u32 length, the bytes, no NUL.
        string Str()
        {
            uint n = U32();
            if (n > 0x10000)
                throw Bad("string length " + n);
            Need(n);
            string s = Encoding.Latin1.GetString(d, o, (int)n);
            o += (int)n;
            return s;
        }

        FormatException Bad(string what)
        {
            return new FormatException("s_ai.sav at 0x" + o.ToString("x") + ": " + what);
        }
    }
}
