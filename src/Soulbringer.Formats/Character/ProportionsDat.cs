// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // proportions.dat: up to five "%f %*s" lines read into the actor (ActualCharacter):
    // upperbody (+0x1c), leftarm (+0x20), rightarm (+0x24), shoulderwidthoffset (+0x28), scale (+0x18).
    // Missing lines keep the defaults (1, 1, 1, 0, 1); of the shipped files only a few have the fifth (Rokbeast: 1.3).
    // was: actor_ctor (0x534750)
    public class ProportionsDat
    {
        public float UpperBody = 1.0f;
        public float LeftArm = 1.0f;
        public float RightArm = 1.0f;
        public float ShoulderWidthOffset = 0.0f;
        public float Scale = 1.0f;
        public int ValuesRead;

        public static ProportionsDat Parse(string text)
        {
            ProportionsDat p = new ProportionsDat();
            List<string> lines = TextLines.Split(text);
            List<float> values = new List<float>();
            for (int i = 0; i < lines.Count && values.Count < 5; i++)
                values.Add(TextLines.Float(TextLines.Tokens(lines[i])[0]));
            p.ValuesRead = values.Count;
            if (values.Count > 0) p.UpperBody = values[0];
            if (values.Count > 1) p.LeftArm = values[1];
            if (values.Count > 2) p.RightArm = values[2];
            if (values.Count > 3) p.ShoulderWidthOffset = values[3];
            if (values.Count > 4) p.Scale = values[4];
            return p;
        }
    }
}
