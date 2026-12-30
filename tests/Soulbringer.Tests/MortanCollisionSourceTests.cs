// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class MortanCollisionSourceTests
    {
        [GameDataFact]
        public void OB001RemovesBareFloorBlocksAndKeepsVisiblePews()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            CheckFloorStrip(LevelTerrain.Load(fs, "stemple", null), objects);
            CheckFloorStrip(LevelLoader.Load(fs, "stemple"), objects);
        }

        static void CheckFloorStrip(LevelTerrain level, LevelObjects objects)
        {
            CollisionWorld world = new CollisionWorld();
            byte[] hcoll = OriginalBugFixes.CollisionHcoll(level, objects);
            world.AddTerrainCells(level.Map, level.Features, hcoll, objects.Invis);
            foreach (int row in new[] { 28, 29, 30, 31, 40, 41, 42, 43 })
            {
                int index = row * level.Map.Width + 43;
                MapCell cell = level.Map.At(43, row);
                Assert.Equal(0, cell.FeatureMask);
                Assert.Equal(1024, cell.Height);
                Assert.Equal(0, cell.HideGround);
                // This stale index is not a feature: 0x58f810 tests +0x2a before looking at +0x2c.
                Assert.Equal(row <= 40 ? 182 : 182 + (row - 40) * 8, cell.FeatureIndex);
                Assert.Equal(1, objects.Hcoll[index]);
                for (int k = 0; k < 4; k++) Assert.Equal(0, objects.Invis[index * 4 + k]);
                int ey, ex;
                byte shape = TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll,
                    objects.Invis, 43, row, out ey, out ex);
                Assert.Equal(0, shape);
                int[] rect = Assert.Single(TerrainCollision.CellRects(43, row, shape, ey, ex));
                Assert.Equal(new[] { 11008, row * 256, 11263, row * 256 + 255 }, rect);
                // Raw evidence stays intact. OB-001 removes only the runtime body.
                // Original 0x58f810 -> ai:0x10003cc0 maps shape 0 to type 9;
                // ai:0x100313d0 creates this whole-cell body, independent of feature height.
                Assert.Equal(0, hcoll[index]);
                Assert.False(world.Overlaps(11136, row * 256 + 128, 16));
            }

            // The actual floor gap between that authored strip and the first drawn pew stays open.
            // Check actual body intersections, including neighbouring cells, rather than just CellShapeAt.
            for (int y = 7184; y <= 8176; y += 16)
            for (int x = 11280; x <= 11376; x += 16)
                Assert.False(world.Overlaps(x, y, 8), "Unexpected body in the floor gap beside the pews");
            float moveX = 11328, moveY = 7200;
            world.MoveAndSlide(ref moveX, ref moveY, 16, 0, 960);
            Assert.Equal(11328, moveX);
            Assert.Equal(8160, moveY);

            foreach (int row in new[] { 28, 29, 30, 31, 40, 41, 42, 43 })
            {
                MapCell cell = level.Map.At(44, row);
                MapCellFeature pew = level.Features[cell.FeatureIndex];
                Assert.NotEqual(0, cell.FeatureMask & 0x10);
                Assert.Equal(FeatureShape.StripEast, pew.Shape);
                Assert.Equal(128, pew.ExtentX);
                Assert.True(world.Overlaps(11456, row * 256 + 128, 16));
            }
        }

        [GameDataFact]
        public void WallAndRightPewOutlinesUseOriginalPrimaryRectangles()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "stemple", null);
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            // Far-left wall's long red edges descend from row 26 to the lower row 27.
            for (int col = 43; col <= 51; col++)
            {
                MapCell cell = level.Map.At(col, 26);
                Assert.Equal(0, cell.FeatureMask);
                Assert.Equal(1744, cell.Height);
                Assert.Equal(1, objects.Hcoll[26 * level.Map.Width + col]);
                AssertRect(level, objects, col, 26, 0,
                    new[] { col * 256, 6656, col * 256 + 255, 6911 });
            }
            // The right pew group: .spt records 184/186/188, 192/194/196, 200/202/204.
            for (int row = 40; row <= 42; row++)
            for (int col = 46; col <= 50; col += 2)
            {
                MapCell cell = level.Map.At(col, row);
                Assert.Equal(184 + (row - 40) * 8 + col - 46, cell.FeatureIndex);
                MapCellFeature feature = level.Features[cell.FeatureIndex];
                Assert.Equal(80, feature.VertexHeight[0]);
                Assert.Equal(128, feature.ExtentY);
                Assert.Equal(128, feature.ExtentX);
                Assert.Equal(0, objects.Hcoll[row * level.Map.Width + col]);
                AssertRect(level, objects, col, row, 2,
                    new[] { col * 256 + 128, row * 256, col * 256 + 255, row * 256 + 255 });
            }
        }

        static void AssertRect(LevelTerrain level, LevelObjects objects, int col, int row,
            byte expectedShape, int[] expectedBounds)
        {
            int ey, ex;
            byte shape = TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll,
                objects.Invis, col, row, out ey, out ex);
            Assert.Equal(expectedShape, shape);
            Assert.Equal(expectedBounds, Assert.Single(TerrainCollision.CellRects(col, row, shape, ey, ex)));
        }
    }
}
