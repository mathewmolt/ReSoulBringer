// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class MortanBenchVisibilityTests
    {
        [GameDataFact]
        public void AltarBenchRowsHaveVisibleTopsAndMatchingCollisionInMortansRegion()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            // Exercise both the original files and the imported terrain used by play/shot.
            CheckBenches(LevelTerrain.Load(fs, "stemple", null), LevelObjects.Load(fs, "stemple", null));
            CheckBenches(LevelLoader.Load(fs, "stemple"), LevelObjects.Load(fs, "stemple", null));
        }

        static void CheckBenches(LevelTerrain level, LevelObjects objects)
        {
            // BISHOP pBISH_UPPER and the hero in local Post Mortan save 46 are in region 1.
            // NEAR_MORTAN is further east, (14848,8704)..(15872,9728), also region 1.
            byte region = level.RegionAt(10117, 9180);
            Assert.Equal(1, region);
            Assert.Equal(region, level.RegionAt(10173, 9029));
            Assert.Equal(region, level.RegionAt(14848, 8704));
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, region);
            int cells = 0;
            for (int row = 28; row <= 43; row++)
            {
                if (row > 31 && row < 40) continue;
                for (int col = 44; col <= 51; col++)
                {
                    MapCell cell = level.Map.At(col, row);
                    MapCellFeature feature = level.Features[cell.FeatureIndex];
                    Assert.Equal(region, level.RegionAt(col * 256, row * 256));
                    Assert.NotEqual(0, cell.FeatureMask & 0x10);
                    Assert.Equal(col % 2 == 0 ? FeatureShape.StripEast : FeatureShape.StripWest, feature.Shape);
                    int ey, ex;
                    byte shape = TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll, objects.Invis,
                        col, row, out ey, out ex);
                    bool handOpened = objects.Hcoll[row * level.Map.Width + col] != 0;
                    Assert.Equal(handOpened ? TerrainCollision.Open : (byte)feature.Shape, shape);
                    // Some narrow back strips are explicitly opened by hcoll. Their geometry still draws.
                    int[] bounds = Assert.Single(TerrainCollision.CellRects(col, row, (byte)feature.Shape,
                        feature.ExtentY, feature.ExtentX));
                    int top = cell.Height + feature.VertexHeight[0];
                    int triangles = 0;
                    foreach (var page in mesh.Triangles)
                    for (int i = 0; i < page.Count; i += 3)
                    {
                        bool inside = true;
                        for (int k = 0; k < 3; k++)
                        {
                            var p = page[i + k].Position;
                            if (p.Z != top || p.X < bounds[0] || p.X > bounds[2] + 1
                                || p.Y < bounds[1] || p.Y > bounds[3] + 1) inside = false;
                        }
                        if (inside) triangles++;
                    }
                    // Actual emitted triangles, not only a region predicate. Both triangles cover the
                    // blocking strip: original 0x4fb4fc face 0x10, collision 0x58f810 -> ai:0x10031750.
                    Assert.Equal(2, triangles);
                    cells++;
                }
            }
            Assert.Equal(64, cells);
        }
    }
}
