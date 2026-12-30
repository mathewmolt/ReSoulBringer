// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // One limb of a motion-capture skeleton: the body part drawn between two capture points.
    public class Limb
    {
        public string Name;     // part file name without extension (HEAD.ty7, ruarm.ty7 ...)
        public int Type;        // 1 = three points (end a, end b, up reference); 0 = two points
        public int EndA;        // point index of end a (the "far" end: head top, elbow for an upper arm ...)
        public int EndB;        // point index of end b
        public int UpRef = -1;  // point that fixes the twist around the axis, -1 for type 0
    }

    // mcap/<type>/SET.TY8: the limb list of a character type. Text: name=, limbs=N, then per limb
    // limb=<name>, type=<0|1>, point= x2 or x3. The limb order is the body part order of a model
    // (part i is drawn between the limb's points; scaling.dat line i belongs to it).
    // was: ai_limb_skeleton_load_ty8_file (ai 0x10043ce0)
    public class LimbSkeleton
    {
        public string Name;
        public List<Limb> Limbs = new List<Limb>();
        public int PointCount;   // max point index + 1

        public static LimbSkeleton Parse(string text)
        {
            List<string> lines = TextLines.Split(text);
            LimbSkeleton s = new LimbSkeleton();
            int at = 0;
            s.Name = TextLines.Value(lines[at++], "name");
            int count = TextLines.Int(TextLines.Value(lines[at++], "limbs"));
            for (int i = 0; i < count; i++)
            {
                Limb l = new Limb();
                l.Name = TextLines.Value(lines[at++], "limb");
                l.Type = TextLines.Int(TextLines.Value(lines[at++], "type"));
                l.EndA = TextLines.Int(TextLines.Value(lines[at++], "point"));
                l.EndB = TextLines.Int(TextLines.Value(lines[at++], "point"));
                if (l.Type != 0)
                    l.UpRef = TextLines.Int(TextLines.Value(lines[at++], "point"));
                s.PointCount = Math.Max(s.PointCount, Math.Max(l.EndA, Math.Max(l.EndB, l.UpRef)) + 1);
                s.Limbs.Add(l);
            }
            return s;
        }
    }
}
