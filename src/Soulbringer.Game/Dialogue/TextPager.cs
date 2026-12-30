// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Dialogue
{
    // Splits a long script text into pages of at most MaxChunk (+10) characters, as the conversation and
    // subtitle widgets do: break after the last '.' before the limit, else after ',', '?' or '!', else at the
    // last space; trailing spaces trimmed. The rest of the text fits (or is less than 10 over): take it all.
    // was: gfx_object_take_next_text_chunk (0x621af4)
    public static class TextPager
    {
        public const int MaxChunk = 200;   // GfxObject +0x7c (gfx_object_init_defaults, gfx_subtitle_setup)

        // The next page starting at pos (advanced past it); null when no text remains.
        public static string Next(string src, ref int pos, int maxChunk)
        {
            if (src == null || pos < 0)
                return null;
            int start = pos;
            int limit = start + maxChunk;
            int len = src.Length;
            int brk;
            if (limit > len)
                brk = len - 1;
            else
            {
                brk = limit;
                if (len < limit + 10)
                    brk = len - 1;
                int i = Back(src, brk, start, ".");
                if (i >= start)
                    brk = i;
                else
                {
                    i = Back(src, brk, start, ",?!");
                    if (i >= start)
                        brk = i;
                    else
                    {
                        i = Back(src, brk, start, " ");
                        if (i >= start)
                        {
                            // skip the run of spaces before it
                            while (i >= start)
                            {
                                i--;
                                if (i < start || src[i] != ' ')
                                    break;
                            }
                            if (i >= start && src[i] != ' ')
                                brk = i;
                        }
                    }
                }
            }
            if (brk < 0 || brk < start)
            {
                pos = -1;
                return null;
            }
            string chunk = src.Substring(start, brk - start + 1).TrimEnd(' ');
            pos = brk + 1;
            return chunk;
        }

        // Walks back from i to start for any of chars; returns its index or start - 1.
        static int Back(string s, int i, int start, string chars)
        {
            if (i >= s.Length)
                i = s.Length - 1;
            while (i >= start)
            {
                if (chars.IndexOf(s[i]) >= 0)
                    return i;
                i--;
            }
            return start - 1;
        }
    }
}
