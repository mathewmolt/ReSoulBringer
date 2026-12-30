// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // Each level's terrain: assets/levels/<dir>/terrain.json + pages/page_NN.png.
    public static class TerrainImport
    {
        // names: those levels only; empty = every level of data/maps.dat that has a folder.
        public static int Run(GameFileSystem fs, List<string> names, ImportJob job)
        {
            List<string> levels = new List<string>(names);
            if (levels.Count == 0)
            {
                foreach (MapsDatEntry e in MapsDat.Parse(fs.ReadAllText("data/maps.dat")))
                {
                    if (fs.ResolveDirectory("levels/" + e.Directory) != null && !levels.Contains(e.Directory.ToLowerInvariant()))
                        levels.Add(e.Directory.ToLowerInvariant());
                }
            }
            int failures = job.Each(levels, i =>
            {
                LevelTerrain t = LevelTerrain.Load(fs, levels[i], null);
                string outDir = Path.Combine(LevelLoader.AssetsDir(), "levels", levels[i].ToLowerInvariant());
                string pageDir = Path.Combine(outDir, "pages");
                Directory.CreateDirectory(pageDir);
                List<int> pages = new List<int>();
                for (int p = 0; t.Pages != null && p < PagePack.SlotTableSize; p++)
                {
                    if (!t.Pages.HasPage(p))
                        continue;
                    PngWriter.Write(Path.Combine(pageDir, TerrainAsset.PageFileName(p)), PagePack.PageSide, PagePack.PageSide, t.Pages.DecodeRgba(p, t.Palette));
                    pages.Add(p);
                }
                TerrainAsset.FromLevel(t, pages.ToArray()).Save(Path.Combine(outDir, "terrain.json"));
            });
            job.Line("terrain: {0} levels converted, {1} failed", levels.Count - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
