// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;

namespace Soulbringer.World
{
    // Imported terrain: assets/levels/<dir>/terrain.json plus pages/page_NN.png (docs/formats/terrain.md,
    // "Imported form"). Written by `sbtool import terrain`, loaded by the game instead of the raw files.
    public class TerrainAsset
    {
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public string Directory;
        public string MapBaseName;
        public HedFile Hed;
        public int Width;
        public int Height;
        public MapCell[] Cells;
        public MapCellFeature[] Features;
        public FaceUv[] FaceUvs;
        public byte[] Regions;
        public List<PointRecord> Points;
        public string StartPointName;
        public List<CameraNode> CameraNodes;
        public int[] Pages;   // page ids that have a PNG

        static JsonSerializerOptions Options()
        {
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            return o;
        }

        public static TerrainAsset FromLevel(LevelTerrain t, int[] pages)
        {
            TerrainAsset a = new TerrainAsset();
            a.Directory = t.Directory;
            a.MapBaseName = t.MapBaseName;
            a.Hed = t.Hed;
            a.Width = t.Map.Width;
            a.Height = t.Map.Height;
            a.Cells = t.Map.Cells;
            a.Features = t.Features;
            a.FaceUvs = t.FaceUvs;
            a.Regions = t.Rom.Region;
            a.Points = t.Points;
            a.StartPointName = t.StartPointName;
            a.CameraNodes = t.CameraNodes;
            a.Pages = pages;
            return a;
        }

        public void Save(string path)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options()));
        }

        // Loads the imported level; null when it has not been imported (or was imported by an older format).
        public static LevelTerrain Load(string assetsDir, string levelDir)
        {
            string dir = Path.Combine(assetsDir, "levels", levelDir.ToLowerInvariant());
            string path = Path.Combine(dir, "terrain.json");
            if (!File.Exists(path))
                return null;
            TerrainAsset a = JsonSerializer.Deserialize<TerrainAsset>(File.ReadAllText(path), Options());
            if (a.Version != FormatVersion)
                return null;
            LevelTerrain t = new LevelTerrain();
            t.Directory = a.Directory;
            t.MapBaseName = a.MapBaseName;
            t.Hed = a.Hed;
            t.Map = new MapFile();
            t.Map.Width = a.Width;
            t.Map.Height = a.Height;
            t.Map.Cells = a.Cells;
            t.Features = a.Features;
            t.FaceUvs = a.FaceUvs;
            t.Rom = new RomFile();
            t.Rom.Region = a.Regions;
            t.Points = a.Points;
            t.StartPointName = a.StartPointName;
            if (a.CameraNodes != null)
                t.CameraNodes = a.CameraNodes;
            t.PageDirectory = Path.Combine(dir, "pages");
            return t;
        }

        public static string PageFileName(int page)
        {
            return "page_" + page.ToString("D2") + ".png";
        }
    }
}
