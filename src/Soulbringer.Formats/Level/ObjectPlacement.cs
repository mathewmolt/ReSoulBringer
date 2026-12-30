// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Level
{
    // One placed model of a level's object table (<map>.dat, docs/formats/level-objects.md).
    // was: the 0x44-byte xform record appended by map_dat_load_object_placements (0x55dc34)
    public class ObjectPlacement
    {
        public int ModelIndex;     // O=  index into the file's MODEL= list           (xform +0x10, as a model record pointer)
        public int X;              // X=  world units, east                           (+0x00)
        public int Y;              // Y=  world units, south (the model's Z axis)     (+0x08)
        public int Height;         // H=  world units, up                             (+0x04)
        public float Angle;        // RX= rotation about the up axis, radians         (+0x0c)
        public float ScaleX;       // SX=                                              (+0x18)
        public float ScaleY;       // SY= (up axis)                                    (+0x1c)
        public float ScaleZ;       // SZ=                                              (+0x20)
        public int Region;         // DF= region byte: drawn when the current region equals it, or either is 5 (+0x25)
        public int NoCollision;    // COL= bit 0: no collision shapes are loaded for this object (+0x38 bit 0)
    }
}
