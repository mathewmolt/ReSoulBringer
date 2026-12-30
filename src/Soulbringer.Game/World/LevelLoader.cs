// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;

namespace Soulbringer.World
{
    // Where the game gets a level from: imported assets first (docs/asset-pipeline.md), else the raw install.
    public static class LevelLoader
    {
        public const string AssetsDirVariable = "SB_ASSETS_DIR";

        public static string AssetsDir()
        {
            string d = Environment.GetEnvironmentVariable(AssetsDirVariable);
            if (!string.IsNullOrEmpty(d))
                return d;
            return Directory.Exists(Path.Combine("assets", "levels")) ? "assets" : PlayerAssetsDir();
        }

        // Where the game's first start puts the converted files: with the saves and options.
        public static string PlayerAssetsDir()
        {
            return PlayerFolder.File("assets");
        }

        public static LevelTerrain Load(GameFileSystem fs, string levelDir)
        {
            LevelTerrain t = TerrainAsset.Load(AssetsDir(), levelDir);
            if (t != null)
                return t;
            if (fs == null)
                throw new Exception("level " + levelDir + " is not imported and SB_GAME_DIR is not set");
            return LevelTerrain.Load(fs, levelDir, null);
        }
    }
}
