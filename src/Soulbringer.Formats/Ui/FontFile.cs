// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Ui
{
    // One glyph of a .fnt font: a rectangle on a font texture page. Spec: docs/formats/ui.md.
    public class FontGlyph
    {
        public int Code;       // +0x00 ushort character code (Latin-1, plus 338/339 = OE/oe)
        public int Page;       // +0x04 texture slot = tpage<Page> (78..81); 0 = no image (space)
        public int U, V;       // +0x08, +0x0c texel position on the page
        public int Width;      // +0x10 also the advance
        public int Height;     // +0x14
        public int Rotated;    // +0x18 nonzero: u runs along the height (none in the shipped fonts)
        public int YOffset;    // +0x1c short: top of the glyph below the pen y
    }

    // A kerning pair: Adjust is added to the advance when Second follows First.
    public class FontKerning
    {
        public int First;
        public int Second;
        public int Adjust;
    }

    // data/*.fnt: short count, count x 32-byte glyph records, then an optional kerning table
    // (ushort entry count; per entry ushort pair count; then per pair: ushort first, ushort second, int adjust).
    // was: font_load_file (0x628394), ui_font_draw_glyph_clipped (0x433714)
    public class FontFile
    {
        public string Name;
        public List<FontGlyph> Glyphs = new List<FontGlyph>();
        public List<FontKerning> Kerning = new List<FontKerning>();
        public int MaxExtent;   // max(YOffset + Height): the line height the original derives (+0x18)

        public static FontFile Read(string name, byte[] d)
        {
            FontFile f = new FontFile();
            f.Name = name;
            int count = BitConverter.ToInt16(d, 0);
            int p = 2;
            for (int i = 0; i < count; i++)
            {
                FontGlyph g = new FontGlyph();
                g.Code = BitConverter.ToUInt16(d, p);
                g.Page = BitConverter.ToInt32(d, p + 4);
                g.U = BitConverter.ToInt32(d, p + 8);
                g.V = BitConverter.ToInt32(d, p + 12);
                g.Width = BitConverter.ToInt32(d, p + 16);
                g.Height = BitConverter.ToInt32(d, p + 20);
                g.Rotated = BitConverter.ToInt32(d, p + 24);
                g.YOffset = BitConverter.ToInt16(d, p + 28);
                p += 32;
                f.Glyphs.Add(g);
                int extent = g.YOffset + g.Height;
                if (extent > f.MaxExtent)
                    f.MaxExtent = extent;
            }
            if (p + 2 > d.Length)
                return f;
            int entries = BitConverter.ToUInt16(d, p);
            p += 2;
            int[] pairs = new int[entries];
            for (int i = 0; i < entries && p + 2 <= d.Length; i++)
            {
                pairs[i] = BitConverter.ToUInt16(d, p);
                p += 2;
            }
            for (int i = 0; i < entries; i++)
            {
                for (int j = 0; j < pairs[i] && p + 8 <= d.Length; j++)
                {
                    FontKerning k = new FontKerning();
                    k.First = BitConverter.ToUInt16(d, p);
                    k.Second = BitConverter.ToUInt16(d, p + 2);
                    k.Adjust = BitConverter.ToInt32(d, p + 4);
                    p += 8;
                    f.Kerning.Add(k);
                }
            }
            return f;
        }

        // The first glyph with this code (the files repeat code 32 several times; the original's direct table
        // keeps the first match of its linear/binary search). Null when missing.
        public FontGlyph Find(int code)
        {
            for (int i = 0; i < Glyphs.Count; i++)
            {
                if (Glyphs[i].Code == code)
                    return Glyphs[i];
            }
            return null;
        }
    }
}
