// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // A collision circle: radius and local centre (x, y). The centre is rotated and scaled with the object.
    // was: xform_place_collision_object (0x67d5c0)
    public struct ColCircle
    {
        public int Radius;
        public int X;
        public int Y;
    }
}
