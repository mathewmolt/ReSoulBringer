// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;
using Soulbringer.Formats.IO;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The original skips a cell only when its four corners are dark (0x50cf60); a face that is black at every vertex is
    // still drawn. moon's lectern railing has such a piece, which the rebuild left out (playtest 2026-12-14).
    public class BlackFaceTests
    {
        const int Railing = 76 * 128 + 52;

        [GameDataFact]
        public void BlackRailingPieceBelongsToADrawnCell()
        {
            LevelTerrain level = LevelLoader.Load(GameFileSystem.FromEnvironment(), "moon");
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, 1);
            int black = 0;
            foreach (var list in mesh.Triangles)
            {
                if (list == null) continue;
                for (int i = 0; i + 2 < list.Count; i += 3)
                {
                    if (list[i].Cell != Railing + 1 || list[i].Occluder == 0) continue;
                    Assert.Equal(list[i].Cell, list[i + 2].Cell);
                    if (list[i].Shade == -128 && list[i + 1].Shade == -128 && list[i + 2].Shade == -128) black++;
                }
            }
            Assert.Equal(8, black);   // the whole piece: three walls and the top

            DistanceFade fade = new DistanceFade();
            fade.Update(1, 13675, 19614);
            LightGrid lights = new LightGrid(level.Map, level.Features);
            Assert.True(TerrainMeshBuilder.CellDrawn(level.Map, lights, fade, Railing));
            Assert.True(TerrainMeshBuilder.CellDrawn(level.Map, null, null, Railing));
            fade.Update(1, 13675, 19614 + fade.Outer.Current + 1024);
            Assert.False(TerrainMeshBuilder.CellDrawn(level.Map, lights, fade, Railing));
        }
    }
}
