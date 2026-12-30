// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Physics;
using Xunit;

namespace Soulbringer.Tests
{
    public class CollisionSnapshotTests
    {
        [Fact]
        public void GeometryBoundsAndExtraWorldsInvalidateNavigationQueries()
        {
            CollisionWorld world = new CollisionWorld();
            CollisionSnapshot snapshot = new CollisionSnapshot(world);
            Assert.True(snapshot.Matches(world));
            Assert.False(snapshot.Matches(new CollisionWorld()));
            world.MaxX = 1000;
            Assert.False(snapshot.Matches(world));
            snapshot = new CollisionSnapshot(world);
            world.AddPolygon(new float[] { 0, 0, 10, 0, 10, 10, 0, 10 });
            Assert.False(snapshot.Matches(world));
            snapshot = new CollisionSnapshot(world);
            world.Extra = new CollisionWorld();
            Assert.False(snapshot.Matches(world));
            snapshot = new CollisionSnapshot(world);
            world.Extra.Extra = new CollisionWorld();
            Assert.False(snapshot.Matches(world));
            snapshot = new CollisionSnapshot(world);
            world.Extra.Extra.AddCircle(100, 100, 10);
            Assert.False(snapshot.Matches(world));
            Assert.True(new CollisionSnapshot(world).Matches(world));
            Assert.True(new CollisionSnapshot(null).Matches(null));
            Assert.False(new CollisionSnapshot(null).Matches(world));
        }
    }
}
