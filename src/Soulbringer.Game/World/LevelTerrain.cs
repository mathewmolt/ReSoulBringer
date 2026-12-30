// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;

namespace Soulbringer.World
{
    // Everything terrain rendering needs from one level directory.
    // was: map_load_level_files (0x4c2a00) (terrain parts only)
    public class LevelTerrain
    {
        public string Directory;     // e.g. "eriv"
        public string MapBaseName;   // e.g. "EAST"
        public HedFile Hed;
        public MapFile Map;
        public MapCellFeature[] Features;
        public FaceUv[] FaceUvs;
        public RomFile Rom;
        public PagePack Pages;         // raw form (null when loaded from imported assets)
        public Palette Palette;
        public string PageDirectory;   // imported form: folder of page_NN.png
        public List<PointRecord> Points = new List<PointRecord>();   // tele.dat, spos.dat, hexstone.dat
        public string StartPointName;
        public List<CameraNode> CameraNodes = new List<CameraNode>();   // cam.dat

        // Loads the level; mapFile may be null to take the first .hed found in the directory.
        public static LevelTerrain Load(GameFileSystem fs, string levelDir, string mapFile)
        {
            LevelTerrain t = new LevelTerrain();
            t.Directory = levelDir;
            string dir = "levels/" + levelDir + "/";

            MapsDatEntry entry = null;
            if (fs.Exists("data/maps.dat"))
                entry = MapsDat.FindByDirectory(MapsDat.Parse(fs.ReadAllText("data/maps.dat")), levelDir);
            if (mapFile == null && entry != null)
                mapFile = entry.MapFile;
            if (entry != null)
                t.StartPointName = entry.StartPoint;

            string baseName = mapFile == null ? FindHed(fs, dir) : StripExtension(mapFile);
            if (baseName == null)
                throw new Exception("no .hed in " + dir);
            t.MapBaseName = baseName;

            t.Hed = HedFile.Parse(fs.ReadAllText(dir + baseName + ".hed"));
            t.Map = MapFile.Read(fs.ReadAllBytes(dir + baseName + ".map"), t.Hed);
            t.Features = fs.Exists(dir + baseName + ".spt") ? FeatureFile.ReadFeatures(fs.ReadAllBytes(dir + baseName + ".spt")) : new MapCellFeature[0];
            t.FaceUvs = fs.Exists(dir + baseName + ".spg") ? FeatureFile.ReadFaceUvs(fs.ReadAllBytes(dir + baseName + ".spg")) : new FaceUv[0];
            t.Rom = fs.Exists(dir + baseName + ".rom") ? RomFile.Read(fs.ReadAllBytes(dir + baseName + ".rom")) : new RomFile();

            t.Palette = Palette.Read(fs.ReadAllBytes("data/rpg.pal"));
            if (fs.Exists(dir + "b16s.b16"))
                t.Pages = PagePack.Read(fs.ReadAllBytes(dir + "b16s.b16"), true);
            else if (fs.Exists(dir + "bins.bin"))
                t.Pages = PagePack.Read(fs.ReadAllBytes(dir + "bins.bin"), false);

            string[] pointFiles = { "tele.dat", "spos.dat", "hexstone.dat" };
            foreach (string f in pointFiles)
            {
                if (fs.Exists(dir + f))
                    t.Points.AddRange(PointRecord.Parse(fs.ReadAllText(dir + f)));
            }
            if (fs.Exists(dir + "cam.dat"))
                t.CameraNodes = CameraNode.Parse(fs.ReadAllText(dir + "cam.dat"));
            return t;
        }

        public PointRecord StartPoint()
        {
            if (StartPointName == null)
                return null;
            return PointRecord.Find(Points, StartPointName);
        }

        public byte RegionAt(int x, int y)
        {
            int col = x / MapFile.UnitsPerCell;
            int row = y / MapFile.UnitsPerCell;
            if (Rom == null || col < 0 || row < 0 || col >= Map.Width || row >= Map.Height)
                return 0;
            return Rom.Region[row * Map.Width + col];
        }

        static string FindHed(GameFileSystem fs, string dir)
        {
            foreach (string name in fs.ListFiles(dir))
            {
                if (name.EndsWith(".hed", StringComparison.OrdinalIgnoreCase))
                    return StripExtension(name);
            }
            return null;
        }

        static string StripExtension(string name)
        {
            int dot = name.LastIndexOf('.');
            return dot < 0 ? name : name.Substring(0, dot);
        }
    }
}
