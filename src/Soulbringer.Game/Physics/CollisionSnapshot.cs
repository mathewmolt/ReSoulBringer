// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Physics
{
    // A navigation query depends on the static world and its current door/cart chain.
    // Capture only after a query; comparison does not allocate.
    public class CollisionSnapshot
    {
        CollisionWorld world;
        int revision, polygons, circles;
        float minX, minY, maxX, maxY;
        CollisionSnapshot extra;

        public CollisionSnapshot(CollisionWorld world)
        {
            this.world = world;
            if (world == null) return;
            revision = world.GeometryRevision;
            polygons = world.Polygons.Count;
            circles = world.Circles.Count;
            minX = world.MinX; minY = world.MinY;
            maxX = world.MaxX; maxY = world.MaxY;
            extra = new CollisionSnapshot(world.Extra);
        }

        public bool Matches(CollisionWorld current)
        {
            if (current != world) return false;
            if (current == null) return true;
            return revision == current.GeometryRevision && polygons == current.Polygons.Count && circles == current.Circles.Count
                && minX == current.MinX && minY == current.MinY && maxX == current.MaxX && maxY == current.MaxY
                && extra.Matches(current.Extra);
        }
    }
}
