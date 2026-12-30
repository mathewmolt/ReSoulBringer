// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // skirt.ty9 / wing.ty9: one texture quad for a procedural cloth part (skirt or wing mesh).
    // was: fx_skirt_ctor_from_stream (0x54f5c0), fx_wing_ctor_from_stream (0x54cc20)
    public class Ty9File
    {
        public int Page;
        public int[] Uv = new int[8];

        public static Ty9File Parse(string text)
        {
            List<string> lines = TextLines.Split(text);
            if (lines.Count != 2)
                throw new FormatException("ty9: expected 2 lines, got " + lines.Count);
            Ty9File t = new Ty9File();
            t.Page = TextLines.Int(TextLines.Value(lines[0], "tpage"));
            t.Uv = TextLines.Ints(TextLines.Value(lines[1], "u,v"), 8);
            return t;
        }

        // The loaders rotate the four pairs left once when u1 < u2, so the quad starts at a fixed corner.
        public int[] NormalisedUv()
        {
            int[] r = (int[])Uv.Clone();
            if (Uv[2] < Uv[4])
            {
                for (int i = 0; i < 8; i++)
                    r[i] = Uv[(i + 2) % 8];
            }
            return r;
        }
    }
}
