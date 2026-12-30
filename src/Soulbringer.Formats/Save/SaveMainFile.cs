// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save
{
    // data/save/save<N>/s_main.sav, written by save_write_game_file (0x598880): tagged sections of raw memory
    // records. Read splits it into its sections and records; Write puts the same bytes back, so an unedited file
    // round-trips byte-identical. Spec: docs/formats/savegame.md 3.
    public class SaveMainFile
    {
        public byte[] Level = new byte[0x100];        // HEADERSTART: level directory (maps.dat name, 0x100 field)
        public byte[] MapFile = new byte[0x14];       // map file name ("east.map")
        public int LastTeleFlag;                      // LASTTELE_START dword 0x1e786a8
        public string LastTele;                       // tele.dat entry the player last arrived by (null = none)
        public byte[] CompareName = new byte[0x100];  // 0x2092cec, checked by save_read_header_and_compare
        public List<MapEntityRecord> Entities = new List<MapEntityRecord>();  // ISTART
        public byte[] CellHeads;                      // IMID: map width*height entity list heads (indices)
        public List<PersonRecord> Persons = new List<PersonRecord>();         // PSTART/PBODY
        public List<byte[]> Doors = new List<byte[]>();                       // DSTART/DBODY, 0xe0 each (doors.dat records)
        public byte[] Camera;                         // CAMSTART: 20 dwords
        public byte[] Misc;                           // MISCSTART body
        public List<byte[]> Particles = new List<byte[]>();                   // EMSTART, 0x34 each
        public List<List<byte[]>> LevelLimbo = new List<List<byte[]>>();      // LSTART: per level, 0x278-byte persons
        public byte[] Macros;                         // MACSTART body
        public byte[] Mines;                          // MINESTART body
        public byte[] StringTable;                    // LINTERSTART body
        public List<byte[]> Shops = new List<byte[]>();                       // SHOPSSTART, 0xfd8 each
        public byte[] Ad;                             // ADSTART body: inventory screen selection

        public const int DoorSize = 0xe0;
        public const int ParticleSize = 0x34;
        public const int LimboSize = 0x278;
        public const int ShopSize = 0xfd8;
        public const int CameraSize = 80;
        public const int MacrosSize = 16 * 0x208 + 10 * 0x2b0 + 4;
        public const int AdSize = 15 * 4;

        public string LevelName()
        {
            return SaveBytes.GetString(Level, 0, Level.Length);
        }

        public void SetLevelName(string s)
        {
            Array.Clear(Level, 0, Level.Length);
            SaveBytes.SetString(Level, 0, Level.Length, s);
        }

        public string MapFileName()
        {
            return SaveBytes.GetString(MapFile, 0, MapFile.Length);
        }

        public PersonRecord Player()
        {
            for (int i = 0; i < Persons.Count; i++)
            {
                if (Persons[i].IsPlayer())
                    return Persons[i];
            }
            return null;
        }

        // The LSTART person at (level slot, index): a view over the same bytes.
        public LimboPersonRecord Limbo(int level, int index)
        {
            return new LimboPersonRecord(LevelLimbo[level][index]);
        }

        // Camera vec3 B goal (g_camera_b_goal 0x3575f70): the followed person's map x, y and terrain height.
        public float CameraFloat(int index)
        {
            return SaveBytes.GetFloat(Camera, index * 4);
        }

        public int CameraTarget()
        {
            return SaveBytes.GetInt(Camera, 14 * 4);
        }

        // g_game_time (double) inside MISC: after 6 bytes, two dwords and the 0x4c-byte modifier records.
        public double GameTime()
        {
            int n = SaveBytes.GetInt(Misc, 10);
            return BitConverter.ToDouble(Misc, 14 + n * 0x4c);
        }

        // was: save_read_game_file (0x598190) / save_load_world_sections (0x5998a0)
        public static SaveMainFile Read(byte[] data)
        {
            SaveMainFile f = new SaveMainFile();
            SaveCursor c = new SaveCursor(data);
            c.Tag("HEADERSTART");
            f.Level = c.Take(0x100);
            f.MapFile = c.Take(0x14);
            c.Tag("HEADEREND");
            c.Tag("LASTTELE_START\0");
            f.LastTeleFlag = c.Int32();
            f.LastTele = CountedString(c);
            c.Tag("LASTTELE_END\0");
            f.CompareName = c.Take(0x100);

            c.Tag("ISTART");
            int n = c.Int32();
            for (int i = 0; i < n; i++)
                f.Entities.Add(new MapEntityRecord(c.Take(MapEntityRecord.Size)));
            c.Tag("IMID");
            f.CellHeads = c.TakeUntil("IENDPSTART");
            c.Tag("IEND");

            c.Tag("PSTART");
            n = c.Int32();
            c.Tag("PBODY");
            for (int i = 0; i < n; i++)
            {
                PersonRecord p = new PersonRecord(c.Take(PersonRecord.Size));
                int slots = c.Int32();
                p.SlotEnabled = c.Take(slots * 4);
                p.RandSeed = c.Int32();
                p.ActorExtra = c.Int32();
                f.Persons.Add(p);
            }
            c.Tag("PEND");

            c.Tag("DSTART");
            n = c.Int32();
            c.Tag("DBODY");
            for (int i = 0; i < n; i++)
                f.Doors.Add(c.Take(DoorSize));
            c.Tag("DEND");

            c.Tag("CAMSTART");
            f.Camera = c.Take(CameraSize);
            c.Tag("CAMEND");

            c.Tag("MISCSTART");
            f.Misc = c.Take(MiscLength(data, c.Pos));
            c.Tag("MISCEND");

            c.Tag("EMSTART");
            n = c.Int32();
            for (int i = 0; i < n; i++)
                f.Particles.Add(c.Take(ParticleSize));
            c.Tag("EMEND");

            c.Tag("LSTART");
            while (!c.Peek("LEND"))
            {
                n = c.Int32();
                List<byte[]> lv = new List<byte[]>();
                for (int i = 0; i < n; i++)
                    lv.Add(c.Take(LimboSize));
                f.LevelLimbo.Add(lv);
            }
            c.Tag("LEND");

            c.Tag("MACSTART");
            f.Macros = c.Take(MacrosSize);
            c.Tag("MACEND");
            c.Tag("MINESTART");
            f.Mines = c.TakeUntil("MINEENDLINTERSTART");
            c.Tag("MINEEND");
            c.Tag("LINTERSTART");
            f.StringTable = c.Take(4 + 0x1000);
            c.Tag("LINTEREND");

            c.Tag("SHOPSSTART");
            n = c.Int32();
            for (int i = 0; i < n; i++)
                f.Shops.Add(c.Take(ShopSize));
            c.Tag("SHOPSEND");
            c.Tag("ADSTART");
            f.Ad = c.Take(AdSize);
            c.Tag("ADEND");
            if (!c.AtEnd())
                throw new FormatException("save: " + (data.Length - c.Pos) + " bytes after ADEND");
            return f;
        }

        // was: save_write_game_file (0x598880) / save_write_world_state (0x59a0a0)
        public byte[] Write()
        {
            SaveWriter w = new SaveWriter();
            w.Tag("HEADERSTART");
            w.Bytes(Level);
            w.Bytes(MapFile);
            w.Tag("HEADEREND");
            w.Tag("LASTTELE_START\0");
            w.Int32(LastTeleFlag);
            WriteCountedString(w, LastTele);
            w.Tag("LASTTELE_END\0");
            w.Bytes(CompareName);

            w.Tag("ISTART");
            w.Int32(Entities.Count);
            for (int i = 0; i < Entities.Count; i++)
                w.Bytes(Entities[i].Raw);
            w.Tag("IMID");
            w.Bytes(CellHeads);
            w.Tag("IEND");

            w.Tag("PSTART");
            w.Int32(Persons.Count);
            w.Tag("PBODY");
            for (int i = 0; i < Persons.Count; i++)
            {
                PersonRecord p = Persons[i];
                w.Bytes(p.Raw);
                w.Int32(p.SlotEnabled.Length / 4);
                w.Bytes(p.SlotEnabled);
                w.Int32(p.RandSeed);
                w.Int32(p.ActorExtra);
            }
            w.Tag("PEND");

            w.Tag("DSTART");
            w.Int32(Doors.Count);
            w.Tag("DBODY");
            for (int i = 0; i < Doors.Count; i++)
                w.Bytes(Doors[i]);
            w.Tag("DEND");
            w.Tag("CAMSTART");
            w.Bytes(Camera);
            w.Tag("CAMEND");
            w.Tag("MISCSTART");
            w.Bytes(Misc);
            w.Tag("MISCEND");
            w.Tag("EMSTART");
            w.Int32(Particles.Count);
            for (int i = 0; i < Particles.Count; i++)
                w.Bytes(Particles[i]);
            w.Tag("EMEND");
            w.Tag("LSTART");
            for (int g = 0; g < LevelLimbo.Count; g++)
            {
                w.Int32(LevelLimbo[g].Count);
                for (int i = 0; i < LevelLimbo[g].Count; i++)
                    w.Bytes(LevelLimbo[g][i]);
            }
            w.Tag("LEND");
            w.Tag("MACSTART");
            w.Bytes(Macros);
            w.Tag("MACEND");
            w.Tag("MINESTART");
            w.Bytes(Mines);
            w.Tag("MINEEND");
            w.Tag("LINTERSTART");
            w.Bytes(StringTable);
            w.Tag("LINTEREND");
            w.Tag("SHOPSSTART");
            w.Int32(Shops.Count);
            for (int i = 0; i < Shops.Count; i++)
                w.Bytes(Shops[i]);
            w.Tag("SHOPSEND");
            w.Tag("ADSTART");
            w.Bytes(Ad);
            w.Tag("ADEND");
            return w.ToArray();
        }

        // A free entity record (group 0xff) to reuse, else a new one appended; returns its index.
        public int AllocEntity()
        {
            for (int i = 0; i < Entities.Count; i++)
            {
                if (Entities[i].IsFree())
                    return i;
            }
            Entities.Add(MapEntityRecord.NewFree());
            return Entities.Count - 1;
        }

        // g_obj_serial_counter: the number the next person made gets (GameObj +0x1cc).
        public int ObjectSerial
        {
            get { return SaveBytes.GetInt(Misc, SerialAt()); }
            set { SaveBytes.SetInt(Misc, SerialAt(), value); }
        }

        int SerialAt()
        {
            int p = 14 + SaveBytes.GetInt(Misc, 10) * 0x4c + 8 + 16 + 2 + 4;
            return p + 4 + SaveBytes.GetInt(Misc, p) * 0x54;
        }

        // The MISC body's length (save_write_misc 0x59bc70): 6 bytes, target id, n*0x4c, game time, 4 compass
        // dwords, 2 bytes, a dword, n*0x54 (doves), serial counter, n*0x24, 7 dwords.
        static int MiscLength(byte[] d, int start)
        {
            int p = start + 6 + 4;
            int n = SaveBytes.GetInt(d, p);
            p += 4 + n * 0x4c + 8 + 16 + 2 + 4;
            n = SaveBytes.GetInt(d, p);
            p += 4 + n * 0x54 + 4;
            n = SaveBytes.GetInt(d, p);
            p += 4 + n * 0x24 + 28;
            return p - start;
        }

        // save_write_counted_string (0x616c88): u16 strlen, then the string and its NUL when not empty.
        public static string CountedString(SaveCursor c)
        {
            int len = c.UInt16();
            if (len == 0)
                return null;
            byte[] b = c.Take(len + 1);
            return System.Text.Encoding.Latin1.GetString(b, 0, len);
        }

        public static void WriteCountedString(SaveWriter w, string s)
        {
            if (s == null || s.Length == 0)
            {
                w.UInt16(0);
                return;
            }
            w.UInt16((ushort)s.Length);
            w.Bytes(System.Text.Encoding.Latin1.GetBytes(s));
            w.Out.Add(0);
        }
    }
}
