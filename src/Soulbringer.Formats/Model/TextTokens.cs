// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Model
{
    // Whitespace/comma separated token stream over the original's fscanf-style text files (.ob, .col).
    // The original reads these with fixed fscanf formats; a lenient token reader accepts the same files.
    public class TextTokens
    {
        List<string> tokens = new List<string>();
        List<int> lines = new List<int>();
        int position;
        public string Source;

        public TextTokens(string text, string source)
        {
            Source = source;
            int start = -1;
            int line = 1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool separator = i == text.Length || text[i] == ' ' || text[i] == '\t' || text[i] == '\r' ||
                                 text[i] == '\n' || text[i] == ',';
                if (separator)
                {
                    if (start >= 0)
                    {
                        tokens.Add(text.Substring(start, i - start));
                        lines.Add(line);
                    }
                    start = -1;
                    if (i < text.Length && text[i] == '\n')
                        line++;
                }
                else if (start < 0)
                {
                    start = i;
                }
            }
        }

        // True when the next token is an integer on the line directly after the last consumed token (no blank
        // line between). Used for the optional trailing value of a few records.
        public bool NextIntOnFollowingLine()
        {
            if (position == 0 || position >= tokens.Count || lines[position] != lines[position - 1] + 1)
                return false;
            int v;
            return int.TryParse(tokens[position], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v);
        }

        public bool AtEnd()
        {
            return position >= tokens.Count;
        }

        public string Peek()
        {
            return position < tokens.Count ? tokens[position] : null;
        }

        public string Next()
        {
            if (position >= tokens.Count)
                throw new FormatException(Source + ": unexpected end of file");
            return tokens[position++];
        }

        // Consumes a keyword token (compared case-insensitively, like the original's stricmp uses).
        public void Expect(string keyword)
        {
            string t = Next();
            if (!string.Equals(t, keyword, StringComparison.OrdinalIgnoreCase))
                throw new FormatException(Source + ": expected '" + keyword + "' but found '" + t + "' (token " + (position - 1) + ")");
        }

        public int NextInt()
        {
            string t = Next();
            int v;
            if (!int.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v))
                throw new FormatException(Source + ": expected an integer but found '" + t + "' (token " + (position - 1) + ")");
            return v;
        }

        public float NextFloat()
        {
            string t = Next();
            float v;
            if (!float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new FormatException(Source + ": expected a number but found '" + t + "' (token " + (position - 1) + ")");
            return v;
        }
    }
}
