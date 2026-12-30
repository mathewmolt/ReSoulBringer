// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Gfx
{
    // Finds every loose texture page / screen graphic under data/ (data/*.bin|b16, raw/, ports/, PCStage*/)
    // and decodes it. Level page packs (bins.bin / b16s.b16) are PagePack. Full spec in
    // docs/formats/texture-pages.md.
    public static class TextureCatalog
    {
        // Files that are .bin by name but not graphics.
        static readonly string[] NotGraphics = { "font.bin", "create.bin" };

        public static List<TextureEntry> Scan(IFileSystem fs)
        {
            List<TextureEntry> list = new List<TextureEntry>();
            ScanDirectory(fs, "data", "", list);
            return list;
        }

        static void ScanDirectory(IFileSystem fs, string dir, string prefix, List<TextureEntry> list)
        {
            // Group by lower-case stem so "tpage65.b16" and "TPAGE65.BIN" meet.
            Dictionary<string, string> bins = new Dictionary<string, string>();
            Dictionary<string, string> b16s = new Dictionary<string, string>();
            List<string> stems = new List<string>();
            foreach (string name in fs.ListFiles(dir))
            {
                string lower = name.ToLowerInvariant();
                if (Array.IndexOf(NotGraphics, lower) >= 0)
                    continue;
                string stem;
                if (lower.EndsWith(".bin"))
                {
                    stem = lower.Substring(0, lower.Length - 4);
                    bins[stem] = name;
                }
                else if (lower.EndsWith(".b16"))
                {
                    stem = lower.Substring(0, lower.Length - 4);
                    b16s[stem] = name;
                }
                else
                    continue;
                if (!stems.Contains(stem))
                    stems.Add(stem);
            }
            stems.Sort(StringComparer.Ordinal);
            foreach (string stem in stems)
            {
                TextureEntry e = new TextureEntry();
                e.Name = prefix + stem;
                string bin = bins.ContainsKey(stem) ? dir + "/" + bins[stem] : null;
                string b16 = b16s.ContainsKey(stem) ? dir + "/" + b16s[stem] : null;
                if (b16 != null)
                {
                    // The game loads the .b16 of a 16-bit slot and only falls back to the .bin.
                    e.SourcePath = b16;
                    e.OtherPath = bin;
                    e.Kind = TextureKind.Page16;
                    e.Width = 256;
                    e.Height = 256;
                }
                else
                {
                    e.SourcePath = bin;
                    if (!Classify(fs, e))
                        continue;
                }
                list.Add(e);
            }
            foreach (string sub in fs.ListDirectories(dir))
                ScanDirectory(fs, dir + "/" + sub, prefix + sub.ToLowerInvariant() + "/", list);
        }

        // Sets Kind/Width/Height of a .bin from its size; false when it is not a known graphic.
        static bool Classify(IFileSystem fs, TextureEntry e)
        {
            long size = new System.IO.FileInfo(fs.Resolve(e.SourcePath)).Length;
            if (size == 65536)
            {
                e.Kind = TextureKind.Page8;
                e.Width = 256;
                e.Height = 256;
            }
            else if (size == 256000)
            {
                e.Kind = TextureKind.Screen8;
                e.Width = 640;
                e.Height = 400;
            }
            else if (size == 4096)
            {
                e.Kind = TextureKind.Tile8;
                e.Width = 64;
                e.Height = 64;
            }
            else if (size == 256)
            {
                e.Kind = TextureKind.Cursor8;
                e.Width = 16;
                e.Height = 16;
            }
            else
                return false;
            return true;
        }

        public static byte[] DecodeRgba(IFileSystem fs, TextureEntry e, Palette palette)
        {
            byte[] data = fs.ReadAllBytes(e.SourcePath);
            if (e.Kind == TextureKind.Page16)
                return PixelDecoder.Decode1555(data, 0, e.Width, e.Height);
            return PixelDecoder.DecodeIndexed(data, 0, e.Width, e.Height, palette);
        }
    }
}
