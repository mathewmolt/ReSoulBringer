// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // sbtool commands for the level object tables (docs/formats/level-objects.md).
    //   sbtool validate objects
    //   sbtool import objects [level ...]    -> assets/levels/<dir>/objects.json
    //   sbtool dump level <dir> [--atlas atlas.json]
    public static class LevelObjectTool
    {
        static List<MapsDatEntry> Entries(IFileSystem fs)
        {
            List<MapsDatEntry> list = new List<MapsDatEntry>();
            foreach (MapsDatEntry e in MapsDat.Parse(fs.ReadAllText("data/maps.dat")))
            {
                if (fs.ResolveDirectory("levels/" + e.Directory) == null)
                    continue;
                bool seen = false;
                foreach (MapsDatEntry o in list)
                {
                    if (string.Equals(o.Directory, e.Directory, StringComparison.OrdinalIgnoreCase))
                        seen = true;
                }
                if (!seen)
                    list.Add(e);
            }
            return list;
        }

        public static int Import(IFileSystem fs, string[] args)
        {
            int failures = 0;
            int written = 0;
            foreach (MapsDatEntry e in Entries(fs))
            {
                if (args.Length > 2 && Array.FindIndex(args, 2, a => string.Equals(a, e.Directory, StringComparison.OrdinalIgnoreCase)) < 0)
                    continue;
                try
                {
                    LevelObjects o = LevelObjects.Load(fs, e.Directory, null);
                    string outDir = Path.Combine(LevelLoader.AssetsDir(), "levels", e.Directory.ToLowerInvariant());
                    Directory.CreateDirectory(outDir);
                    File.WriteAllText(Path.Combine(outDir, "objects.json"), o.ToJson());
                    written++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("{0,-10} FAILED: {1}", e.Directory, ex.Message);
                    failures++;
                }
            }
            Console.WriteLine("objects.json written {0}, failures {1} -> {2}", written, failures, Path.Combine(LevelLoader.AssetsDir(), "levels"));
            return failures == 0 ? 0 : 1;
        }

        static bool ModelExists(IFileSystem fs, string levelDir, string file)
        {
            return fs.Exists("levels/" + levelDir + "/" + file);
        }

        // Parses every level and cross-checks the tables against each other and the install.
        public static int Validate(IFileSystem fs)
        {
            int levels = 0, failures = 0;
            long placements = 0, doors = 0, doorParts = 0, rtr = 0, areas = 0, cams = 0, teles = 0, spos = 0, hexes = 0;
            int unresolvedDoor = 0, unresolvedRtr = 0, missingModel = 0, badIndex = 0, badSize = 0;
            foreach (MapsDatEntry e in Entries(fs))
            {
                LevelObjects o;
                try
                {
                    o = LevelObjects.Load(fs, e.Directory, null);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("{0,-10} FAILED: {1}", e.Directory, ex.Message);
                    failures++;
                    continue;
                }
                levels++;
                int problems = 0;
                string dir = e.Directory;
                foreach (ObjectPlacement p in o.Placements)
                {
                    if (p.ModelIndex < 0 || p.ModelIndex >= o.Models.Count)
                    {
                        badIndex++;
                        problems++;
                    }
                }
                for (int i = 0; i < o.Models.Count; i++)
                {
                    if (!ModelExists(fs, dir, o.Models[i]))
                    {
                        missingModel++;
                        problems++;
                        Console.WriteLine("{0,-10} model {1} not in the level directory", dir, o.Models[i]);
                    }
                }
                foreach (RtrRecord r in o.Rtr)
                {
                    if (FindPlacement(o, r.X, r.Y, r.Model) < 0)
                    {
                        unresolvedRtr++;
                        problems++;
                    }
                }
                foreach (DoorRecord d in o.Doors)
                {
                    if (!string.Equals(d.Level, dir, StringComparison.OrdinalIgnoreCase))
                        continue;
                    foreach (DoorPart p in d.Parts)
                    {
                        doorParts++;
                        if (FindDoorPlacement(o, p) < 0)
                        {
                            unresolvedDoor++;
                            problems++;
                        }
                    }
                }
                if (o.Hcoll != null && o.Hcoll.Length != 0x10000)
                    badSize++;
                if (o.Invis != null && o.Invis.Length != o.Width * o.Height * 4)
                    badSize++;
                // gmats.dat is never read by the game and its size does not follow the map (3 shipped copies differ), so it is not checked.
                placements += o.Placements.Count;
                doors += o.Doors.Count;
                rtr += o.Rtr.Count;
                areas += o.Areas.Count;
                cams += o.Cams.Count;
                teles += o.Tele.Count;
                spos += o.Spos.Count;
                hexes += o.Hexstone.Count;
                if (problems != 0)
                    failures++;
            }
            Console.WriteLine("levels {0}, placements {1}, rtr {2}, doors {3} (parts of own level {4}), areas {5}, cams {6}, tele {7}, spos {8}, hexstone {9}",
                levels, placements, rtr, doors, doorParts, areas, cams, teles, spos, hexes);
            Console.WriteLine("bad model index {0}, missing model file {1}, rtr without placement {2}, door part without placement {3}, hcoll/invis of wrong size {4}, failing levels {5}",
                badIndex, missingModel, unresolvedRtr, unresolvedDoor, badSize, failures);
            return failures == 0 ? 0 : 1;
        }

        // Index of the placement at (x, y) with this model name (the rtr.dat key), or -1.
        public static int FindPlacement(LevelObjects o, int x, int y, string model)
        {
            for (int i = 0; i < o.Placements.Count; i++)
            {
                ObjectPlacement p = o.Placements[i];
                if (p.X == x && p.Y == y && string.Equals(o.ModelName(p.ModelIndex), model, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        // The game finds a door part's object by its pose A position: x, height, y equal the placement's.
        // was: door_relink_transforms_for_level (0x48d2d0) (searches from the last placement down)
        public static int FindDoorPlacement(LevelObjects o, DoorPart part)
        {
            for (int i = o.Placements.Count - 1; i >= 0; i--)
            {
                ObjectPlacement p = o.Placements[i];
                if (p.X == part.PoseA[0] && p.Height == part.PoseA[1] && p.Y == part.PoseA[2])
                    return i;
            }
            return -1;
        }

        public static int DumpLevel(IFileSystem fs, string[] args)
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine("usage: sbtool dump level <dir> [--atlas atlas.json]");
                return 2;
            }
            string dir = args[2];
            string atlas = null;
            for (int i = 3; i < args.Length; i++)
            {
                if (args[i] == "--atlas" && i + 1 < args.Length)
                    atlas = args[++i];
            }
            LevelObjects o = LevelObjects.Load(fs, dir, null);
            MapsDatEntry entry = MapsDat.FindByDirectory(MapsDat.Parse(fs.ReadAllText("data/maps.dat")), dir);
            Console.WriteLine("level {0} ({1}) map {2}, {3}x{4} cells, start point {5}",
                dir, entry == null ? "?" : entry.Code, o.MapBaseName, o.Width, o.Height, entry == null ? "-" : entry.StartPoint);

            Console.WriteLine("\nmodels {0}, placements {1}", o.Models.Count, o.Placements.Count);
            int[] perModel = new int[o.Models.Count];
            foreach (ObjectPlacement p in o.Placements)
            {
                if (p.ModelIndex >= 0 && p.ModelIndex < perModel.Length)
                    perModel[p.ModelIndex]++;
            }
            for (int i = 0; i < o.Models.Count; i++)
                Console.WriteLine("  {0,3} {1,-14} x{2}", i, o.Models[i], perModel[i]);
            Console.WriteLine("  placements by region:");
            SortedDictionary<int, int> byRegion = new SortedDictionary<int, int>();
            foreach (ObjectPlacement p in o.Placements)
            {
                int n;
                byRegion.TryGetValue(p.Region, out n);
                byRegion[p.Region] = n + 1;
            }
            foreach (KeyValuePair<int, int> kv in byRegion)
                Console.WriteLine("    region {0}: {1}", kv.Key, kv.Value);

            Console.WriteLine("\nteleports (tele.dat): name  x,y  angle  size  message");
            foreach (PointRecord r in o.Tele)
                Console.WriteLine("  {0,-20} {1,6},{2,-6} {3,6:F3} {4}x{5}  {6}", r.Name, r.X, r.Y, r.Angle, r.W, r.H, r.Message);
            Console.WriteLine("start points (spos.dat): {0}", o.Spos.Count);
            foreach (PointRecord r in o.Spos)
                Console.WriteLine("  {0,-20} {1,6},{2,-6} {3,6:F3} {4}x{5}  {6}", r.Name, r.X, r.Y, r.Angle, r.W, r.H, r.Message);
            Console.WriteLine("hex stones (hexstone.dat): {0}", o.Hexstone.Count);
            foreach (PointRecord r in o.Hexstone)
                Console.WriteLine("  {0,-20} {1,6},{2,-6}", r.Name, r.X, r.Y);

            Console.WriteLine("\nareas (areas.dat): {0}", o.Areas.Count);
            foreach (AreaRecord a in o.Areas)
                Console.WriteLine("  {0,-18} {1} rect(s), first {2},{3}-{4},{5}", a.Name, a.Rects.Length,
                    a.Rects.Length > 0 ? a.Rects[0][0] : 0, a.Rects.Length > 0 ? a.Rects[0][1] : 0,
                    a.Rects.Length > 0 ? a.Rects[0][2] : 0, a.Rects.Length > 0 ? a.Rects[0][3] : 0);
            Console.WriteLine("cameras (cam.dat): {0}", o.Cams.Count);
            foreach (CamNode c in o.Cams)
                Console.WriteLine("  {0,-8} eye {1},{2},{3} target {4},{5},{6}", c.Name, c.Eye[0], c.Eye[1], c.Eye[2], c.Target[0], c.Target[1], c.Target[2]);
            Console.WriteLine("doors (doors.dat): {0}", o.Doors.Count);
            foreach (DoorRecord d in o.Doors)
            {
                string ids = "";
                foreach (DoorPart p in d.Parts)
                {
                    int pi = FindDoorPlacement(o, p);
                    ids += " " + (pi < 0 ? "-" : o.ModelName(o.Placements[pi].ModelIndex) + "#" + pi);
                }
                Console.WriteLine("  {0,-16} level {1,-8} state {2} parts {3}:{4}", d.Name, d.Level, d.State, d.PartCount, ids);
            }
            Console.WriteLine("rtr.dat (object id/message): {0}", o.Rtr.Count);
            foreach (RtrRecord r in o.Rtr)
                Console.WriteLine("  {0,6},{1,-6} {2,-10} id {3,-12} msg {4}", r.X, r.Y, r.Model, r.Id, r.Message);
            Console.WriteLine("hcoll.dat flagged cells {0}, invis.dat enabled cells {1}, gmats.dat {2}",
                o.Hcoll == null ? 0 : CellTable.Read(o.Hcoll, 1).CountSet(),
                o.Invis == null ? 0 : CellTable.Read(o.Invis, 4).CountSet(),
                o.Gmats == null ? "missing" : o.Gmats.Length + " bytes");

            if (atlas != null)
                return CompareAtlas(o, entry, atlas);
            return 0;
        }

        // Every tele.dat record with a m_/t_ message must be a link of the atlas from this level, same point and target.
        static int CompareAtlas(LevelObjects o, MapsDatEntry entry, string atlasPath)
        {
            string code = entry == null ? "" : entry.Code;
            JsonDocument doc = JsonDocument.Parse(File.ReadAllText(atlasPath));
            List<JsonElement> links = new List<JsonElement>();
            foreach (JsonElement l in doc.RootElement.GetProperty("links").EnumerateArray())
            {
                if (l.GetProperty("from").GetString() == code && l.TryGetProperty("point", out JsonElement pt) && pt.ValueKind == JsonValueKind.String)
                    links.Add(l);
            }
            int ok = 0, bad = 0;
            Console.WriteLine("\natlas check ({0} links from {1} with a source point):", links.Count, code);
            foreach (PointRecord r in o.Tele)
            {
                string msg = r.Message;
                if (msg.Length < 3 || (!msg.StartsWith("m_") && !msg.StartsWith("t_")))
                    continue;
                string target = msg.Substring(2);
                bool found = false;
                foreach (JsonElement l in links)
                {
                    if (string.Equals(l.GetProperty("point").GetString(), r.Name, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(l.GetProperty("target").GetString(), target, StringComparison.OrdinalIgnoreCase))
                    {
                        JsonElement w = l.GetProperty("from_world");
                        double wx = w[0].GetDouble();
                        double wy = w[1].GetDouble();
                        bool inside = wx >= r.X - r.W && wx <= r.X + 2 * r.W && wy >= r.Y - r.H && wy <= r.Y + 2 * r.H;
                        Console.WriteLine("  OK   {0,-20} -> {1,-18} atlas {2},{3} {4}", r.Name, target, wx, wy, inside ? "near the record" : "FAR FROM RECORD");
                        found = true;
                        if (!inside)
                            bad++;
                        break;
                    }
                }
                if (found)
                    ok++;
                else
                {
                    Console.WriteLine("  MISSING in atlas: {0} -> {1}", r.Name, target);
                    bad++;
                }
            }
            foreach (JsonElement l in links)
            {
                string point = l.GetProperty("point").GetString();
                PointRecord r = PointRecord.Find(o.Tele, point);
                if (r == null)
                {
                    Console.WriteLine("  atlas link without tele.dat record: {0}", point);
                    bad++;
                }
            }
            Console.WriteLine("atlas: {0} matching links, {1} problems", ok, bad);
            return bad == 0 ? 0 : 1;
        }
    }
}
