// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.World
{
    // The game's terrain height function over a loaded level (features included).
    public class LevelGround : IGroundHeight
    {
        LevelTerrain level;

        public LevelGround(LevelTerrain level)
        {
            this.level = level;
        }

        public float GroundHeight(float x, float y)
        {
            return TerrainHeight.HeightAt(level.Map, level.Features, x, y);
        }
    }
}
