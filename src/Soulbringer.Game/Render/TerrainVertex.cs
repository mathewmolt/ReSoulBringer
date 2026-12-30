// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Render
{
    // One terrain vertex: world position (original units), UV in 0..1 of a 256x256 page, light colour.
    // Light is a grey level where 128 = unlit texture colour (the original's modulate-2x ramp).
    public struct TerrainVertex
    {
        public Vec3 Position;
        public float U;
        public float V;
        public Color32 Light;
        public int Shade;      // the cell shade (-128..127) Light was made from; the distance fade starts from it
        public VertexLight LightFrom;   // with point lights on, the per-frame source of Shade
        public int LightVertex;         // grid vertex index (row * width + col) for VertexLight.GridVertex
        public int Cell;                // the map cell whose ground or feature this is, + 1; 0 = an object (TerrainMeshBuilder.CellDrawn)
        public int Occluder;            // NF-036 occluder id (Camera.OccluderFade.PlacementId / FeatureId); 0 = never faded
    }
}
