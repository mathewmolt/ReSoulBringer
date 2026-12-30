// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save
{
    // Moving persons between PSTART (g_obj_table, the current level) and the per-level limbo store (LSTART) on a
    // level change, on the file model, as the original does in memory (docs/formats/savegame.md 3.4, 6):
    //   level_unload_objects_to_limbo (0x58eec0): every g_obj_table entry, last to first, hero included, is appended
    //     to the left level's slot (GameObj copy, slot_enabled, part count, actor x/y/heading, slot index, time,
    //     rand seed, actor +0x40), after 40 settle steps (g_game_time += 0.25 each, then -= 10).
    //   level_finish_load_and_init (0x58f810): g_game_time = T - 10, 40 steps of += 0.25 each restoring the entered
    //     slot's records last to first (obj_restore_saved_person 0x545d88: only when g_game_time > the record's
    //     time), then T + 0.01 and a last pass; the map script runs; then the hero, if not on the table yet, is
    //     taken from whatever slot holds him (obj_place_or_spawn_by_name 0x5c9640) and appended.
    public static class SaveLimbo
    {
        public const string Hero = "P";

        // The record level_unload_objects_to_limbo writes for one g_obj_table person. x/y: actor map x/y (u16 in
        // the actor), heading: actor +0x10 (radians). Bytes it does not write (+0x264, slot dwords past the count)
        // are 0, as in every sample.
        public static LimboPersonRecord Park(PersonRecord p, int slot, int x, int y, float heading, double time)
        {
            byte[] r = new byte[LimboPersonRecord.Size];
            Array.Copy(p.Raw, 0, r, 0, PersonRecord.Size);
            int n = p.SlotEnabled != null ? p.SlotEnabled.Length / 4 : 0;
            if (n > LimboPersonRecord.MaxSlots)
                n = LimboPersonRecord.MaxSlots;
            if (n > 0)
                Array.Copy(p.SlotEnabled, 0, r, 0x1d0, n * 4);
            SaveBytes.SetInt(r, 0x250, p.SlotEnabled != null ? p.SlotEnabled.Length / 4 : 0);
            SaveBytes.SetInt(r, 0x254, x & 0xffff);
            SaveBytes.SetInt(r, 0x258, y & 0xffff);
            SaveBytes.SetFloat(r, 0x25c, heading);
            SaveBytes.SetInt(r, 0x260, slot);
            BitConverter.TryWriteBytes(new Span<byte>(r, 0x268, 8), time);
            SaveBytes.SetInt(r, 0x270, p.RandSeed);
            SaveBytes.SetInt(r, 0x274, p.ActorExtra);
            return new LimboPersonRecord(r);
        }

        // The g_obj_table entry obj_restore_saved_person makes of a record (the model's part count is assumed to
        // still match +0x250, which it does unless the data changed between save and load).
        public static PersonRecord Restore(LimboPersonRecord r)
        {
            byte[] raw = new byte[PersonRecord.Size];
            Array.Copy(r.Raw, 0, raw, 0, PersonRecord.Size);
            PersonRecord p = new PersonRecord(raw);
            int n = Math.Max(0, Math.Min(r.SlotCount, LimboPersonRecord.MaxSlots));
            p.SlotEnabled = new byte[n * 4];
            Array.Copy(r.Raw, 0x1d0, p.SlotEnabled, 0, n * 4);
            p.RandSeed = r.RandSeed;
            p.ActorExtra = r.ActorExtra;
            return p;
        }

        // g_game_time when the records are parked: T after the 40 settle steps of 0x58eec0.
        public static double ParkTime(double now)
        {
            double t = now;
            for (int i = 0; i < 40; i++)
                t = 0.25 + t;
            return t - 10.0;
        }

        public static void EnsureSlots(SaveMainFile m, int count)
        {
            while (m.LevelLimbo.Count < count)
                m.LevelLimbo.Add(new List<byte[]>());
        }

        // Every PSTART person into `slot`, last to first. position(i) gives person i's actor x, y, heading.
        public static void ParkAll(SaveMainFile m, int slot, double now, Func<int, Tuple<int, int, float>> position)
        {
            EnsureSlots(m, slot + 1);
            double time = ParkTime(now);
            for (int i = m.Persons.Count - 1; i >= 0; i--)
            {
                Tuple<int, int, float> at = position(i);
                m.LevelLimbo[slot].Add(Park(m.Persons[i], slot, at.Item1, at.Item2, at.Item3, time).Raw);
            }
            m.Persons.Clear();
        }

        // The entered level's records back into PSTART, in the order level_finish_load_and_init restores them.
        // now: g_game_time when the level is entered. Returns how many were restored.
        public static int RestoreLevel(SaveMainFile m, int slot, double now)
        {
            if (slot < 0 || slot >= m.LevelLimbo.Count)
                return 0;
            List<byte[]> recs = m.LevelLimbo[slot];
            int restored = 0;
            double g = now - 10.0;
            for (int step = 0; step <= 40; step++)
            {
                if (step < 40)
                    g = 0.25 + g;
                else
                    g = now + 0.01;
                for (int j = recs.Count - 1; j >= 0; j--)
                {
                    LimboPersonRecord r = new LimboPersonRecord(recs[j]);
                    if (!(g > r.Time))
                        continue;
                    m.Persons.Add(Restore(r));
                    recs.RemoveAt(j);
                    restored++;
                }
            }
            return restored;
        }

        // obj_place_or_spawn_by_name's limbo branch: the first record named `name` (slots in order) goes to the end
        // of PSTART. False when the table already has the person or no slot holds it.
        public static bool PlaceFromLimbo(SaveMainFile m, string name)
        {
            foreach (PersonRecord p in m.Persons)
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return false;
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    LimboPersonRecord r = new LimboPersonRecord(m.LevelLimbo[g][i]);
                    if (!string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    m.Persons.Add(Restore(r));
                    m.LevelLimbo[g].RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        // RemoveC / KillC of a g_obj_table person: its record is appended to `limboSlot` (the slot past the levels) with
        // map x/y and heading 0 and the time unsettled, and it leaves PSTART. False when PSTART has no such person.
        // was: obj_send_to_limbo_by_name_current_level (0x4d92d4)
        public static bool SendToLimbo(SaveMainFile m, string name, int limboSlot, double time)
        {
            for (int i = 0; i < m.Persons.Count; i++)
            {
                PersonRecord p = m.Persons[i];
                if (p.IsPlayer() || !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                EnsureSlots(m, limboSlot + 1);
                m.LevelLimbo[limboSlot].Add(Park(p, limboSlot, 0, 0, 0f, time).Raw);
                RemoveFromTable(m, i);
                return true;
            }
            return false;
        }

        // The PSTART index of the person `name` (not the hero), -1 none.
        public static int TableIndexOf(SaveMainFile m, string name)
        {
            for (int i = 0; i < m.Persons.Count; i++)
                if (!m.Persons[i].IsPlayer() && string.Equals(m.Persons[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        // The index of the first record named `name` in LSTART group `g`, -1 none.
        public static int IndexInGroup(SaveMainFile m, int g, string name)
        {
            if (g < 0 || g >= m.LevelLimbo.Count)
                return -1;
            for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                if (string.Equals(new LimboPersonRecord(m.LevelLimbo[g][i]).Name, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        // The first LSTART group holding a record named `name`, -1 none.
        public static int GroupOf(SaveMainFile m, string name)
        {
            for (int g = 0; g < m.LevelLimbo.Count; g++)
                foreach (byte[] r in m.LevelLimbo[g])
                    if (string.Equals(new LimboPersonRecord(r).Name, name, StringComparison.OrdinalIgnoreCase))
                        return g;
            return -1;
        }

        // obj_destroy (0x54aedc): the last g_obj_table entry moves into the freed slot, and the camera target (CAMSTART
        // dword 14, a table index) follows it.
        static void RemoveFromTable(SaveMainFile m, int i)
        {
            int last = m.Persons.Count - 1;
            if (i != last)
                m.Persons[i] = m.Persons[last];
            m.Persons.RemoveAt(last);
            if (m.Camera != null && m.Camera.Length >= 15 * 4 && m.CameraTarget() == last)
                SaveBytes.SetInt(m.Camera, 14 * 4, i);
        }

        // The not-on-the-table branch of the same function (KillC): the first record named `name` in a slot other than
        // `limboSlot` is moved, unchanged (+0x260 too), to the end of `limboSlot`.
        public static bool MoveToLimbo(SaveMainFile m, string name, int limboSlot)
        {
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    if (!string.Equals(new LimboPersonRecord(m.LevelLimbo[g][i]).Name, name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (g == limboSlot)
                        return false;
                    byte[] r = m.LevelLimbo[g][i];
                    m.LevelLimbo[g].RemoveAt(i);
                    EnsureSlots(m, limboSlot + 1);
                    m.LevelLimbo[limboSlot].Add(r);
                    return true;
                }
            }
            return false;
        }

        // obj_place_or_spawn_by_name's limbo branch for the record of one slot: the first record named `name` in `slot`
        // goes to the end of PSTART. False when the slot holds none.
        public static bool TakeFromSlot(SaveMainFile m, int slot, string name)
        {
            if (slot < 0 || slot >= m.LevelLimbo.Count)
                return false;
            for (int i = 0; i < m.LevelLimbo[slot].Count; i++)
            {
                LimboPersonRecord r = new LimboPersonRecord(m.LevelLimbo[slot][i]);
                if (!string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                m.Persons.Add(Restore(r));
                m.LevelLimbo[slot].RemoveAt(i);
                return true;
            }
            return false;
        }

        // person_remove_by_name (0x5f5d24) on the file model: the PSTART person (slot -1) or the first record of `slot`
        // named `name` is deleted. False when there is none.
        public static bool Delete(SaveMainFile m, int slot, string name)
        {
            if (slot < 0)
            {
                for (int i = 0; i < m.Persons.Count; i++)
                {
                    if (m.Persons[i].IsPlayer() || !string.Equals(m.Persons[i].Name, name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    RemoveFromTable(m, i);
                    return true;
                }
                return false;
            }
            if (slot >= m.LevelLimbo.Count)
                return false;
            for (int i = 0; i < m.LevelLimbo[slot].Count; i++)
            {
                if (!string.Equals(new LimboPersonRecord(m.LevelLimbo[slot][i]).Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                m.LevelLimbo[slot].RemoveAt(i);
                return true;
            }
            return false;
        }

        // The persons in s_ai.sav order (ai_save_object_state per person: g_obj_table, then every LSTART record
        // in group order): s_ai.sav's actor records stay valid only while this sequence is unchanged.
        public static List<string> PersonOrder(SaveMainFile m)
        {
            List<string> list = new List<string>();
            foreach (PersonRecord p in m.Persons)
                list.Add(p.Name);
            for (int g = 0; g < m.LevelLimbo.Count; g++)
                foreach (byte[] r in m.LevelLimbo[g])
                    list.Add(g + ":" + SaveBytes.GetString(r, 0, 24));
            return list;
        }
    }
}
