// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Render;

namespace Soulbringer.Interaction
{
    // The triangles and bounding box of one thing the cursor can pick besides doors: a map item (Item) or a placed
    // object with a click command (Placement + Command, from rtr.dat). Built per level / when items change.
    public class WorldThingMesh
    {
        public Soulbringer.Items.Item Item;   // a map item, else null
        public int Placement = -1;            // a usable object's placement index, else -1
        public string Command;                // its command without "c_" ("r_er_knife", "x_sign01", "i_ALLISBELL")
        public int Region;                    // .rom region it is drawn in (RomFile.RegionVisible)
        public ObjectMesh Mesh;
        public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

        public void UpdateBounds()
        {
            MinX = MinY = MinZ = float.MaxValue;
            MaxX = MaxY = MaxZ = float.MinValue;
            Grow(Mesh.OneSided);
            Grow(Mesh.TwoSided);
            if (MinX > MaxX)
                MinX = MaxX = MinY = MaxY = MinZ = MaxZ = 0;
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
