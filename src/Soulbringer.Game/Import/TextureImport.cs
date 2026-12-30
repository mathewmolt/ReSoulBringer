// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // sbtool import textures: converts every texture page / menu / HUD graphic to RGBA PNG (alpha baked in).
    //   assets/textures/<name>.png            loose files of data/ (name = path below data/, lower case)
    //   assets/screens/<set>.png              768x512 composites of six-page menu screens
    //   assets/levels/<dir>/<ER1>/pages/page_NN.png    story-state packs, 8-bit (bins.bin)
    //   assets/levels/<dir>/<ER1>/pages16/page_NN.png  story-state packs, 16-bit (b16s.b16)
    // Spec: docs/formats/texture-pages.md. Level root packs are written by `import terrain`.
    public static class TextureImport
    {
        public static int Run(IFileSystem fs, ImportJob job)
        {
            string assets = LevelLoader.AssetsDir();
            Palette palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            List<TextureEntry> entries = TextureCatalog.Scan(fs);
            int failures = 0;
            string texDir = Path.Combine(assets, "textures");
            // two source files with one name: the later one counts
            Dictionary<string, TextureEntry> byName = new Dictionary<string, TextureEntry>();
            foreach (TextureEntry e in entries)
                byName[e.Name] = e;
            List<string> names = new List<string>(byName.Keys);
            // the screens and the levels' story packs join the same queue behind the textures
            List<ScreenSet> screens = new List<ScreenSet>(ScreenSet.Find(entries));
            List<string[]> packs = Packs(fs, assets);
            List<string> work = new List<string>(names);
            foreach (ScreenSet set in screens)
                work.Add("screen " + set.Name);
            foreach (string[] pack in packs)
                work.Add(pack[0]);
            string screenDir = Path.Combine(assets, "screens");
            Directory.CreateDirectory(screenDir);
            int packPages = 0;
            failures = job.Each(work, i =>
            {
                if (i < names.Count)
                {
                    TextureEntry e = byName[names[i]];
                    string path = Path.Combine(texDir, e.Name + ".png");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    PngWriter.Write(path, e.Width, e.Height, TextureCatalog.DecodeRgba(fs, e, palette));
                    return;
                }
                i -= names.Count;
                if (i < screens.Count)
                {
                    byte[][] pages = new byte[6][];
                    for (int p = 0; p < 6; p++)
                        pages[p] = TextureCatalog.DecodeRgba(fs, screens[i].Pages[p], palette);
                    PngWriter.Write(Path.Combine(screenDir, screens[i].Name + ".png"), ScreenSet.Width, ScreenSet.Height, ScreenSet.Compose(pages));
                    return;
                }
                string[] pack = packs[i - screens.Count];
                Interlocked.Add(ref packPages, WritePack(fs, pack[0], pack[2] == "16", palette, pack[1]));
            });
            job.Line("textures: {0} files, {1} screens, {2} story packs with {3} pages written to {4}, {5} failed",
                names.Count, screens.Count, packs.Count, packPages, assets, failures);
            return failures == 0 ? 0 : 1;
        }

        // The levels' story-state packs: file, output folder, "8" or "16". The 16-bit one counts only beside an 8-bit one.
        static List<string[]> Packs(IFileSystem fs, string assets)
        {
            List<string[]> packs = new List<string[]>();
            foreach (string dir in fs.ListDirectories("levels"))
            {
                foreach (string sub in fs.ListDirectories("levels/" + dir))
                {
                    string rel = "levels/" + dir + "/" + sub;
                    string outBase = Path.Combine(assets, "levels", dir.ToLowerInvariant(), sub.ToLowerInvariant());
                    if (!fs.Exists(rel + "/bins.bin"))
                        continue;
                    packs.Add(new string[] { rel + "/bins.bin", Path.Combine(outBase, "pages"), "8" });
                    if (fs.Exists(rel + "/b16s.b16"))
                        packs.Add(new string[] { rel + "/b16s.b16", Path.Combine(outBase, "pages16"), "16" });
                }
            }
            return packs;
        }

        static int WritePack(IFileSystem fs, string file, bool is16, Palette palette, string outDir)
        {
            PagePack pack = PagePack.Read(fs.ReadAllBytes(file), is16);
            Directory.CreateDirectory(outDir);
            int pages = 0;
            for (int p = 0; p < PagePack.SlotTableSize; p++)
            {
                if (!pack.HasPage(p))
                    continue;
                PngWriter.Write(Path.Combine(outDir, "page_" + p.ToString("D2") + ".png"), PagePack.PageSide, PagePack.PageSide, pack.DecodeRgba(p, palette));
                pages++;
            }
            return pages;
        }

        // Decodes everything without writing; prints counts per kind.
        public static int Validate(IFileSystem fs, ImportJob job)
        {
            Palette palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            int[] kinds = new int[5];
            int failures = 0;
            List<TextureEntry> entries = TextureCatalog.Scan(fs);
            foreach (TextureEntry e in entries)
            {
                try
                {
                    TextureCatalog.DecodeRgba(fs, e, palette);
                    kinds[(int)e.Kind]++;
                }
                catch (Exception ex)
                {
                    job.Line("{0}: FAILED {1}", e.SourcePath, ex.Message);
                    failures++;
                }
            }
            job.Line("textures {0}: page8 {1}, page16 {2}, screen8 {3}, tile8 {4}, cursor8 {5}, failures {6}",
                entries.Count, kinds[0], kinds[1], kinds[2], kinds[3], kinds[4], failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
