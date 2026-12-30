// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Render
{
    // Engine-agnostic terrain geometry: a triangle list per texture page.
    public class TerrainMesh
    {
        public const int PageCount = 128;

        public List<TerrainVertex>[] Triangles = new List<TerrainVertex>[PageCount];
        // NF-036: the ground quad under each whole-cell block (the original drops it), per page, tagged with the block's
        // occluder id. Never part of the normal image: the renderer draws an underlay only while its block is faded,
        // so a faded house wall shows the floor rather than the empty, black inside.
        public List<TerrainVertex>[] Underlay = new List<TerrainVertex>[PageCount];
        public int GroundQuads;
        public int FeatureFaces;

        public TerrainMesh()
        {
            for (int i = 0; i < PageCount; i++)
            {
                Triangles[i] = new List<TerrainVertex>();
                Underlay[i] = new List<TerrainVertex>();
            }
        }

        public int TriangleCount()
        {
            int n = 0;
            for (int i = 0; i < PageCount; i++)
                n += Triangles[i].Count / 3;
            return n;
        }
    }
}
