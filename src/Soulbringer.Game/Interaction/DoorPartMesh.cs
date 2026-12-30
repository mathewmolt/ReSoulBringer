// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Render;

namespace Soulbringer.Interaction
{
    // The posed triangles of one door part (for drawing and cursor picking) and their ground footprint box
    // (for the E key's range test). Rebuilt when the door's pose changes.
    public class DoorPartMesh
    {
        public Door Door;
        public int Part;
        public int Placement;
        public ObjectMesh Mesh;
        public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

        public void UpdateBounds()
        {
            MinX = MinY = MinZ = float.MaxValue;
            MaxX = MaxY = MaxZ = float.MinValue;
            Grow(Mesh.OneSided);
            Grow(Mesh.TwoSided);
        }

        void Grow(TerrainMesh m)
        {
            foreach (List<TerrainVertex> l in m.Triangles)
            {
                if (l == null)
                    continue;
                foreach (TerrainVertex v in l)
                {
                    if (v.Position.X < MinX) MinX = v.Position.X;
                    if (v.Position.Y < MinY) MinY = v.Position.Y;
                    if (v.Position.Z < MinZ) MinZ = v.Position.Z;
                    if (v.Position.X > MaxX) MaxX = v.Position.X;
                    if (v.Position.Y > MaxY) MaxY = v.Position.Y;
                    if (v.Position.Z > MaxZ) MaxZ = v.Position.Z;
                }
            }
        }
    }
}
