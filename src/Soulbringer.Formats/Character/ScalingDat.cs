// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // scaling.dat: per body part "<axis scale> <centre fraction> <label>". Line i belongs to part i of
    // the skeleton's limb order (SET.TY8); the label is the editor's and is not read (it does not even
    // match the limb order). Only the first 12 lines are read; a 13th "sword" line is ignored.
    // was: model_record_ctor (0x595410) (reads), misc_editor_save_limb_data (0x4a4de0) (writes)
    public class ScalingDat
    {
        public const int PartsRead = 12;

        public List<float> AxisScale = new List<float>();       // part +0x2c
        public List<float> CentreFraction = new List<float>();  // part +0x28
        public List<string> Label = new List<string>();

        public static ScalingDat Parse(string text)
        {
            ScalingDat s = new ScalingDat();
            List<string> lines = TextLines.Split(text);
            for (int i = 0; i < lines.Count; i++)
            {
                string[] t = TextLines.Tokens(lines[i]);
                if (t.Length < 2)
                    throw new FormatException("scaling.dat: bad line '" + lines[i] + "'");
                s.AxisScale.Add(TextLines.Float(t[0]));
                s.CentreFraction.Add(TextLines.Float(t[1]));
                s.Label.Add(t.Length > 2 ? t[2] : "");
            }
            return s;
        }
    }
}
