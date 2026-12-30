// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Soulbringer.Formats.Save.Ai
{
    // Writes an AiSaveFile in the original's order (save_write_game_file 0x598880 -> renderer vtable +0x200..+0x20c).
    // Shared objects follow the original's write-once registries: the first reference writes key, class id and
    // body, every later one only the key. The two byte counts and the cell-walk count are computed.
    public class AiSaveWriter
    {
        readonly MemoryStream s = new MemoryStream();
        readonly HashSet<uint>[] written;

        AiSaveWriter()
        {
            int n = Enum.GetValues(typeof(AiFamily)).Length;
            written = new HashSet<uint>[n];
            for (int i = 0; i < n; i++)
                written[i] = new HashSet<uint>();
        }

        public static byte[] Write(AiSaveFile f)
        {
            AiSaveWriter w = new AiSaveWriter();
            w.WriteFile(f);
            return w.s.ToArray();
        }

        void WriteFile(AiSaveFile f)
        {
            U32((uint)f.Version);
            U32((uint)f.LevelField64);
            U64(f.LevelTime);
            U32((uint)f.LevelField18);
            U32((uint)f.Global4c);
            U32((uint)f.Global50);
            U32((uint)f.Global54);
            foreach (ushort v in f.Words)
                U16(v);
            Str(f.Name);
            U32((uint)f.Motions.Count);
            foreach (AiMotionCacheEntry e in f.Motions)
            {
                Str(e.Name);
                U32((uint)e.Field10);
                U32((uint)e.Field08);
                U32((uint)e.Field0c);
            }
            foreach (AiKeyPair p in f.PathfindPairs)
            {
                U32(p.A);
                U32(p.B);
            }
            U32((uint)f.MapWidth);
            U32((uint)f.MapHeight);
            U32s(f.MapArray60);
            U32s(f.MapArray64);
            U32s(f.MapArray68);
            U32((uint)s.Length);                       // 0x1008585c = g_ai_out_bytes_written
            foreach (AiSpatialEntry e in f.Transforms)
                Spatial(e);
            foreach (AiSpatialEntry e in f.Teleports)
                Spatial(e);
            foreach (AiActorEntry a in f.Actors)
            {
                Spatial(a.Link);
                if (a.Link.Key == 0)
                    U32(a.ListNode);
                Record(a.Actor);
            }
            U32((uint)f.CellWalkKeys.Length);
            U32s(f.CellWalkKeys);
            U32((uint)s.Length);
            U32(0);
        }

        void Spatial(AiSpatialEntry e)
        {
            U32(e.Key);
            if (e.Key == 0)
                return;
            Record(e.Object);
            U32s(e.VisitKeys);
        }

        void Record(AiRecord r)
        {
            foreach (AiField f in r.Fields)
            {
                switch (f.Kind)
                {
                    case AiFieldKind.U8:
                        s.WriteByte((byte)f.Value);
                        break;
                    case AiFieldKind.U16:
                        U16((ushort)f.Value);
                        break;
                    case AiFieldKind.U32:
                        U32((uint)f.Value);
                        break;
                    case AiFieldKind.U64:
                        U64(f.Value);
                        break;
                    case AiFieldKind.Str:
                        Str((string)f.Data);
                        break;
                    case AiFieldKind.U16Array:
                        foreach (ushort v in (ushort[])f.Data)
                            U16(v);
                        break;
                    case AiFieldKind.U32Array:
                        U32s((uint[])f.Data);
                        break;
                    case AiFieldKind.Record:
                        Record((AiRecord)f.Data);
                        break;
                    case AiFieldKind.Records:
                        foreach (AiRecord c in (List<AiRecord>)f.Data)
                            Record(c);
                        break;
                    case AiFieldKind.TimedNames:
                        {
                            List<AiTimedName> list = (List<AiTimedName>)f.Data;
                            U32((uint)list.Count);
                            foreach (AiTimedName t in list)
                            {
                                Str(t.Name);
                                U64(t.Bits);
                            }
                        }
                        break;
                    case AiFieldKind.Ref:
                        Ref((AiRef)f.Data);
                        break;
                }
            }
        }

        void Ref(AiRef r)
        {
            U32(r.Key);
            if (r.Target == null || !written[(int)r.Family].Add(r.Key))
                return;
            switch (r.Family)
            {
                case AiFamily.Resource:
                    s.WriteByte((byte)r.Target.ClassId);
                    break;
                case AiFamily.Poly:
                case AiFamily.KeyedNode:
                case AiFamily.TypedNode:
                    U32((uint)r.Target.ClassId);
                    break;
            }
            Record(r.Target.Body);
        }

        void U16(ushort v)
        {
            s.WriteByte((byte)v);
            s.WriteByte((byte)(v >> 8));
        }

        void U32(uint v)
        {
            s.WriteByte((byte)v);
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)(v >> 16));
            s.WriteByte((byte)(v >> 24));
        }

        void U64(ulong v)
        {
            U32((uint)v);
            U32((uint)(v >> 32));
        }

        void U32s(uint[] a)
        {
            byte[] b = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, b, 0, b.Length);
            s.Write(b, 0, b.Length);
        }

        void Str(string t)
        {
            byte[] b = Encoding.Latin1.GetBytes(t ?? "");
            U32((uint)b.Length);
            s.Write(b, 0, b.Length);
        }
    }
}
