// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Map
{
    // A textured quad mapping: 4 corner UVs (16.16 texels) and a page. Same layout as a cell's first 0x24 bytes.
    public class FaceUv
    {
        public int[] U = new int[4];
        public int[] V = new int[4];
        public byte Page;
    }
}
