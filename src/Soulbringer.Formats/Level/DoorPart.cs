// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Level
{
    // One moving object of a door (a leaf): it blends between two poses with the door's progress 0..1.
    // File line: "xformIndex ax ay az bx by bz angleA angleB"; the index is rewritten on load by finding the placement
    // whose (X, Height, Y) equals pose A, so this reader keeps it only as the saved value.
    // was: door_read_link_pose (0x48276c); 0x24-byte link record at 0x34fac20 + door * 0xe0 + part * 0x24
    public class DoorPart
    {
        public int SavedIndex;       // +0x00 placement index when the file was saved (stale; re-resolved by position)
        public int[] PoseA = new int[3];   // +0x04 x, height, y of the placement (progress 1.0, "open" key)
        public int[] PoseB = new int[3];   // +0x10 x, height, y at progress 0.0
        public float AngleA;         // +0x1c rotation at progress 1.0 (radians)
        public float AngleB;         // +0x20 rotation at progress 0.0 (radians)
    }
}
