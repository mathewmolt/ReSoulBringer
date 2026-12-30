// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // Read-only OB-002 inventory, including roof families found by inspecting elevated model geometry,
    // not just hutr*/roof*. Output uses zero-based placement indices and the uncorrected shipped data.
    public static class RoofSurvey
    {
        public static int Run(GameFileSystem fs)
        {
            int levels = 0, placements = 0, roofs = 0, supported = 0, gaps = 0, overlaps = 0;
            Dictionary<string, int> elevated = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Console.WriteLine("level,index,model,x,y,H,SY,bottom,eave,wall_min,wall_max,gap,corrected_H");
            foreach (string dir in fs.ListDirectories("levels"))
            {
                // Raw readers deliberately bypass imported data and all runtime bug corrections.
                LevelTerrain level = LevelTerrain.Load(fs, dir, null);
                LevelObjects objects = LevelObjects.Load(fs, dir, null);
                ObModelCache cache = new ObModelCache(fs, dir);
                levels++;
                for (int i = 0; i < objects.Placements.Count; i++)
                {
                    placements++;
                    ObjectPlacement p = objects.Placements[i];
                    string name = objects.ModelName(p.ModelIndex).ToLowerInvariant();
                    ObModel model = cache.Get(name);
                    if (model == null) throw new Exception(dir + ": missing placed model " + name);
                    double bottom = double.MaxValue;
                    foreach (ObVertex v in model.Vertices) bottom = Math.Min(bottom, v.Y);
                    if (bottom >= 128)
                    {
                        if (!elevated.ContainsKey(name)) elevated.Add(name, 0);
                        elevated[name]++;
                    }
                    if (!RoofSupport.IsRoof(name) || (bottom <= 0 && !name.StartsWith("roof", StringComparison.OrdinalIgnoreCase))) continue;
                    roofs++;
                    var ring = RoofSupport.BottomRing(model, p, out double eave);
                    bool hasWalls = RoofSupport.WallTops(level, ring, out double low, out double high, RoofSupport.MinimumWallHeight(name));
                    if (hasWalls) supported++;
                    double gap = eave - low;
                    if (hasWalls && gap > 2) gaps++;
                    if (hasWalls && gap < 0) overlaps++;
                    ObjectPlacement corrected = OriginalBugFixes.RoofPlacement(level, objects, i);
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3},{4},{5},{6},{7},{8:0.###},{9},{10},{11},{12}",
                        dir, i, name, p.X, p.Y, p.Height, p.ScaleY, bottom, eave,
                        hasWalls ? low.ToString("0.###", CultureInfo.InvariantCulture) : "none",
                        hasWalls ? high.ToString("0.###", CultureInfo.InvariantCulture) : "none",
                        hasWalls ? gap.ToString("0.###", CultureInfo.InvariantCulture) : "none", corrected.Height));
                }
            }
            Console.Error.WriteLine("levels={0}, placements={1}, roofs={2}, supported={3}, gaps>2={4}, overlaps={5}", levels, placements, roofs, supported, gaps, overlaps);
            List<string> names = new List<string>(elevated.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
                Console.Error.WriteLine("{0},{1},{2}", name, elevated[name], RoofSupport.IsRoof(name) ? "roof" : "other elevated geometry");
            return 0;
        }
    }
}
