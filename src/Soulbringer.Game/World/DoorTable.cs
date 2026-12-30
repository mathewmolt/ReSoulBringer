// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;

namespace Soulbringer.World
{
    // Every level's doors in one table, like the original's g_door_table (0x34fac20, 0xe0-byte records, count
    // g_door_count 0x3532c20). Loaded once from all levels' doors.dat; the current level's live doors (DoorSet) are
    // bound from it on entry and written back. Keys are (level, name), compared case-insensitively; lookups take
    // the first match like the original's loops. docs/mechanics/save-state.md "Doors".
    public class DoorTable
    {
        public List<DoorEntry> Entries = new List<DoorEntry>();

        // was: door_reset_and_load_all_with_lost (0x688290) -> door_load_all_levels (0x482290): every level of
        // maps.dat (in its order) contributes its levels/<dir>/doors.dat; a missing file is skipped. (lostdoors.dat is
        // read first but the count is reset right after, so it never contributes.)
        public static DoorTable Load(IFileSystem fs)
        {
            DoorTable t = new DoorTable();
            if (fs == null || !fs.Exists("data/maps.dat"))
                return t;
            foreach (MapsDatEntry m in MapsDat.Parse(fs.ReadAllText("data/maps.dat")))
            {
                string path = "levels/" + m.Directory + "/doors.dat";
                if (fs.Exists(path))
                    t.AddRecords(DoorRecord.Parse(fs.ReadAllText(path), path));
            }
            return t;
        }

        public void AddRecords(List<DoorRecord> records)
        {
            foreach (DoorRecord r in records)
                Add(r);
        }

        public DoorEntry Add(DoorRecord r)
        {
            DoorEntry e = new DoorEntry();
            e.Level = r.Level;
            e.Name = r.Name;
            e.State = (DoorState)r.State;
            e.Flags = r.Flags;
            e.Speed = r.Speed;
            e.Progress = Door.ProgressOf(e.State);
            Entries.Add(e);
            return e;
        }

        // The first door `name` of `level`, or null.
        public DoorEntry Get(string level, string name)
        {
            foreach (DoorEntry e in Entries)
            {
                if (Same(e.Level, level) && Same(e.Name, name))
                    return e;
            }
            return null;
        }

        // Sets a door of any level to `state` at once (a transient state keeps its progress and finishes animating
        // when the level is live). Returns false when the door does not exist. Does not touch the live DoorSet:
        // for the current level go through PlaySession.SetDoorsByName.
        public bool Set(string level, string name, DoorState state)
        {
            DoorEntry e = Get(level, name);
            if (e == null)
                return false;
            SetEntry(e, state);
            return true;
        }

        // Every door called `name` in every level gets `state`: the original's instant script commands
        // IDoorOpen/IDoorClosed/IDoorLocked. was: door_reset_closed_by_name (0x488f94, state 0),
        // door_set_open_by_name (0x488874, state 1), door_force_open_by_name (0x488144, state 2)
        public int SetAll(string name, DoorState state)
        {
            int n = 0;
            foreach (DoorEntry e in Entries)
            {
                if (Same(e.Name, name))
                {
                    SetEntry(e, state);
                    n++;
                }
            }
            return n;
        }

        static void SetEntry(DoorEntry e, DoorState state)
        {
            e.State = state;
            if (state == DoorState.Open || state == DoorState.Closed || state == DoorState.Locked)
                e.Progress = Door.ProgressOf(state);
        }

        // Leaving a level: transients snap to their end state, then each door of `level` copies its state to every
        // door of the same name in any level (the two sides of an arch, e.g. deriv_faith in eriv and Faith).
        // Progress is not copied; entering re-derives it from the state.
        // was: door_table_sync_states (0x4873c0), called by level_unload_objects_to_limbo (0x58eec0)
        public void Sync(string level)
        {
            foreach (DoorEntry e in Entries)
            {
                if (e.State == DoorState.Closing)
                    SetEntry(e, DoorState.Closed);
                else if (e.State == DoorState.Opening)
                    SetEntry(e, DoorState.Open);
                else if (e.State == DoorState.Locking)
                    SetEntry(e, DoorState.Locked);
            }
            foreach (DoorEntry e in Entries)
            {
                if (!Same(e.Level, level))
                    continue;
                foreach (DoorEntry o in Entries)
                {
                    if (Same(o.Name, e.Name))
                        o.State = e.State;
                }
            }
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
