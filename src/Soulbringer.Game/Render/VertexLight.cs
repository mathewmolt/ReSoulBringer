// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Render
{
    // Where a vertex takes its light from each frame when point lights are on (docs/mechanics/lighting.md).
    public enum VertexLight
    {
        Fixed = 0,         // TerrainVertex.Shade as built
        GridVertex = 1,    // the light grid vertex TerrainVertex.LightVertex (terrain corners, feature faces)
        Sampled = 2,       // the grid sampled at the vertex position (placed objects, map_sample_vertex_light_interp)
    }
}
