// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Ui
{
    // data/lang/<language>/<p>_<name>.uni: UTF-16 LE text, one entry per line `<p>_<key> "text"`, anything after
    // the closing quote (tabs, // comments) and every other line ignored. Keys are stored without the language
    // prefix ("e_opt0ng" -> "opt0ng"), as the game looks them up (text_table_read_wide_string_by_name).
    // The .ppu next to it is the game's precompiled index of the same file; not needed.
    public static class TextTable
    {
        public static Dictionary<string, string> Read(byte[] data)
        {
            Dictionary<string, string> table = new Dictionary<string, string>();
            int start = 0;
            if (data.Length >= 2 && data[0] == 0xff && data[1] == 0xfe)
                start = 2;
            string text = Encoding.Unicode.GetString(data, start, data.Length - start);
            string[] lines = text.Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                int q = line.IndexOf('"');
                if (q < 3)
                    continue;
                int end = line.IndexOf('"', q + 1);
                if (end < 0)
                    continue;
                string key = line.Substring(0, q).Trim();
                if (key.IndexOf(' ') >= 0 || key.IndexOf('\t') >= 0 || key.StartsWith("//"))
                    continue;
                int us = key.IndexOf('_');
                if (us > 0 && us <= 2)
                    key = key.Substring(us + 1);
                if (!table.ContainsKey(key))
                    table[key] = line.Substring(q + 1, end - q - 1);
            }
            return table;
        }
    }
}
