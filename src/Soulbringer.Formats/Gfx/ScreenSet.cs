// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Formats.Gfx
{
    // A full-screen menu/HUD graphic stored as six 256x256 pages: <prefix><t|b><l|m|r>[u|d]
    // (e.g. fetlu fetmu fetru feblu febmu febru; "u"/"d" = up/down state). Laid out as a 3x2 grid
    // (768x512, the game draws the six pages as quads, cropping to the screen).
    // was: gfx_tex_load_frontend_set, gfx_tex_load_exa_set, gfx_tex_load_sb1_set
    public class ScreenSet
    {
        public string Name;                                   // prefix + state suffix, e.g. "fetu"
        public TextureEntry[] Pages = new TextureEntry[6];    // tl, tm, tr, bl, bm, br

        static readonly string[] Positions = { "tl", "tm", "tr", "bl", "bm", "br" };

        public static List<ScreenSet> Find(List<TextureEntry> entries)
        {
            List<ScreenSet> sets = new List<ScreenSet>();
            foreach (TextureEntry e in entries)
            {
                if (e.Name.IndexOf('/') >= 0)
                    continue;
                string key;
                int pos = Parse(e.Name, out key);
                if (pos < 0)
                    continue;
                ScreenSet set = null;
                foreach (ScreenSet s in sets)
                {
                    if (s.Name == key)
                        set = s;
                }
                if (set == null)
                {
                    set = new ScreenSet();
                    set.Name = key;
                    sets.Add(set);
                }
                set.Pages[pos] = e;
            }
            List<ScreenSet> complete = new List<ScreenSet>();
            foreach (ScreenSet s in sets)
            {
                bool all = true;
                for (int i = 0; i < 6; i++)
                {
                    if (s.Pages[i] == null)
                        all = false;
                }
                if (all)
                    complete.Add(s);
            }
            return complete;
        }

        // Position index (0..5) and set key of a page name; -1 when the name is not of the pattern.
        static int Parse(string name, out string key)
        {
            key = null;
            string stem = name;
            string state = "";
            if (name.EndsWith("u") || name.EndsWith("d"))
            {
                state = name.Substring(name.Length - 1);
                stem = name.Substring(0, name.Length - 1);
            }
            if (stem.Length < 3)
                return -1;
            string tail = stem.Substring(stem.Length - 2);
            for (int i = 0; i < 6; i++)
            {
                if (tail == Positions[i])
                {
                    key = stem.Substring(0, stem.Length - 2) + (state == "" ? "" : "_" + state);
                    return i;
                }
            }
            return -1;
        }

        public const int Width = 768;
        public const int Height = 512;

        // The six decoded pages (RGBA 256x256 each, order tl tm tr bl bm br) composed into 768x512.
        public static byte[] Compose(byte[][] pages)
        {
            byte[] rgba = new byte[Width * Height * 4];
            for (int p = 0; p < 6; p++)
            {
                int x0 = (p % 3) * 256;
                int y0 = (p / 3) * 256;
                for (int y = 0; y < 256; y++)
                {
                    System.Array.Copy(pages[p], y * 256 * 4, rgba, ((y0 + y) * Width + x0) * 4, 256 * 4);
                }
            }
            return rgba;
        }
    }
}
