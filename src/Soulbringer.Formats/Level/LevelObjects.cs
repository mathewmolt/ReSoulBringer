// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text.Json;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Level
{
    // Every object table of one level directory, read from the raw install (docs/formats/level-objects.md).
    // Missing files give empty tables, as in the game (rtr.dat only prints a warning; hcoll.dat/invis.dat are zeroed).
    // Exported by `sbtool import objects` to assets/levels/<dir>/objects.json.
    // was: map_load_level_files (0x4c2a00), level_finish_load_and_init (0x58f810)
    public class LevelObjects
    {
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public string Directory;
        public string MapBaseName;
        public int Width;
        public int Height;
        public List<string> Models = new List<string>();
        public List<ObjectPlacement> Placements = new List<ObjectPlacement>();
        public List<RtrRecord> Rtr = new List<RtrRecord>();
        public List<PointRecord> Tele = new List<PointRecord>();
        public List<PointRecord> Spos = new List<PointRecord>();
        public List<PointRecord> Hexstone = new List<PointRecord>();
        public List<AreaRecord> Areas = new List<AreaRecord>();
        public List<CamNode> Cams = new List<CamNode>();
        public List<DoorRecord> Doors = new List<DoorRecord>();
        public byte[] Hcoll;     // 1 byte per cell (nonzero = hand-flagged cell), 64 KB as shipped
        public byte[] Invis;     // 4 bytes per cell: enabled, shape, extent a, extent b (null when the file is missing)
        public byte[] Gmats;     // 2 bytes per cell; never read by the game (null when missing)

        // mapBase: the map's base file name (east for east.map); null = look it up in data/maps.dat.
        public static LevelObjects Load(IFileSystem fs, string levelDir, string mapBase)
        {
            LevelObjects o = new LevelObjects();
            o.Directory = levelDir;
            string dir = "levels/" + levelDir + "/";
            if (mapBase == null)
            {
                MapsDatEntry e = MapsDat.FindByDirectory(MapsDat.Parse(fs.ReadAllText("data/maps.dat")), levelDir);
                if (e != null)
                    mapBase = StripExtension(e.MapFile);
            }
            o.MapBaseName = mapBase;
            if (mapBase != null && fs.Exists(dir + mapBase + ".hed"))
            {
                Soulbringer.Formats.Map.HedFile hed = Soulbringer.Formats.Map.HedFile.Parse(fs.ReadAllText(dir + mapBase + ".hed"));
                o.Width = hed.Width;
                o.Height = hed.Height;
            }
            if (mapBase != null && fs.Exists(dir + mapBase + ".dat"))
            {
                ObjectsDat d = ObjectsDat.Parse(fs.ReadAllText(dir + mapBase + ".dat"), dir + mapBase + ".dat");
                o.Models = d.Models;
                o.Placements = d.Placements;
            }
            if (fs.Exists(dir + "rtr.dat"))
                o.Rtr = RtrRecord.Parse(fs.ReadAllText(dir + "rtr.dat"));
            if (fs.Exists(dir + "tele.dat"))
                o.Tele = PointRecord.Parse(fs.ReadAllText(dir + "tele.dat"));
            if (fs.Exists(dir + "spos.dat"))
                o.Spos = PointRecord.Parse(fs.ReadAllText(dir + "spos.dat"));
            if (fs.Exists(dir + "hexstone.dat"))
                o.Hexstone = PointRecord.Parse(fs.ReadAllText(dir + "hexstone.dat"));
            if (fs.Exists(dir + "areas.dat"))
                o.Areas = AreaRecord.ReadAll(fs.ReadAllBytes(dir + "areas.dat"));
            if (fs.Exists(dir + "cam.dat"))
                o.Cams = CamNode.Parse(fs.ReadAllText(dir + "cam.dat"));
            if (fs.Exists(dir + "doors.dat"))
                o.Doors = DoorRecord.Parse(fs.ReadAllText(dir + "doors.dat"), dir + "doors.dat");
            if (fs.Exists(dir + "hcoll.dat"))
                o.Hcoll = fs.ReadAllBytes(dir + "hcoll.dat");
            if (fs.Exists(dir + "invis.dat"))
                o.Invis = fs.ReadAllBytes(dir + "invis.dat");
            if (fs.Exists(dir + "gmats.dat"))
                o.Gmats = fs.ReadAllBytes(dir + "gmats.dat");
            return o;
        }

        public string ModelName(int index)
        {
            string n = Models[index];
            int dot = n.IndexOf('.');
            return dot < 0 ? n : n.Substring(0, dot);
        }

        // The tele/spos/hexstone record with this name (case-insensitive), or null.
        public PointRecord FindPoint(string name)
        {
            PointRecord r = PointRecord.Find(Tele, name);
            if (r == null)
                r = PointRecord.Find(Spos, name);
            if (r == null)
                r = PointRecord.Find(Hexstone, name);
            return r;
        }

        static JsonSerializerOptions Options()
        {
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            o.WriteIndented = true;
            return o;
        }

        public string ToJson()
        {
            return JsonSerializer.Serialize(this, Options());
        }

        // Null when the JSON is of another format version.
        public static LevelObjects FromJson(string json)
        {
            LevelObjects o = JsonSerializer.Deserialize<LevelObjects>(json, Options());
            return o != null && o.Version == FormatVersion ? o : null;
        }

        static string StripExtension(string name)
        {
            int dot = name.LastIndexOf('.');
            return dot < 0 ? name : name.Substring(0, dot);
        }
    }
}
