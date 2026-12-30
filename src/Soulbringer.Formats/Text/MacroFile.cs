// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Text
{
    // An NPC attack sequence of script/macros.s: "AddMacroEntryLoop M_WKNIFE 542" starts the looping part,
    // "AddMacroEntry M_WKNIFE 543" appends. cinfo.dat names a person's macro (+0x6c, "M_WKNIFE").
    public class Macro
    {
        public string Name;
        public List<int> Moves = new List<int>();
        public int LoopFrom = 0;    // index the sequence restarts at after its last entry
    }

    public static class MacroFile
    {
        public static Dictionary<string, Macro> Parse(string text)
        {
            Dictionary<string, Macro> all = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw;
                int c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0)
                    line = line.Substring(0, c);
                string[] t = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length < 3)
                    continue;
                bool loop = string.Equals(t[0], "AddMacroEntryLoop", StringComparison.OrdinalIgnoreCase);
                if (!loop && !string.Equals(t[0], "AddMacroEntry", StringComparison.OrdinalIgnoreCase))
                    continue;
                int id;
                if (!int.TryParse(t[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                    continue;
                Macro m;
                if (!all.TryGetValue(t[1], out m))
                {
                    m = new Macro();
                    m.Name = t[1];
                    all[t[1]] = m;
                }
                if (loop)
                    m.LoopFrom = m.Moves.Count;
                m.Moves.Add(id);
            }
            return all;
        }
    }
}
