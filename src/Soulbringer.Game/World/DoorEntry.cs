// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Interaction;

namespace Soulbringer.World
{
    // One door of the game-wide door table: the saved part of a 0xe0-byte door record (g_door_table, 0x34fac20).
    // The parts/poses stay in doors.dat (static data); only what changes during play is kept here.
    // docs/mechanics/save-state.md "Doors".
    public class DoorEntry
    {
        public string Level;         // +0xbd level directory the door belongs to (as written in doors.dat)
        public string Name;          // +0x94
        public DoorState State;      // +0x91
        public int Flags;            // +0x92 bit 0: no animation calls (script NotADoor sets it)
        public float Speed;          // +0xb4 progress per 30 ms game tick (script SetDoorSpeed)
        public float Progress;       // +0xb8 1 = pose A (closed), 0 = pose B (open)
    }
}
