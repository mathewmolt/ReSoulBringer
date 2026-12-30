// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // The parsed s_ai.sav (docs/formats/savegame.md 5). AiSaveReader fills it in file order, AiSaveWriter writes it back
    // byte for byte. Fields whose meaning is not known are kept as they were read (named by their offset in the
    // original object, "+0x14"), so a later step can build the same records from rebuild state.
    public class AiSaveFile
    {
        // 1: ai_save_state_file (ai:0x100098b0)
        public int Version = 0xc;
        public int LevelField64;               // level object +0x64 (mcapver.txt, 7)
        public ulong LevelTime;                // level object +0x10: the AI clock (double bits)
        public int LevelField18;               // level object +0x18 (4)
        public int Global4c, Global50, Global54;
        public ushort[] Words = new ushort[4];  // 0x10085b60..b66
        public string Name = "";               // 0x10085b20
        public List<AiMotionCacheEntry> Motions = new List<AiMotionCacheEntry>();
        // 1b: ai_pathfind_write_all_groups (ai:0x1003fcd0): (motion key, auxiliary key) per pathfind node
        public List<AiKeyPair> PathfindPairs = new List<AiKeyPair>();
        public int MapWidth, MapHeight;        // map object +0x10, +0x14
        public uint[] MapArray60, MapArray64, MapArray68;   // ai_obj_save_3_arrays: w*h dwords each
        // 2: ai_save_shared_polymorphic_node (ai:0x10009a20) per transform, then two per teleport of the level
        public List<AiSpatialEntry> Transforms = new List<AiSpatialEntry>();
        public List<AiSpatialEntry> Teleports = new List<AiSpatialEntry>();
        // 3: ai_save_object_state (ai:0x10009a80): g_obj_table order (PSTART), then every LSTART record by group
        public List<AiActorEntry> Actors = new List<AiActorEntry>();
        // 4: ai_save_run_cell_walk_and_close_file (ai:0x10009af0): the keys of the map-cell objects' sub-objects
        public uint[] CellWalkKeys = new uint[0];

        public double Time
        {
            get { return BitConverter.Int64BitsToDouble((long)LevelTime); }
        }
    }

    public class AiMotionCacheEntry
    {
        public string Name;                    // "special\MHRa1"
        public int Field10, Field08, Field0c;  // refcount, stale resource pointers
    }

    public struct AiKeyPair
    {
        public uint A, B;
        public AiKeyPair(uint a, uint b) { A = a; B = b; }
    }

    // A spatial (collision) object written by its vtable +0x2c (ai_file_read_obj ai:0x10066f20 reads it) and the keys
    // its vtable +0x1c visitor writes (one per leaf: the object itself, or each child of a kind-4 group).
    public class AiSpatialEntry
    {
        public uint Key;                       // the object pointer; 0 = none
        public AiRecord Object;                // kind + fields (null when Key == 0)
        public uint[] VisitKeys = new uint[0];
    }

    // One person's record (ai_save_object_state + ai_save_actor_full_state_record ai:0x10051390).
    public class AiActorEntry
    {
        public AiSpatialEntry Link;            // actor +0x98 (collision link); Key == 0 = none
        public uint ListNode;                  // actor +0x114 when there is no link (0 = off-map, e.g. limbo)
        public AiRecord Actor;
        public int PointCount;                 // capture points of the character type (arrays +0xe4/+0xe8)

        public AiRecord Position { get { return Actor.Record("+0x28"); } }   // where the actor is
        public AiRecord Goal { get { return Actor.Record("+0x2c"); } }       // where it is going
        public int CharacterType { get { return (int)Actor.U32("+0x13c"); } } // index into mcap/ctypes.txt
    }

    public enum AiFieldKind
    {
        U8, U16, U32, U64, Str, U16Array, U32Array, Ref, Record, Records, TimedNames
    }

    // One value of a record, in file order.
    public class AiField
    {
        public string Name;
        public AiFieldKind Kind;
        public ulong Value;                    // U8 / U16 / U32 / U64
        public object Data;                    // string, ushort[], uint[], AiRef, AiRecord, List<AiRecord>, List<AiTimedName>
        public int Offset = -1;                // where it was read in the file (-1: built, not read)

        public override string ToString()
        {
            return Name + "=" + (Data ?? (object)("0x" + Value.ToString("x")));
        }
    }

    public class AiTimedName
    {
        public string Name;
        public ulong Bits;                     // 8 bytes after the name (a double, presumably a time)
    }

    // A sequence of fields, as read.
    public class AiRecord
    {
        public string Type;                    // "actor", "snapshot", "poly 0x29", "spatial 2", ...
        public List<AiField> Fields = new List<AiField>();

        public AiRecord(string type) { Type = type; }

        public AiField Find(string name)
        {
            foreach (AiField f in Fields)
            {
                if (f.Name == name)
                    return f;
            }
            return null;
        }

        public uint U32(string name)
        {
            AiField f = Find(name);
            return f != null ? (uint)f.Value : 0;
        }

        public float F32(string name)
        {
            return BitConverter.Int32BitsToSingle((int)U32(name));
        }

        public AiRecord Record(string name)
        {
            AiField f = Find(name);
            return f != null ? f.Data as AiRecord : null;
        }

        public AiRef Ref(string name)
        {
            AiField f = Find(name);
            return f != null ? f.Data as AiRef : null;
        }

        public void Set(string name, ulong value)
        {
            AiField f = Find(name);
            if (f == null)
                throw new ArgumentException(Type + " has no field " + name);
            f.Value = value;
        }

        public override string ToString()
        {
            return Type + " (" + Fields.Count + " fields)";
        }
    }

    // The registries of shared objects: each is written once (key, then class id and body), later only its key.
    public enum AiFamily
    {
        Poly,          // ai_save_obj_ref_once ai:0x1005d2c0 / ai_file_read_shared_polymorphic_node ai:0x1005d320
        Resource,      // ai_save_obj_ref_once_b ai:0x1004a780 / ai_file_read_shared_named_resource ai:0x10049ab0
        KeyedNode,     // ai_file_read_shared_keyed_node ai:0x10070560
        TypedNode,     // ai_file_read_shared_typed_node ai:0x10070860
        KeyedName,     // ai_load_keyed_object_b ai:0x100704c0
    }

    public class AiShared
    {
        public AiFamily Family;
        public uint Key;
        public int ClassId;                    // poly / node tag, resource type; KeyedName: 0
        public AiRecord Body;
    }

    // A reference to a shared object: the key and the object it names (null for key 0).
    public class AiRef
    {
        public AiFamily Family;
        public uint Key;
        public AiShared Target;
        public bool Defines;                   // as read: this occurrence carried the body

        public override string ToString()
        {
            return Family + " 0x" + Key.ToString("x") + (Target != null ? " class 0x" + Target.ClassId.ToString("x") : "");
        }
    }
}
