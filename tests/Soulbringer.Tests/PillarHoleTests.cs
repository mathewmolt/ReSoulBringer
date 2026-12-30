// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-024 (docs/original-bug-fixes.md): stemple's wall cell (52,32), the end wall beside a pillar, is flagged in
    // hcoll.dat, which makes a cell with a drawn feature open: the hero walks into the wall.
    public class PillarHoleTests
    {
        const int CellX = 52, CellY = 32;        // x 13312..13567, y 8192..8447
        const int Feature = 334;
        const float FloorX = 13184, MidY = 8320;

        static PlaySession Start(bool original)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "stemple");
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            PlaySession s = PlaySession.Start(fs, level, objects);
            s.OriginalPillarHole = original;
            s.EnterLevel(level, objects, null);
            return s;
        }

        static void WalkEast(PlaySession s, float y)
        {
            s.Hero.X = FloorX;
            s.Hero.Y = y;
            for (int i = 0; i < 60; i++)
                s.Hero.MoveBy(16, 0, s.Collision, s.Ground);
        }

        [GameDataFact]
        public void OB024ChangesOneRuntimeByteAndOnlyForTheShippedWall()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "stemple");
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            int index = CellY * level.Map.Width + CellX;
            Assert.Equal(0x2034, index);
            Assert.Equal(1, objects.Hcoll[index]);
            Assert.NotEqual(0, level.Map.Cells[index].FeatureMask);
            Assert.Equal(Feature, level.Map.Cells[index].FeatureIndex);
            byte[] on = OriginalBugFixes.CollisionHcoll(level, objects);
            byte[] off = OriginalBugFixes.CollisionHcoll(level, objects, false, true);
            for (int i = 0; i < on.Length; i++)
                Assert.Equal(i == index ? 1 : 0, off[i] - on[i]);
            Assert.Equal(1, objects.Hcoll[index]);   // the loaded asset stays as shipped
            // a replacement map with another feature, or a bare floor, keeps its own collision
            level.Map.Cells[index].FeatureIndex = Feature + 1;
            Assert.Equal(1, OriginalBugFixes.CollisionHcoll(level, objects)[index]);
            level.Map.Cells[index].FeatureIndex = Feature;
            level.Map.Cells[index].FeatureMask = 0;
            Assert.Equal(1, OriginalBugFixes.CollisionHcoll(level, objects)[index]);
        }

        [GameDataFact]
        public void OB024WallStopsTheHero()
        {
            PlaySession s = Start(false);
            foreach (float y in new[] { 8230f, MidY, 8410f })
            {
                WalkEast(s, y);
                Assert.InRange(s.Hero.X, FloorX, CellX * 256 - s.Hero.Params.Radius + 1);
            }
            PlaySession original = Start(true);
            Assert.Equal(TerrainCollision.Open, original.Collision.CellShapeAt(13440, MidY));
            WalkEast(original, MidY);
            Assert.True(original.Hero.X > CellX * 256 + 128, "x " + original.Hero.X);
        }

        // The playtest position (2026-12-12) inside the wall: a load there ends on the floor west of it.
        [GameDataFact]
        public void OB024HeroPlacedInTheWallGoesToTheFloorBesideIt()
        {
            PlaySession s = Start(false);
            foreach (float x in new[] { 13400f, 13500f })
            {
                s.Teleport(x, 8337, 0);
                Assert.Equal(FloorX, s.Hero.X);
                Assert.Equal(8337, s.Hero.Y);
                Assert.Equal(1024, s.Hero.Z);
            }
            s.Teleport(13150, 8337, 0);
            Assert.Equal(13150, s.Hero.X);
            PlaySession original = Start(true);
            original.Teleport(13400, 8337, 0);
            Assert.True(original.Hero.X > CellX * 256);
        }
    }
}
