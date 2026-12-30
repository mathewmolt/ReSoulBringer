// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // Splits a script line into words: anything below '!' (0x21) separates, and so does any byte >= 0x80 (the
    // original compares signed chars); a double quote starts or ends a quoted word that keeps its spaces.
    // was: script_split_line_args (0x604650)
    public static class ScriptWords
    {
        static bool Separator(char c)
        {
            return c < (char)0x21 || c >= (char)0x80;
        }

        public static List<string> Split(string s)
        {
            List<string> words = new List<string>();
            int n = s.Length;
            int i = 0;
            bool quoted = false;
            while (i < n && Separator(s[i]) && s[i] != '"')
                i++;
            if (i < n && s[i] == '"')
            {
                quoted = true;
                i++;
            }
            while (i < n)
            {
                int start = i;
                if (quoted)
                {
                    while (i < n && s[i] != '"')
                        i++;
                }
                else
                {
                    while (i < n && s[i] != '"' && !Separator(s[i]))
                        i++;
                }
                words.Add(s.Substring(start, i - start));
                if (i < n && s[i] == '"')
                {
                    quoted = !quoted;
                    i++;
                }
                if (!quoted)
                {
                    while (i < n && Separator(s[i]) && s[i] != '"')
                        i++;
                    if (i < n && s[i] == '"')
                    {
                        quoted = true;
                        i++;
                    }
                }
            }
            return words;
        }
    }
}
