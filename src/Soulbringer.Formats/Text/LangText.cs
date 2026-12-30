// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Text
{
    // data/lang/<language>/<l>_<name>.uni read the way the game indexes it for script text (Stage1.uni speech,
    // qltext.uni quest log, cinfo.uni names; docs/mechanics/dialogue.md A1). UTF-16 LE after a 2-byte BOM. The index
    // scan slides one code unit at a time looking for "<l>_" (l = the language letter, compared lower-cased on
    // the low byte), takes the next 6 units as the key, then skips to the next '"'; the text runs from there to
    // the following '"' (at most 9999 units). Everything else (speaker notes like "Arad Dhom Vo:", comments) is
    // ignored. The scan resumes right after the opening quote, so a "<l>_" inside a text also makes a key, as
    // in the original; the first key in file order wins here (the game's sorted index makes duplicates ambiguous).
    // was: script_lang_text_load_index (0x618214), text_table_read_wide_string_by_name (0x640d64)
    public class LangText
    {
        public const int KeyLength = 6;
        public const int MaxTextLength = 9999;

        public List<string> Keys = new List<string>();   // file order, first occurrence
        public Dictionary<string, string> Table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public int Scanned;      // every key the original's index would hold, duplicates included
        public int Duplicates;

        public static LangText Read(byte[] data, char letter)
        {
            LangText t = new LangText();
            int n = (data.Length - 2) / 2;
            char[] u = new char[n];
            for (int i = 0; i < n; i++)
                u[i] = (char)(data[2 + i * 2] | (data[3 + i * 2] << 8));
            byte want = (byte)char.ToLowerInvariant(letter);
            int p = 0;
            while (true)
            {
                // scan_for_key: a pair of units "<letter>_" (low bytes, lower-cased).
                int k = -1;
                for (int i = p; i + 1 < n; i++)
                {
                    if (LowerByte(u[i]) == want && (byte)u[i + 1] == (byte)'_')
                    {
                        k = i;
                        break;
                    }
                }
                if (k < 0 || k + 2 + KeyLength > n)
                    break;
                char[] key = new char[KeyLength];
                for (int i = 0; i < KeyLength; i++)
                    key[i] = (char)(byte)u[k + 2 + i];
                int q = k + 2 + KeyLength;
                while (q < n && (byte)u[q] != (byte)'"')
                    q++;
                t.Scanned++;
                if (q >= n)
                    break;
                string name = new string(key);
                int start = q + 1;
                if (t.Table.ContainsKey(name))
                    t.Duplicates++;
                else
                {
                    int end = start;
                    while (end < n && (byte)u[end] != (byte)'"' && end - start < MaxTextLength)
                        end++;
                    t.Table[name] = new string(u, start, end - start);
                    t.Keys.Add(name);
                }
                p = start;
            }
            return t;
        }

        static byte LowerByte(char c)
        {
            byte b = (byte)c;
            if (b >= (byte)'A' && b <= (byte)'Z')
                b = (byte)(b + 32);
            return b;
        }
    }
}
