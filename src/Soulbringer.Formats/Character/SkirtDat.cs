// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // skirt.dat: the shape of a character's procedural skirt (docs/formats/characters.md, ".ty9: cloth parts").
    // "key=value" lines read in a fixed order; a model dir with skirt.ty9 but no skirt.dat keeps the defaults
    // set by the constructor (Andrus, the merchants, ...: only 8 dirs ship one).
    // was: fx_skirt_ctor_from_stream (0x54f5c0)
    public class SkirtDat
    {
        public float TopRadius = 11.0f;        // +0x08
        public float MidRadius = 28.0f;        // +0x0c
        public float BottomRadius = 34.0f;     // +0x10
        public float TopAdjust = -0.08f;       // +0x14
        public float BottomAdjust = 0.0f;      // +0x18
        public int Rotations = 12;             // +0x1c: points per ring
        public int VerticalSections = 10;      // +0x20: rings
        public float Twist = 0.35f;            // +0x24
        public int StartSection = 0;           // +0x28
        public int DrawnSections = 9;          // +0x2c (default VerticalSections - 1)
        public int StartRotation = 0;          // +0x30
        public int DrawnRotations = 12;        // +0x34 (default Rotations)

        public static SkirtDat Parse(string text)
        {
            SkirtDat s = new SkirtDat();
            List<string> lines = TextLines.Split(text);
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq < 0)
                    continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "topradius": s.TopRadius = TextLines.Float(v); break;
                    case "midradius": s.MidRadius = TextLines.Float(v); break;
                    case "bottomradius": s.BottomRadius = TextLines.Float(v); break;
                    case "topadjust": s.TopAdjust = TextLines.Float(v); break;
                    case "bottomadjust": s.BottomAdjust = TextLines.Float(v); break;
                    case "verticalsections": s.VerticalSections = TextLines.Int(v); break;
                    case "rotations": s.Rotations = TextLines.Int(v); break;
                    case "startsection": s.StartSection = TextLines.Int(v); break;
                    case "drawnsections": s.DrawnSections = TextLines.Int(v); break;
                    case "startrotation": s.StartRotation = TextLines.Int(v); break;
                    case "drawnrotations": s.DrawnRotations = TextLines.Int(v); break;
                    case "twist": s.Twist = TextLines.Float(v); break;
                    default: throw new FormatException("skirt.dat: unknown key '" + key + "'");
                }
            }
            return s;
        }
    }
}
