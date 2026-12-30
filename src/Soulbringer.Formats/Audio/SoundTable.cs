// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Audio
{
    // data/wavs.dat: one sound per line, "<index>WAV_NAME <file> <volume> <value2> // comment", whitespace
    // (tabs) separated, CRLF. The index is glued to the name. was: snd_system_init (0x67bb80)
    public static class SoundTable
    {
        public static List<SoundTableEntry> Parse(string text)
        {
            List<SoundTableEntry> list = new List<SoundTableEntry>();
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0)
                    line = line.Substring(0, comment);
                string[] t = line.Split(new char[] { ' ', '\t', '\r', '\x1a' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 0)
                    continue;
                if (t.Length < 4)
                    throw new FormatException("wavs.dat line " + (i + 1) + ": expected 4 fields");
                int d = 0;
                while (d < t[0].Length && char.IsDigit(t[0][d]))
                    d++;
                if (d == 0)
                    throw new FormatException("wavs.dat line " + (i + 1) + ": no index");
                SoundTableEntry e = new SoundTableEntry();
                e.Index = int.Parse(t[0].Substring(0, d), CultureInfo.InvariantCulture);
                e.Name = t[0].Substring(d);
                e.File = t[1];
                e.Volume = float.Parse(t[2], CultureInfo.InvariantCulture);
                e.Value2 = int.Parse(t[3], CultureInfo.InvariantCulture);
                list.Add(e);
            }
            return list;
        }
    }
}
