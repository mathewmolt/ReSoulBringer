// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;

namespace Soulbringer.Gallery
{
    // Lists every model, character and texture page of the install, grouped by level ("global" = data/).
    //   models:     data/*.ob, levels/<dir>/*.ob
    //   characters: every directory holding .ty7 parts below data/ and levels/ (3 levels deep)
    //   textures:   loose pages and screens of data/ (TextureCatalog), plus every page of each level pack
    //               (levels/<dir>/bins.bin|b16s.b16 and levels/<dir>/<state>/...)
    public static class GalleryCatalog
    {
        public const string GlobalGroup = "global";

        public static List<GalleryItem> Scan(IFileSystem fs)
        {
            List<GalleryItem> items = new List<GalleryItem>();
            ScanModels(fs, items);
            ScanCharacters(fs, items);
            ScanTextures(fs, items);
            return items;
        }

        public static string GroupOf(string path)
        {
            if (path.StartsWith("levels/", StringComparison.OrdinalIgnoreCase))
            {
                string rest = path.Substring(7);
                int slash = rest.IndexOf('/');
                return (slash < 0 ? rest : rest.Substring(0, slash)).ToLowerInvariant();
            }
            return GlobalGroup;
        }

        static void ScanModels(IFileSystem fs, List<GalleryItem> items)
        {
            List<string> dirs = new List<string>();
            dirs.Add("data");
            foreach (string d in fs.ListDirectories("levels"))
                dirs.Add("levels/" + d);
            foreach (string dir in dirs)
            {
                foreach (string name in fs.ListFiles(dir))
                {
                    if (!name.EndsWith(".ob", StringComparison.OrdinalIgnoreCase))
                        continue;
                    GalleryItem it = new GalleryItem();
                    it.Kind = GalleryKind.Model;
                    it.Source = dir + "/" + name;
                    it.Group = GroupOf(it.Source);
                    it.Name = name.Substring(0, name.Length - 3).ToLowerInvariant();
                    items.Add(it);
                }
            }
        }

        static void ScanCharacters(IFileSystem fs, List<GalleryItem> items)
        {
            List<string> dirs = new List<string>();
            WalkCharacters(fs, "data", 0, dirs);
            WalkCharacters(fs, "levels", 0, dirs);
            foreach (string dir in dirs)
            {
                GalleryItem it = new GalleryItem();
                it.Kind = GalleryKind.Character;
                it.Source = dir;
                it.Group = GroupOf(dir);
                int slash = dir.LastIndexOf('/');
                it.Name = dir.Substring(slash + 1).ToLowerInvariant();
                items.Add(it);
            }
        }

        static void WalkCharacters(IFileSystem fs, string dir, int depth, List<string> result)
        {
            if (CharacterDir.IsCharacterDir(fs, dir))
                result.Add(dir);
            if (depth >= 3)
                return;
            foreach (string sub in fs.ListDirectories(dir))
                WalkCharacters(fs, dir + "/" + sub, depth + 1, result);
        }

        static void ScanTextures(IFileSystem fs, List<GalleryItem> items)
        {
            foreach (TextureEntry e in TextureCatalog.Scan(fs))
            {
                GalleryItem it = new GalleryItem();
                it.Kind = GalleryKind.Texture;
                it.Entry = e;
                it.Source = e.SourcePath;
                it.Group = GlobalGroup;
                it.Name = e.Name;
                items.Add(it);
            }
            foreach (string dir in fs.ListDirectories("levels"))
            {
                string level = "levels/" + dir;
                AddPack(fs, level, items);
                foreach (string sub in fs.ListDirectories(level))
                    AddPack(fs, level + "/" + sub, items);
            }
        }

        // Every page of a directory's packs; a page present in both, the 16-bit one wins (the game prefers it).
        static void AddPack(IFileSystem fs, string dir, List<GalleryItem> items)
        {
            AddPackFile(fs, dir + "/b16s.b16", true, items);
            AddPackFile(fs, dir + "/bins.bin", false, items);
        }

        static void AddPackFile(IFileSystem fs, string file, bool is16, List<GalleryItem> items)
        {
            if (!fs.Exists(file))
                return;
            PagePack pack;
            try
            {
                pack = PagePack.Read(fs.ReadAllBytes(file), is16);
            }
            catch (Exception)
            {
                // Listed as one entry so the check reports the broken pack.
                pack = null;
            }
            // Label below the level directory ("bins.bin#03", "er1/b16s.b16#30"); the group names the level.
            string rest = file.Substring(7);
            string label = rest.Substring(rest.IndexOf('/') + 1).ToLowerInvariant();
            if (pack == null)
            {
                items.Add(PackItem(file, label, -1, is16));
                return;
            }
            for (int p = 0; p < PagePack.SlotTableSize; p++)
            {
                if (pack.HasPage(p))
                    items.Add(PackItem(file, label + "#" + p.ToString("D2"), p, is16));
            }
        }

        static GalleryItem PackItem(string file, string name, int page, bool is16)
        {
            GalleryItem it = new GalleryItem();
            it.Kind = GalleryKind.Texture;
            it.Source = file;
            it.Group = GroupOf(file);
            it.Name = name;
            it.PackPage = page;
            it.Pack16 = is16;
            return it;
        }
    }
}
