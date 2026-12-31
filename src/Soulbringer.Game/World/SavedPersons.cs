// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;

namespace Soulbringer.World
{
    // A person the world remembers on some level: the original's g_obj_table entry of the current level (s_main
    // PSTART) or a record of the per-level "limbo" store (LSTART) for the others. Loaded from and written back to
    // the original save files (OriginalSave); the play session turns the current level's ones into live persons.
    // docs/formats/savegame.md 3.3 / 3.4.
    public class SavedPerson
    {
        public string Name;
        public string Level;               // level directory (paths.dat name)
        public bool HasPosition;           // false: the save's position could not be decoded (s_ai.sav, see 5.2)
        public float X, Y, Heading;        // map units, radians
        public int Hp, HpMax, Mana, ManaMax;
        public int ExperienceValue;
        public bool HasExperienceValue; // PSTART and LSTART preserve GameObj +0x34
        public bool Removed;               // taken off the map by a script (RemoveC) in this session
        public Soulbringer.Items.Item Weapon;                      // held item (GameObj +0x174)
        public List<Soulbringer.Items.Item> Carried = new List<Soulbringer.Items.Item>();   // backpack (+0x100)
        public Soulbringer.Scripting.ControlRecord Control;      // its controller (s_rebuild.sav; null: none saved)
        public bool Frozen;                // FreezeC still in force (s_rebuild.sav "pose")
        public int ScriptFlags;            // PersonPose.Locked | CannotBeHit | Invisible | Runs (s_rebuild.sav "pose")
        public float McapTime = -1;        // still in its PlaceC ... mcap capture: the playhead; -1 not (s_rebuild.sav "pose")

        public int Fall;                   // dead: the fall it died in (norm/fall1..8); 0 not known, or it never fell (Horath)
        public string HeldMotion;          // the end of a Capture it still holds (mcap/SPECIAL file name); null: none

        // Dead in the original's sense: objmgr_person_name_not_alive (0x5f6d64) checks hp > 0 only.
        public bool Dead { get { return Hp <= 0; } }
    }

    public class SavedPersonList
    {
        public List<SavedPerson> Persons = new List<SavedPerson>();

        public SavedPerson Find(string level, string name)
        {
            foreach (SavedPerson p in Persons)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(p.Level, level, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return null;
        }

        public List<SavedPerson> OnLevel(string level)
        {
            return Persons.FindAll(p => string.Equals(p.Level, level, StringComparison.OrdinalIgnoreCase));
        }

        public SavedPerson Get(string level, string name)
        {
            SavedPerson p = Find(level, name);
            if (p == null)
            {
                p = new SavedPerson();
                p.Name = name;
                p.Level = level;
                Persons.Add(p);
            }
            return p;
        }
    }

    // data/paths.dat: the level directories in the order the original numbers its level slots (byte 0x34fac14
    // count, names at 0x35376fc; LSTART groups and limbo records +0x260 use this index). was: sys_init_data_paths 0x6871a0
    public static class LevelSlotTable
    {
        public static List<string> Load(IFileSystem fs)
        {
            List<string> list = new List<string>();
            if (fs == null || !fs.Exists("data/paths.dat"))
                return list;
            string[] t = fs.ReadAllText("data/paths.dat").Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int n;
            if (t.Length == 0 || !int.TryParse(t[0], out n))
                return list;
            for (int i = 1; i <= n && i < t.Length; i++)
                list.Add(t[i]);
            return list;
        }
    }
}
