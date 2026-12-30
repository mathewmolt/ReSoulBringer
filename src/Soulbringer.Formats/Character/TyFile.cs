// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // A .ty7 body part: the set of pre-rendered views of one limb (docs/formats/characters.md).
    // was: gfx_ty_load_renders (0x595b00), gfx_ty_renders_build_elevation_lists (0x67f630),
    //      gfx_ty_renders_check_regular_grid (0x550be4)
    public class TyFile
    {
        public int Flags;
        public List<TyRender> Renders = new List<TyRender>();

        // Bit 0 of flags clear = the part has a twist (rotation) and is drawn with the oriented
        // impostor when the skeleton gives a reference point; set = elevation only (self+4 in the original).
        public bool Oriented
        {
            get { return (Flags & 1) == 0; }
        }

        public static TyFile Parse(string text)
        {
            List<string> lines = TextLines.Split(text);
            if (lines.Count < 2)
                throw new FormatException("ty7: too short");
            TyFile t = new TyFile();
            int count = TextLines.Int(TextLines.Value(lines[0], "renders"));
            t.Flags = TextLines.Int(TextLines.Value(lines[1], "flags"));
            int at = 2;
            for (int n = 0; n < count; n++)
            {
                if (at + 6 > lines.Count)
                    throw new FormatException("ty7: render " + n + " of " + count + " truncated");
                TyRender r = new TyRender();
                r.Rotation = TextLines.Float(TextLines.Value(lines[at], "rotation"));
                r.Elevation = TextLines.Float(TextLines.Value(lines[at + 1], "elevation"));
                r.Page = TextLines.Int(TextLines.Value(lines[at + 2], "tpage"));
                r.Uv = TextLines.Ints(TextLines.Value(lines[at + 3], "u,v"), 8);
                r.OriginalUv = TextLines.Ints(TextLines.Value(lines[at + 4], "originalu,originalv"), 8);
                r.Ratio = TextLines.Float(TextLines.Value(lines[at + 5], "ratio"));
                r.Derive();
                t.Renders.Add(r);
                at += 6;
            }
            if (at != lines.Count)
                throw new FormatException("ty7: " + (lines.Count - at) + " trailing lines");
            return t;
        }

        // Distinct elevations, ascending (the original's elevation groups, self+0xc heads).
        public List<float> Elevations()
        {
            List<float> e = new List<float>();
            for (int i = 0; i < Renders.Count; i++)
            {
                if (!e.Contains(Renders[i].Elevation))
                    e.Add(Renders[i].Elevation);
            }
            e.Sort();
            return e;
        }
    }
}
