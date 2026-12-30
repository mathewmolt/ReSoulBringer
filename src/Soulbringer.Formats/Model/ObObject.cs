// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // One OBJS record of an .ob file: a sub-mesh. Counts and first indices refer to the file's own lists;
    // face vertex indices are relative to FirstVertex.
    // was: the 0xc4-byte model record filled by model_load_ob_file (0x55e4e4): +0 VertexCount, +8 TriangleCount,
    // +0x10 QuadCount, +0x18 Face4Count, +0xc FirstTriangle, +0x14 FirstQuad, +0x1c FirstFace4, +4 vertex pointer.
    public class ObObject
    {
        public int VertexCount;
        public int TriangleCount;
        public int QuadCount;
        public int Face4Count;
        public int FirstTriangle;
        public int FirstQuad;
        public int FirstFace4;
        public int FirstVertex;
    }
}
