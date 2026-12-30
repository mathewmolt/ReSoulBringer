// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Level;
using Soulbringer.World;

namespace Soulbringer.Interaction
{
    // One live door of the current level: its parts are placements of <map>.dat that swing (and/or slide) between
    // pose A (progress 1) and pose B (progress 0). docs/formats/level-objects.md `doors.dat`,
    // docs/mechanics/interaction.md. Progress advances by Speed per 30 ms tick of the 1.5x game clock (g_frame_dt).
    public class Door
    {
        public const int NoAnimationFlag = 1;   // flags bit 0: no renderer calls; also lets the player close an open door

        public string Name;
        public DoorState State;
        public int Flags;
        public float Speed;          // progress per 30 ms game tick (0.03 in the shipped files: ~0.67 s real time)
        public float Progress;
        public DoorPart[] Parts;
        public int[] Placements;     // placement index per part (resolved by pose A position)
        public int Revision;         // bumped whenever the pose changes (renderers and collision rebuild)
        public DoorEntry Entry;      // its record in the game-wide table (WorldState.Doors); null when unbound

        // was: door_table_read_records_from_stream (0x4824b0): progress is reset from the state on load.
        public static float ProgressOf(DoorState s)
        {
            return s == DoorState.Open || s == DoorState.Opening ? 0.0f : 1.0f;
        }

        public bool IsOpen()
        {
            return State == DoorState.Open || State == DoorState.Opening;
        }

        // Original fixed footprint: +0x68 disables it on opening (0x48b424), +0x64 restores it
        // before closing (0x48b0e4). ai:0x10003b70 adds 0x400 to shape flags; 0x10003b40 removes it.
        // Flag bit 0 skips these calls, keeping the original footprint through every pose.
        public bool BlocksMovement()
        {
            return (Flags & NoAnimationFlag) != 0 || !IsOpen();
        }

        public bool IsMoving()
        {
            return State == DoorState.Opening || State == DoorState.Closing || State == DoorState.Locking;
        }

        // Advances the animation by `ticks` 30 ms game ticks; true if the pose changed.
        // was: door_update_animations (0x48c4c0)
        public bool Update(double ticks)
        {
            if (State == DoorState.Closing || State == DoorState.Locking)
            {
                Progress = (float)(ticks * Speed + Progress);
                if (Progress > 1.0f)
                {
                    State = State == DoorState.Closing ? DoorState.Closed : DoorState.Locked;
                    Progress = 1.0f;
                }
                Revision++;
                return true;
            }
            if (State == DoorState.Opening)
            {
                Progress = (float)(Progress - ticks * Speed);
                if (!(Progress >= 0.0f))
                {
                    State = DoorState.Open;
                    Progress = 0.0f;
                }
                Revision++;
                return true;
            }
            return false;
        }

        // The placement of part k at the current progress: position B + (A - B) * p, angle B + wrap(A - B) * p.
        // was: door_update_animations (0x48c4c0) door_apply_links
        public ObjectPlacement PosedPart(ObjectPlacement saved, int k)
        {
            DoorPart part = Parts[k];
            double ang = (double)part.AngleA - part.AngleB;
            if (!(Math.PI >= ang))
                ang -= 2 * Math.PI;
            if (-Math.PI > ang)
                ang += 2 * Math.PI;
            double t = Progress;
            ObjectPlacement p = new ObjectPlacement();
            p.ModelIndex = saved.ModelIndex;
            p.X = (int)((part.PoseA[0] - part.PoseB[0]) * t + part.PoseB[0]);
            p.Height = (int)((part.PoseA[1] - part.PoseB[1]) * t + part.PoseB[1]);
            p.Y = (int)((part.PoseA[2] - part.PoseB[2]) * t + part.PoseB[2]);
            p.Angle = (float)(part.AngleB + ang * t);
            p.ScaleX = saved.ScaleX;
            p.ScaleY = saved.ScaleY;
            p.ScaleZ = saved.ScaleZ;
            p.Region = saved.Region;
            p.NoCollision = saved.NoCollision;
            return p;
        }
    }
}
