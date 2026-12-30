// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.World;

namespace Soulbringer.Interaction
{
    // The doors of the current level (doors.dat records whose level is this directory), bound to their placements.
    // docs/formats/level-objects.md `doors.dat`, docs/mechanics/interaction.md.
    public class DoorSet
    {
        public List<Door> Doors = new List<Door>();
        public bool[] IsDoorPart = new bool[0];   // per placement: drawn and collided by the door, not statically
        public int Revision;

        // was: door_relink_transforms_for_level (0x48d2d0), door_bind_transforms_and_apply_pose (0x487714):
        // a part's placement is the last one whose (X, H, Y) equals pose A; a part without a match drops the door.
        // State, flags and speed come from `table` (the game-wide door table) when given, else from doors.dat; a door
        // the table lacks is added to it. Progress is re-derived from a settled state like
        // door_bind_transforms_and_apply_pose (open 0, closed/locked 1); a transient keeps the table's progress.
        public static DoorSet Bind(LevelObjects objects)
        {
            return Bind(objects, null);
        }

        public static DoorSet Bind(LevelObjects objects, DoorTable table)
        {
            DoorSet set = new DoorSet();
            set.IsDoorPart = new bool[objects.Placements.Count];
            foreach (DoorRecord r in objects.Doors)
            {
                if (!string.Equals(r.Level, objects.Directory, StringComparison.OrdinalIgnoreCase))
                    continue;
                int[] idx = new int[r.Parts.Length];
                bool ok = true;
                for (int k = 0; k < r.Parts.Length && ok; k++)
                {
                    idx[k] = FindPlacement(objects, r.Parts[k]);
                    ok = idx[k] >= 0;
                }
                if (!ok)
                    continue;
                Door d = new Door();
                d.Name = r.Name;
                d.State = (DoorState)r.State;
                d.Flags = r.Flags;
                d.Speed = r.Speed;
                d.Progress = Door.ProgressOf(d.State);
                if (table != null)
                {
                    DoorEntry e = table.Get(r.Level, r.Name);
                    if (e == null)
                        e = table.Add(r);
                    d.Entry = e;
                    d.State = e.State;
                    d.Flags = e.Flags;
                    d.Speed = e.Speed;
                    d.Progress = d.IsMoving() ? e.Progress : Door.ProgressOf(d.State);
                }
                d.Parts = r.Parts;
                d.Placements = idx;
                foreach (int i in idx)
                    set.IsDoorPart[i] = true;
                set.Doors.Add(d);
            }
            return set;
        }

        // The original searches from the last xform down (door_relink_transforms_for_level), so with two
        // placements at the same spot the later one is the door's.
        static int FindPlacement(LevelObjects objects, DoorPart part)
        {
            for (int i = objects.Placements.Count - 1; i >= 0; i--)
            {
                ObjectPlacement p = objects.Placements[i];
                if (p.X == part.PoseA[0] && p.Height == part.PoseA[1] && p.Y == part.PoseA[2])
                    return i;
            }
            return -1;
        }

        // Writes every live door back to its table entry (state, progress, flags, speed).
        public void Store()
        {
            foreach (Door d in Doors)
            {
                if (d.Entry == null)
                    continue;
                d.Entry.State = d.State;
                d.Entry.Progress = d.Progress;
                d.Entry.Flags = d.Flags;
                d.Entry.Speed = d.Speed;
            }
        }

        // Reloads every live door from its table entry (after a script changed the table); true if a pose changed.
        public bool Load()
        {
            bool changed = false;
            foreach (Door d in Doors)
            {
                if (d.Entry == null)
                    continue;
                if (d.State != d.Entry.State || d.Progress != d.Entry.Progress)
                {
                    d.Progress = d.Entry.Progress;
                    d.Revision++;
                    changed = true;
                }
                d.State = d.Entry.State;
                d.Flags = d.Entry.Flags;
                d.Speed = d.Entry.Speed;
            }
            if (changed)
                Revision++;
            return changed;
        }

        public Door Find(string name)
        {
            foreach (Door d in Doors)
            {
                if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            return null;
        }

        // The door owning placement i, or null.
        public Door OwnerOf(int placement)
        {
            foreach (Door d in Doors)
            {
                foreach (int i in d.Placements)
                {
                    if (i == placement)
                        return d;
                }
            }
            return null;
        }

        // Advances every door; true if any pose changed.
        public bool Update(double ticks)
        {
            bool changed = false;
            foreach (Door d in Doors)
            {
                if (d.Update(ticks))
                    changed = true;
            }
            if (changed)
                Revision++;
            return changed;
        }

        // Player activation follows door_activate_by_name (0x48b784): only settled closed doors open;
        // only settled open doors with flag bit 0 close. Transients cannot be reversed by player clicks.
        // Every use except of an open door without flag bit 0 posts "od_<name>" for the scripts (misc_strtab_add_unique
        // 0x48e6a4; prefix "od_" at 0x367dec4), locked doors included: wsoul JumpIntoTheWell (MSG-od_dWELL) opens the
        // locked well, manorint ConfrontCrux reads MSG-od_dMEETING. Only the hero uses doors (the click / walk-to
        // path, the p_/u_ commands); persons never call door_activate_by_name.
        public const string ScriptMessagePrefix = "od_";

        // The one door whose locked use shows no "Locked." (the name at 0x367dec8, compared with crt_stricmp in
        // door_activate_by_name).
        public const string WellDoor = "dwell";

        public static bool IsWell(Door d)
        {
            return d != null && string.Equals(d.Name, WellDoor, StringComparison.OrdinalIgnoreCase);
        }

        public static DoorResult Activate(Soulbringer.Play.PlaySession s, Door d, bool closedPoseBlocked)
        {
            if (s.Script != null && (d.State != DoorState.Open || (d.Flags & Door.NoAnimationFlag) != 0))
            {
                PostOnce(s, ScriptMessagePrefix + d.Name);
                // OB-020: eriv's ErivAllisDoor waits for c_o_dallis, which the original never posts.
                string level = s.Level != null ? s.Level.Directory : null;
                string allis = Soulbringer.World.OriginalBugFixes.AllisDoorMessage(s.OriginalAllisDoorSilent, level, d.Name);
                if (allis != null)
                    PostOnce(s, allis);
            }
            return Activate(d, closedPoseBlocked);
        }

        // Queues a script message unless the table already holds it (misc_strtab_add_unique 0x48e6a4, case-insensitive).
        static void PostOnce(Soulbringer.Play.PlaySession s, string m)
        {
            foreach (string q in s.Script.Engine.Messages.Queue)
            {
                if (string.Equals(q, m, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            s.Script.Engine.Messages.Post(m);
        }

        public static DoorResult Activate(Door d, bool closedPoseBlocked)
        {
            switch (d.State)
            {
                case DoorState.Locked:
                    if (IsWell(d))
                        return DoorResult.Nothing;
                    return (d.Flags & Door.NoAnimationFlag) == 0 ? DoorResult.Locked : DoorResult.Nothing;
                case DoorState.Closed:
                    d.State = DoorState.Opening;
                    return DoorResult.Opening;
                case DoorState.Open:
                    if ((d.Flags & Door.NoAnimationFlag) == 0)
                        return DoorResult.Nothing;
                    d.State = DoorState.Closing;
                    return DoorResult.Closing;
            }
            return DoorResult.Nothing;
        }
    }
}
