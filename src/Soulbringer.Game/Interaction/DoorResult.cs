// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Interaction
{
    // What activating a door did.
    public enum DoorResult
    {
        Nothing = 0,
        Opening = 1,
        Closing = 2,
        Locked = 3,      // message 0xe0
        Blocked = 4,     // something stands in the closed pose
    }
}
