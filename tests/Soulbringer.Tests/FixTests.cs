// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Hero speed settings, region-border walls, UV inset and water (terrain.md, water.md, movement.md A5).
    public class FixTests
    {
        [Fact]
        public void GameClockIsOneAndAHalf()
        {
            Assert.Equal(1.5f, PlaySession.GameTimeScale);
        }

        [Fact]
        public void AlwaysRunAndMultiplier()
        {
            PlayerMover m = new PlayerMover();
            m.Params.AlwaysRun = true;
            m.Params.SpeedMultiplier = 2.0f;
            m.Params.AccelTime = 0.0001f;
            MoveInput input = new MoveInput();
            input.Forward = 1;
            float wx, wy;
            PlayerMover.WishDirection(input, 0, out wx, out wy);
            m.Heading = PlayerMover.HeadingOf(wx, wy);
            m.Tick(1.0f / 60, input, 0, null, null);
            Assert.True(m.Running);
            Assert.Equal(552.6f * 2.0f, m.Speed, 1);
            input.Run = true;   // Shift with always-run walks
            m.Tick(1.0f / 60, input, 0, null, null);
            Assert.False(m.Running);
        }

        [Fact]
        public void UvInsetHalfTexel()
        {
            int[] r = TerrainMeshBuilder.Inset(new int[] { 0, 0x400000, 0x400000, 0 });
            Assert.Equal(new int[] { 0x8000, 0x3f8000, 0x3f8000, 0x8000 }, r);
        }

        [GameDataFact]
        public void HutWallsShowFromOutdoors()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            int cell = 12 * level.Map.Width + 60;      // Allis's hut, west wall north of the door, region 1
            Assert.Equal(1, level.Rom.Region[cell]);
            MapCellFeature f = level.Features[level.Map.Cells[cell].FeatureIndex];
            Assert.Equal(8, TerrainMeshBuilder.BorderFaces(level, cell, f.Shape) & 8);
            TerrainMesh outdoors = TerrainMeshBuilder.Build(level, 0);
            Assert.True(outdoors.FeatureFaces > 400);
        }

        [GameDataFact]
        public void EasternRiverWater()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            LevelObjects objects = LevelObjects.Load(fs, "eriv", null);
            WaterSurface w = WaterSurface.Load(fs, level, objects.Areas);
            Assert.NotNull(w);
            Assert.Single(w.Liquids);
            Assert.Equal(80f, w.Liquids[0].Level);
            Assert.Equal(20f, w.Liquids[0].Amp);
            Assert.Equal(6625, w.MarkedCells);
            w.Update(1.0f);                            // 33.3 units of 30 ms: 16.7 tile frames, wraps to 0
            Assert.Equal(0, w.TileFrame());
        }
    }
}
