// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Audio
{
    // data/tnames.dat: whitespace-separated "<key> <text id> <eax> <surface> <value3>" records to end of file.
    public static class PlaceSoundTable
    {
        public static List<PlaceSoundEntry> Parse(string text)
        {
            string[] t = text.Split(new char[] { ' ', '\t', '\r', '\n', '\x1a' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length % 5 != 0)
                throw new FormatException("tnames.dat: " + t.Length + " tokens is not a multiple of 5");
            List<PlaceSoundEntry> list = new List<PlaceSoundEntry>();
            for (int o = 0; o < t.Length; o += 5)
            {
                PlaceSoundEntry e = new PlaceSoundEntry();
                e.Key = t[o];
                e.TextId = t[o + 1];
                e.Environment = int.Parse(t[o + 2], CultureInfo.InvariantCulture);
                e.Surface = int.Parse(t[o + 3], CultureInfo.InvariantCulture);
                e.Value3 = int.Parse(t[o + 4], CultureInfo.InvariantCulture);
                list.Add(e);
            }
            return list;
        }

        public static PlaceSoundEntry Find(List<PlaceSoundEntry> list, string key)
        {
            if (key == null)
                return null;
            foreach (PlaceSoundEntry e in list)
            {
                if (string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase))
                    return e;
            }
            return null;
        }
    }
}
