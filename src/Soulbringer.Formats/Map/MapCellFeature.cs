// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Map
{
    public enum FeatureShape : byte
    {
        WholeCellBlock = 0,   // whole cell raised, ground hidden
        StripNorth = 1,
        StripEast = 2,
        StripSouth = 3,
        StripWest = 4,
        CornerNorthWest = 5,  // L shapes: two strips meeting in a corner
        CornerNorthEast = 6,
        CornerSouthEast = 7,
        CornerSouthWest = 8,
        WholeCellTop = 9,     // whole-cell top face only, ground still drawn
    }

    // One raised feature (step, ledge, wall block) from <map>.spt, 0x28 bytes.
    public class MapCellFeature
    {
        public ushort[] FaceUv = new ushort[8];   // +0x00 index into the .spg face UV table per face
        public short[] VertexHeight = new short[9]; // +0x10 per-vertex height relative to the cell height
        public FeatureShape Shape;                // +0x22
        public byte Unknown23;                    // +0x23
        public ushort ExtentY;                    // +0x24 strip depth along the row axis (0..256)
        public ushort ExtentX;                    // +0x26 strip depth along the column axis (0..256)
    }
}
