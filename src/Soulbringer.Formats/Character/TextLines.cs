// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Character
{
    // Line/token helpers for the small text formats of the character system (.ty7, .ty9, SET.TY8,
    // scaling.dat, proportions.dat). The original reads them with fscanf, which skips any whitespace.
    public static class TextLines
    {
        // Non-empty trimmed lines; a trailing DOS EOF byte (0x1a) is dropped.
        public static List<string> Split(string text)
        {
            List<string> lines = new List<string>();
            string[] raw = text.Split('\n');
            for (int i = 0; i < raw.Length; i++)
            {
                string s = raw[i].Replace('\r', ' ').Replace('\x1a', ' ').Trim();
                if (s.Length > 0)
                    lines.Add(s);
            }
            return lines;
        }

        // "key=value" -> value; throws when the key does not match.
        public static string Value(string line, string key)
        {
            int eq = line.IndexOf('=');
            if (eq < 0 || !string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("expected '" + key + "=', got '" + line + "'");
            return line.Substring(eq + 1).Trim();
        }

        public static int Int(string s)
        {
            return int.Parse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        public static float Float(string s)
        {
            return float.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // Comma-separated ints ("u,v=86,183,86,144,...").
        public static int[] Ints(string s, int count)
        {
            string[] parts = s.Split(',');
            if (parts.Length != count)
                throw new FormatException("expected " + count + " values, got '" + s + "'");
            int[] r = new int[count];
            for (int i = 0; i < count; i++)
                r[i] = Int(parts[i]);
            return r;
        }

        // Whitespace-separated tokens.
        public static string[] Tokens(string line)
        {
            return line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
