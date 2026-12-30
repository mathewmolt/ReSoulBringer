// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Interaction
{
    // The door record's state byte (+1), docs/formats/level-objects.md `doors.dat`. Progress 1.0 is pose A (the
    // placement as saved in <map>.dat, which is how the shipped doors stand: closed), progress 0.0 is pose B (open).
    // was: door_update_animations (0x48c4c0), door_activate_by_name (0x48b784), dooropen/doorclosed script queries
    public enum DoorState
    {
        Open = 0,         // progress 0 (pose B); the "dooropen" query is state 0 or 8
        Closed = 1,       // progress 1 (pose A)
        Locked = 2,       // progress 1 (pose A); activating it posts message 0xe0
        Closing = 4,      // progress rises to 1, then Closed
        Opening = 8,      // progress falls to 0, then Open
        Locking = 0x10,   // progress rises to 1, then Locked
    }
}
