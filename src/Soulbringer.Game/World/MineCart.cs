// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;

namespace Soulbringer.World
{
    // One 0x18-byte MINESTART record (game 0x3537640). Numbering is zero based here;
    // MoveCart takes 1..7, CARTINAREA takes 0..6, as in the original.
    public class MineCart
    {
        public byte[] Raw = new byte[24];
        public int Placement = -1;
        public ObjectPlacement Pose;
        public ColFile Body;
        public float X, Y, Speed;
        public byte Direction;
        public float Left, Right, Top, Bottom;
        public bool Moving;
    }
}
