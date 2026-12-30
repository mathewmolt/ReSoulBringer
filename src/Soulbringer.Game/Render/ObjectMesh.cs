// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Render
{
    // Triangles of the placed models of a level, per texture page, split by the original's culling rule:
    // faces with flag bits 0 or 1 are drawn from both sides, the others only when front facing.
    public class ObjectMesh
    {
        public TerrainMesh OneSided = new TerrainMesh();
        public TerrainMesh TwoSided = new TerrainMesh();
        public int Placed;      // placements drawn in this region
        public int Skipped;     // placements in another region
        public int Missing;     // placements whose model file was not found
    }
}
