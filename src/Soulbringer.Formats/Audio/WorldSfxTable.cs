// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Audio
{
    // data/wsfx.dat: a record count, then that many whitespace-separated records (WorldSfxRecord).
    // The original prepends each record to a list, so its iteration order is the reverse of the file.
    // was: snd_sfx_record_list_load_setup (0x5fd3f0)
    public static class WorldSfxTable
    {
        public static List<WorldSfxRecord> Parse(string text)
        {
            string[] t = text.Split(new char[] { ' ', '\t', '\r', '\n', '\x1a' }, StringSplitOptions.RemoveEmptyEntries);
            int count = int.Parse(t[0], CultureInfo.InvariantCulture);
            if (t.Length < 1 + count * 6)
                throw new FormatException("wsfx.dat: " + count + " records declared, " + (t.Length - 1) / 6 + " present");
            List<WorldSfxRecord> list = new List<WorldSfxRecord>();
            for (int i = 0; i < count; i++)
            {
                int o = 1 + i * 6;
                WorldSfxRecord r = new WorldSfxRecord();
                r.Wav = t[o];
                r.Area = t[o + 1];
                r.Level = t[o + 2];
                r.Interval = int.Parse(t[o + 3], CultureInfo.InvariantCulture);
                r.Mode = int.Parse(t[o + 4], CultureInfo.InvariantCulture);
                r.Volume = int.Parse(t[o + 5], CultureInfo.InvariantCulture);
                list.Add(r);
            }
            return list;
        }
    }
}
