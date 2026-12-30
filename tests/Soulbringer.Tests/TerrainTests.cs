// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Map;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class TerrainTests
    {
        [GameDataFact]
        public void EveryLevelHedAndMapReads()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            int maps = 0;
            foreach (string dir in fs.ListDirectories("levels"))
            {
                foreach (string name in fs.ListFiles("levels/" + dir))
                {
                    if (!name.EndsWith(".hed", System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    string baseName = name.Substring(0, name.Length - 4);
                    if (!fs.Exists("levels/" + dir + "/" + baseName + ".map"))
                        continue;
                    HedFile hed = HedFile.Parse(fs.ReadAllText("levels/" + dir + "/" + name));
                    MapFile map = MapFile.Read(fs.ReadAllBytes("levels/" + dir + "/" + baseName + ".map"), hed);
                    Assert.Equal(hed.Width * hed.Height, map.Cells.Length);
                    maps++;
                }
            }
            Assert.True(maps >= 50, "found only " + maps + " maps");
        }

        [GameDataFact]
        public void EasternRiverBuildsAMeshAtTheDocks()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            Assert.Equal(128, level.Map.Width);
            Assert.NotNull(level.StartPoint());
            Assert.NotNull(level.Pages);
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, level.RegionAt(level.StartPoint().X, level.StartPoint().Y));
            Assert.True(mesh.GroundQuads > 10000);
            Assert.True(mesh.FeatureFaces > 0);
        }

        // Shape 9 is the top face only (UV slot 4; k_faces_shape9, map_draw_cell_feature 0x4fb4fc). The docks' ship
        // cells keep page 71 (the spell sheet's red square) in UV slot 0; drawing walls from slots 0..3 put a big
        // red shadow on the sea floor under the hull (playtest 2026-11-03).
        [GameDataFact]
        public void ShapeNineDrawsOnlyItsTop()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "shdock", null);
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, 0);
            // page 71 may remain only on zero-height walls of whole blocks (top = ground: nothing to see)
            System.Collections.Generic.List<TerrainVertex> t = mesh.Triangles[71];
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                Soulbringer.Maths.Vec3 a = t[i].Position, b = t[i + 1].Position, c = t[i + 2].Position;
                float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
                float cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
                Assert.True(cx * cx + cy * cy + cz * cz < 1e-3f, "a visible page-71 face at " + a.X + "," + a.Y + "," + a.Z);
            }
            int shape9 = 0;
            foreach (MapCell c in level.Map.Cells)
                if (c.FeatureMask != 0 && level.Features[c.FeatureIndex].Shape == FeatureShape.WholeCellTop) shape9++;
            Assert.True(shape9 > 10);
        }
    }
}
