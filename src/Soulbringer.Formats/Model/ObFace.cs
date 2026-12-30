// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // A textured triangle (POLY3) or quad (POLY4 / FACE4) of an .ob model.
    // Corners is 3 or 4. Texels are positions inside the 256x256 texture page, not normalised.
    // was: 0x28-byte triangle and 0x34-byte quad records of model_load_ob_file (0x55e4e4).
    public class ObFace
    {
        public int Corners;
        public int[] Index = new int[4];   // vertex index relative to the owning object's first vertex
        public int[] U = new int[4];       // texel u per corner
        public int[] V = new int[4];       // texel v per corner
        public byte Page;                  // texture page id (tri +0x24 / quad +0x30; histogram in model_build_texture_usage_table 0x55f414)
        public byte Flags;                 // second byte (tri +0x25 / quad +0x31); meaning unknown
        public int Extra;                  // FACE4 only: the third index-like value stored at quad +8; 0 for other faces
    }
}
