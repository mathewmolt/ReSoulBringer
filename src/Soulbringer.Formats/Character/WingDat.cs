// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // was: fx_wing_ctor_from_stream (0x54cc20). Optional wing.dat overrides.
    public class WingDat
    {
        public float[] Base = { 0.2f, 0.2f, 0.25f };
        public float MinFanAngle = 0.314126f;
        public float FanAngleRange = 0.942378f;
        public int Sections = 3;
        public float[] SectionLengths = { 1, 1, 1.2f, 1.4f };

        public static WingDat Parse(string text)
        {
            WingDat w = new WingDat();
            List<float> lengths = new List<float>();
            foreach (string line in TextLines.Split(text))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) throw new FormatException("wing.dat: expected key=value");
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "base[0]": w.Base[0] = TextLines.Float(v); break;
                    case "base[1]": w.Base[1] = TextLines.Float(v); break;
                    case "base[2]": w.Base[2] = TextLines.Float(v); break;
                    case "minfanangle": w.MinFanAngle = TextLines.Float(v); break;
                    case "fananglerange": w.FanAngleRange = TextLines.Float(v); break;
                    case "sections": w.Sections = TextLines.Int(v); break;
                    case "sectionlength": lengths.Add(TextLines.Float(v)); break;
                    default: throw new FormatException("wing.dat: unknown key " + key);
                }
            }
            if (w.Sections < 1 || w.Sections > 256 || lengths.Count != w.Sections + 1)
                throw new FormatException("wing.dat: expected sections+1 lengths");
            w.SectionLengths = lengths.ToArray();
            return w;
        }
    }
}
