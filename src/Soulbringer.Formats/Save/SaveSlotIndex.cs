// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Save
{
    // One 0x88-byte header of data/save/save.dat (save_menu_run 0x4493d0).
    public class SaveSlotHeader
    {
        public short Slot = -1;        // +0: slot number, -1 (0xffff) = empty
        public string Name = "";       // +2: UTF-16 name, 64 chars with the NUL
        public short PlayerLevel;      // +0x82: the player's level byte (GameObj +0x38)
        public int Time;               // +0x84: crt time() when saved
        public byte[] Raw = new byte[SaveSlotIndex.HeaderSize];

        public bool IsEmpty()
        {
            return Slot == -1;
        }
    }

    // data/save/save.dat: the five save/load menu slots; slot N's files are in data/save/save<N>/.
    // The original reads exactly 5 x 0x88 bytes. Names are rewritten into Raw so unedited bytes after the NUL stay.
    public class SaveSlotIndex
    {
        public const int SlotCount = 5;
        public const int HeaderSize = 0x88;
        public const int NameChars = 0x40;
        public SaveSlotHeader[] Slots = new SaveSlotHeader[SlotCount];

        public SaveSlotIndex()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                Slots[i] = new SaveSlotHeader();
                SaveBytes.SetUShort(Slots[i].Raw, 0, 0xffff);
            }
        }

        public static SaveSlotIndex Read(byte[] data)
        {
            SaveSlotIndex x = new SaveSlotIndex();
            if (data.Length < SlotCount * HeaderSize)
                throw new FormatException("save.dat: " + data.Length + " bytes, want " + SlotCount * HeaderSize);
            for (int i = 0; i < SlotCount; i++)
            {
                SaveSlotHeader h = x.Slots[i];
                Array.Copy(data, i * HeaderSize, h.Raw, 0, HeaderSize);
                h.Slot = SaveBytes.GetShort(h.Raw, 0);
                int n = 0;
                while (n < NameChars && SaveBytes.GetUShort(h.Raw, 2 + n * 2) != 0)
                    n++;
                h.Name = Encoding.Unicode.GetString(h.Raw, 2, n * 2);
                h.PlayerLevel = SaveBytes.GetShort(h.Raw, 0x82);
                h.Time = SaveBytes.GetInt(h.Raw, 0x84);
            }
            return x;
        }

        public byte[] Write()
        {
            byte[] o = new byte[SlotCount * HeaderSize];
            for (int i = 0; i < SlotCount; i++)
            {
                SaveSlotHeader h = Slots[i];
                SaveBytes.SetUShort(h.Raw, 0, h.Slot);
                // A full, unterminated name can occur in an existing header: preserve it verbatim.
                byte[] originalName = Encoding.Unicode.GetBytes(h.Name);
                bool fullUnchanged = originalName.Length == NameChars * 2;
                for (int n = 0; fullUnchanged && n < originalName.Length; n++)
                    if (h.Raw[2 + n] != originalName[n]) fullUnchanged = false;
                byte[] name = fullUnchanged ? originalName : Encoding.Unicode.GetBytes(LimitName(h.Name, NameChars - 1));
                int chars = Math.Min(name.Length / 2, NameChars - 1);
                if (!fullUnchanged && !SameName(h.Raw, name, chars))
                {
                    Array.Clear(h.Raw, 2, NameChars * 2);
                    Array.Copy(name, 0, h.Raw, 2, chars * 2);
                }
                SaveBytes.SetUShort(h.Raw, 0x82, h.PlayerLevel);
                SaveBytes.SetInt(h.Raw, 0x84, h.Time);
                Array.Copy(h.Raw, 0, o, i * HeaderSize, HeaderSize);
            }
            return o;
        }

        // UTF-16 capacity excludes the terminator; never cut a surrogate pair in half.
        public static string LimitName(string name, int capacity)
        {
            if (name == null) return "";
            int nul = name.IndexOf('\0');
            int length = Math.Min(nul < 0 ? name.Length : nul, capacity);
            if (length > 0 && char.IsHighSurrogate(name[length - 1])) length--;
            return name.Substring(0, length);
        }

        static bool SameName(byte[] raw, byte[] name, int chars)
        {
            for (int i = 0; i < chars * 2; i++)
            {
                if (raw[2 + i] != name[i])
                    return false;
            }
            return SaveBytes.GetUShort(raw, 2 + chars * 2) == 0;
        }

        // The slot directory under data/save ("save0".."save4"; the game also has save-1/save-2 autosaves).
        public static string SlotDirectory(int slot)
        {
            return "save" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // The three files of one save slot. s_ai.sav (ai.dll's object graph, ai_save_state_file 0x100098b0) is kept
    // opaque: only its first dword (format 0xc) is checked.
    public class SaveGameFiles
    {
        public const string MainName = "s_main.sav";
        public const string ScriptName = "s_script.sav";
        public const string AiName = "s_ai.sav";
        public SaveMainFile Main;
        public SaveScriptFile Script;
        public byte[] Ai;
        // The level PSTART (g_obj_table) belongs to; null = the header's level, as the original always writes. Set
        // between a level change in play (SaveLimbo, OriginalSave.MovePersons) and the next save, which writes the
        // header to match, and by rebuild saves from before 2026-10-26 (s_rebuild.sav "pstart" line, or inferred),
        // whose PSTART stayed on the files' old level; their next save moves the persons as the original would.
        public string PersonsLevel;

        // The person order (SaveLimbo.PersonOrder) s_ai.sav's actor records were written in; null = the current
        // one. s_ai.sav is kept as bytes: once persons moved between PSTART and LSTART its records no longer
        // line up with the persons and its positions are not used or written (AiMatchesPersons).
        public List<string> AiOrder;

        // The level s_ai.sav was written on, set with AiOrder: the same persons on another level (often only the hero,
        // everybody else parked) still need another file, since its colliders and grid are the level's.
        public string AiLevel;

        // Set by the rebuild's s_ai.sav person writer (NF-031) when the hero was written somewhere other than asked
        // (or exactly there): the map x/y to use as the camera focus so both games reload him at the same spot.
        public float[] HeroPlaced;

        // The persons' file as it was before the first level change since the load (MovePersons): parsed, with its
        // person order and dead flags, so a save on another level can rebuild s_ai.sav from it (savegame.md 5.7).
        public Ai.AiSaveSource AiSource;

        // Why the original will not load this save as the rebuild left it (persons without a record, a level change
        // whose s_ai.sav could not be rebuilt, ...); null = complete. Set by OriginalSave.Apply (NF-032).
        public List<string> Incomplete;

        public bool AiMatchesPersons()
        {
            if (AiOrder == null)
                return true;
            if (!string.Equals(AiLevel, PersonsLevelName(), System.StringComparison.OrdinalIgnoreCase))
                return false;
            List<string> now = SaveLimbo.PersonOrder(Main);
            if (now.Count != AiOrder.Count)
                return false;
            for (int i = 0; i < now.Count; i++)
                if (!string.Equals(now[i], AiOrder[i], StringComparison.Ordinal))
                    return false;
            return true;
        }

        // Marks s_ai.sav as not matching the persons (a sidecar said so).
        public void MarkAiStale()
        {
            AiOrder = new List<string> { "\0stale" };
            AiLevel = null;
        }

        public string PersonsLevelName()
        {
            return PersonsLevel ?? Main.LevelName();
        }

        public static SaveGameFiles Read(byte[] main, byte[] script, byte[] ai)
        {
            SaveGameFiles s = new SaveGameFiles();
            s.Main = SaveMainFile.Read(main);
            s.Script = SaveScriptFile.Read(script);
            s.Ai = ai;
            return s;
        }

        public static SaveGameFiles ReadDirectory(string dir)
        {
            return Read(System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, MainName)),
                System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, ScriptName)),
                System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, AiName)));
        }

        public void WriteDirectory(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, MainName), Main.Write());
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, ScriptName), Script.Write());
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, AiName), Ai);
        }
    }
}
