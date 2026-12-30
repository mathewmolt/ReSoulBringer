// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Map
{
    [System.Flags]
    public enum MapCellFlags : byte
    {
        None = 0,
        DrawAsQuad = 0x01,     // ground drawn as one quad (corners TL, TR, BR, BL)
        AltDiagonal = 0x02,    // split TR-BL instead of TL-BR
    }

    // One terrain grid cell, 0x38 bytes on disk (docs/formats/terrain.md).
    // The cell at (col,row) owns the grid corner at world (col*256, row*256).
    public class MapCell
    {
        public int[] U = new int[4];    // +0x00 16.16 texel u of corners TL, TR, BR, BL
        public int[] V = new int[4];    // +0x10 16.16 texel v
        public byte Page;               // +0x20 texture page
        public int Height;              // +0x24 corner height (world units, up)
        public sbyte Shade;             // +0x28 light level, 0 = normal, -128 = black
        public MapCellFlags Flags;      // +0x29
        public byte FeatureMask;        // +0x2a nonzero: has a raised feature; bit k = draw feature face k
        public byte Unknown2B;          // +0x2b
        public ushort FeatureIndex;     // +0x2c index into the .spt table
        public byte Unknown2E;          // +0x2e
        public byte HideGround;         // +0x2f nonzero: the ground surface is not drawn
        public int XformHead;           // +0x30 runtime model chain head (-1 none); rebuilt at load
        public uint RegionFlags;        // +0x34 bits 1..2: compass north; other bits: runtime flags cleared/rebuilt at load
    }
}
