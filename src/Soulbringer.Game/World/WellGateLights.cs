// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Scripting;

namespace Soulbringer.World
{
    // NF-043 (docs/new-features.md): once Skorn is dead, white fire marks the four gates of the Well of Souls (wsoul)
    // that lead back up, as wsoul1.s UpdateLights marks the ways down. The original lights nothing there. The block is
    // added to the parsed wsoul.s; the file is not changed.
    public static class WellGateLights
    {
        public const string Vig = "NF043_WellGateLights";
        static readonly string[] Gates = { "WS_A_RW", "WS_B_RW", "WS_C_RW", "WS_D_RW" };   // tele.dat of wsoul

        // Returns whether the block was added to `file`.
        public static bool AddTo(bool off, ScriptFile file)
        {
            if (off || file == null || !string.Equals(file.Name, "wsoul.s", StringComparison.OrdinalIgnoreCase)
                || file.Find(Vig) != null)
                return false;
            string text = "VIG " + Vig + " FIVESEC && mj_DEFEAT_SKORN\r";
            foreach (string gate in Gates)
                text += "FX_WhiteFireGlow " + gate + "\r";
            List<ScriptBlock> blocks = ScriptFile.Parse(text + "END\r", file.Name).Blocks;
            file.Blocks.AddRange(blocks);
            return true;
        }
    }
}
