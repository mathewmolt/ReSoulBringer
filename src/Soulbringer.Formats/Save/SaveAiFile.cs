// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save
{
    // s_ai.sav: ai.dll's object graph (docs/formats/savegame.md 5). The file is kept byte for byte (Raw); the header
    // and the motion-cache list are decoded exactly, the rest only located: person actor records are found by their
    // two state snapshots (ai_state_snapshot_save ai:0x10033d80), which hold the actor's map x/y and heading. The
    // order of the person records is g_obj_table (PSTART) order, then every LSTART record (save_write_game_file
    // 0x598880 -> renderer vtable +0x208 = ai_save_object_state ai:0x10009a80 per person).
    // The full sequential parse is Soulbringer.Formats.Save.Ai.AiSaveReader (docs 5.3); this class stays the raw-byte
    // copy-through and the snapshot locator (5.2).
    public class SaveAiFile
    {
        public byte[] Raw;

        // ai_save_state_file (ai:0x100098b0) header.
        public int Version;            // 0xc
        public int LevelField64;       // level object +0x64 (7 in every sample)
        public double LevelTime;       // level object +0x10: the AI clock
        public int LevelField18;       // level object +0x18 (4)
        public int Global4c, Global50, Global54;   // 0x10085b4c..b54 (0, 0.2f bits, 0)
        public ushort[] Words = new ushort[4];     // 0x10085b60..b66 (200, 200, 400, 400)
        public string Name;            // 0x10085b20 (empty in every sample)
        public List<AiMotionEntry> Motions = new List<AiMotionEntry>();   // ai_named_entry_list_save: the motion cache
        public int HeaderEnd;          // offset of the path-finding groups (level-data dependent, not decoded)

        public static SaveAiFile Read(byte[] data)
        {
            SaveAiFile f = new SaveAiFile();
            f.Raw = data;
            if (data == null || data.Length < 48)
                return f;
            int o = 0;
            f.Version = SaveBytes.GetInt(data, o); o += 4;
            f.LevelField64 = SaveBytes.GetInt(data, o); o += 4;
            f.LevelTime = BitConverter.ToDouble(data, o); o += 8;
            f.LevelField18 = SaveBytes.GetInt(data, o); o += 4;
            f.Global4c = SaveBytes.GetInt(data, o); o += 4;
            f.Global50 = SaveBytes.GetInt(data, o); o += 4;
            f.Global54 = SaveBytes.GetInt(data, o); o += 4;
            for (int i = 0; i < 4; i++, o += 2)
                f.Words[i] = SaveBytes.GetUShort(data, o);
            f.Name = ReadString(data, ref o);
            int n = SaveBytes.GetInt(data, o); o += 4;
            for (int i = 0; i < n && o < data.Length; i++)
            {
                AiMotionEntry e = new AiMotionEntry();
                e.Name = ReadString(data, ref o);
                e.Field10 = SaveBytes.GetInt(data, o);
                e.Field08 = SaveBytes.GetInt(data, o + 4);
                e.Field0c = SaveBytes.GetInt(data, o + 8);
                o += 12;
                f.Motions.Add(e);
            }
            f.HeaderEnd = o;
            return f;
        }

        public byte[] Write()
        {
            return Raw;
        }

        // ai.dll strings: u32 length, the bytes, no NUL (sys_file_write_string_checked ai:0x10031d10).
        static string ReadString(byte[] d, ref int o)
        {
            int len = SaveBytes.GetInt(d, o);
            o += 4;
            if (len <= 0 || o + len > d.Length)
                return "";
            string s = System.Text.Encoding.ASCII.GetString(d, o, len);
            o += len;
            return s;
        }

        // ---- person actor records ----

        // Every actor-record snapshot pair in file order: an actor's two state snapshots (actor +0x28 = where it
        // is, +0x2c = where it is heading) written back to back with the same leading object reference.
        public List<AiActorPosition> FindActorPositions()
        {
            List<AiActorPosition> list = new List<AiActorPosition>();
            byte[] a = Raw;
            if (a == null)
                return list;
            int o = HeaderEnd;
            while (o < a.Length - 0x60)
            {
                int len1 = SnapshotLength(a, o);
                if (len1 > 0)
                {
                    int o2 = o + len1;
                    int len2 = SnapshotLength(a, o2);
                    if (len2 > 0 && SaveBytes.GetInt(a, o2) == SaveBytes.GetInt(a, o))
                    {
                        AiActorPosition p = new AiActorPosition();
                        p.Offset = o;
                        p.PosOffset = PositionOffset(a, o);
                        p.GoalOffset = PositionOffset(a, o2);
                        p.X = SaveBytes.GetUShort(a, p.PosOffset + 8);
                        p.Y = SaveBytes.GetUShort(a, p.PosOffset + 10);
                        p.Heading = SaveBytes.GetFloat(a, p.PosOffset + 4);
                        p.Cell = SaveBytes.GetInt(a, p.PosOffset);
                        list.Add(p);
                        o = o2 + len2;
                        continue;
                    }
                }
                o++;
            }
            return list;
        }

        // Snapshot fields as written (+0 object ref, +4, +0xc, +0x10 [three dwords +0x14 when +0x10 != 0], +0x20,
        // +0x24 heading, u16 +0x28 x, u16 +0x2a y, +0x2c (0 here: a non-null one is followed by an object), +0x30,
        // +0x38, +0x3c): byte length, or 0 when the bytes at o do not look like one.
        static int SnapshotLength(byte[] a, int o)
        {
            if (o < 0 || o + 0x38 > a.Length)
                return 0;
            uint r = (uint)SaveBytes.GetInt(a, o);
            if (r < 0x10000 || r == 0xffffffff)
                return 0;
            int p = PositionOffset(a, o);
            uint cell = (uint)SaveBytes.GetInt(a, p);
            if (cell > 0x10000)
                return 0;
            float h = SaveBytes.GetFloat(a, p + 4);
            if (!(h >= 0 && h < 6.2832f) || (h != 0 && h < 1e-6f))
                return 0;
            int x = SaveBytes.GetUShort(a, p + 8), y = SaveBytes.GetUShort(a, p + 10);
            if (x == 0 || y == 0 || x == 0xffff || y == 0xffff)
                return 0;
            if (SaveBytes.GetInt(a, p + 12) != 0)
                return 0;
            return p + 0x1c - o;
        }

        // Offset of the +0x20 dword (then heading, x, y) of the snapshot at o.
        static int PositionOffset(byte[] a, int o)
        {
            return o + 16 + (SaveBytes.GetInt(a, o + 12) != 0 ? 12 : 0);
        }

        // The actor records of the current level's persons (PSTART order), or null when they cannot be matched
        // reliably. The candidates before the first one standing at a parked (LSTART) person's spot are taken in
        // order; the match is accepted only when the player's candidate lies at the camera focus (camera B goal =
        // the followed hero's map x/y), else when there are exactly as many candidates as persons.
        public List<AiActorPosition> CurrentPersons(int count, int playerIndex, bool haveFocus, float focusX, float focusY,
            ICollection<long> parkedSpots)
        {
            List<AiActorPosition> all = FindActorPositions();
            List<AiActorPosition> pre = new List<AiActorPosition>();
            foreach (AiActorPosition p in all)
            {
                if (parkedSpots != null && parkedSpots.Contains(Spot(p.X, p.Y)))
                    break;
                pre.Add(p);
            }
            if (Matches(pre, count, playerIndex, haveFocus, focusX, focusY))
                return pre.GetRange(0, count);
            // Actors parked off-map (100, 100) are not persons of the table.
            List<AiActorPosition> f = pre.FindAll(p => !(p.X == 100 && p.Y == 100));
            if (Matches(f, count, playerIndex, haveFocus, focusX, focusY))
                return f.GetRange(0, count);
            return null;
        }

        static bool Matches(List<AiActorPosition> list, int count, int playerIndex, bool haveFocus, float fx, float fy)
        {
            if (list.Count < count)
                return false;
            if (haveFocus && playerIndex >= 0 && playerIndex < count)
                return Math.Abs(list[playerIndex].X - fx) < 400 && Math.Abs(list[playerIndex].Y - fy) < 400;
            return list.Count == count;
        }

        public static long Spot(int x, int y)
        {
            return ((long)x << 32) | (uint)y;
        }

        // Moves an actor: both snapshots get the new x/y and heading (in place, same size).
        public void SetPosition(AiActorPosition p, float x, float y, float heading)
        {
            ushort ux = (ushort)Math.Max(1, Math.Min(0xfffe, (int)Math.Round(x)));
            ushort uy = (ushort)Math.Max(1, Math.Min(0xfffe, (int)Math.Round(y)));
            while (heading < 0)
                heading += (float)(2 * Math.PI);
            while (heading >= 2 * Math.PI)
                heading -= (float)(2 * Math.PI);
            int[] offs = { p.PosOffset, p.GoalOffset };
            foreach (int o in offs)
            {
                SaveBytes.SetFloat(Raw, o + 4, heading);
                SaveBytes.SetUShort(Raw, o + 8, ux);
                SaveBytes.SetUShort(Raw, o + 10, uy);
            }
            p.X = ux;
            p.Y = uy;
            p.Heading = heading;
        }
    }

    public class AiMotionEntry
    {
        public string Name;            // "special\MHRa1": a motion-capture clip held by the cache
        public int Field10, Field08, Field0c;   // entry +0x10 (refcount, 1), +8 / +0xc (resource pointers, stale)
    }

    // One actor's located position in s_ai.sav.
    public class AiActorPosition
    {
        public int Offset;             // first snapshot
        public int PosOffset, GoalOffset;   // the +0x20 dword of each snapshot (then heading, u16 x, u16 y)
        public int X, Y;               // map units
        public float Heading;          // radians
        public int Cell;               // snapshot +0x20 (meaning unknown; changes as the actor moves)
    }
}
