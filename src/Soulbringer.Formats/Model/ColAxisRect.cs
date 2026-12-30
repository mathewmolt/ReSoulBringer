// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // An axis-aligned collision rectangle in the object's local ground plane (x, z), as stored in a .col file.
    // The game swaps X1/X2 and Y1/Y2 when they are reversed.  // was: xform_place_collision_object (0x67d5c0)
    public struct ColAxisRect
    {
        public int X1;
        public int Y1;
        public int X2;
        public int Y2;
    }
}
