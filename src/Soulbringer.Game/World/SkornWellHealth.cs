// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Scripting;

namespace Soulbringer.World
{
    // NF-044 (docs/new-features.md): Skorn has his full health again when he waits in the Well of Souls (wsoul). In the
    // original he keeps what he fled the Palace with (under 1000 of 3750; 1250 with OB-031). One line is added to the
    // parsed wsoul.s, after the SETUP line that places him there, once; the file is not changed.
    public static class SkornWellHealth
    {
        static readonly string[] Placed = { "PlaceC", "SKORN", "pSKORN" };

        // Returns whether the line was added to `file`.
        public static bool AddTo(bool off, ScriptFile file)
        {
            if (off || file == null || !string.Equals(file.Name, "wsoul.s", StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (ScriptBlock b in file.Blocks)
            {
                if (b.Kind != ScriptBlockKind.Setup)
                    continue;
                for (int i = 0; i < b.Lines.Count; i++)
                {
                    if (!Is(b.Lines[i], Placed))
                        continue;
                    ScriptLine heal = new ScriptLine();
                    heal.Number = b.Lines[i].Number;
                    heal.Words = new string[] { "HealCharacter", "SKORN" };
                    if (i + 1 < b.Lines.Count && Is(b.Lines[i + 1], heal.Words))
                        return false;
                    b.Lines.Insert(i + 1, heal);
                    return true;
                }
            }
            return false;
        }

        static bool Is(ScriptLine line, string[] words)
        {
            if (line.Words.Length != words.Length)
                return false;
            for (int i = 0; i < words.Length; i++)
                if (!string.Equals(line.Words[i], words[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }
    }
}
