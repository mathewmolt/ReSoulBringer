// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Globalization;

namespace Soulbringer.Formats.Map
{
    // <map>.hed: small text header next to the terrain grid (docs/formats/terrain.md).
    // was: map_load_header (0x4c4ba0)
    public class HedFile
    {
        public string MapName;
        public int Width;
        public int Height;
        public int Version;   // .map layout selector; missing = 0

        public static HedFile Parse(string text)
        {
            HedFile h = new HedFile();
            h.MapName = ValueAfter(text, "MAP NAME:", true);
            h.Width = ParseInt(ValueAfter(text, "WIDTH:", false));
            h.Height = ParseInt(ValueAfter(text, "HEIGHT:", false));
            string ver = ValueAfter(text, "VER:", false);
            h.Version = ver == null ? 0 : ParseInt(ver);
            if (h.Width <= 0 || h.Height <= 0)
                throw new FormatException("hed: bad dimensions");
            return h;
        }

        static string ValueAfter(string text, string key, bool restOfLine)
        {
            int i = text.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                return null;
            i += key.Length;
            int end = i;
            while (end < text.Length && text[end] != '\n' && text[end] != '\r' && (restOfLine || text[end] != ' '))
                end++;
            return text.Substring(i, end - i).Trim();
        }

        static int ParseInt(string s)
        {
            if (s == null)
                return 0;
            return int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }
    }
}
