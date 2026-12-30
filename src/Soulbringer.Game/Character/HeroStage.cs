// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Character
{
    // The hero's model stage: the name in g_player_stage_name (0x1e4cfc8), null until SetPCModel and after
    // ClearPCModel. The hero is model slot 0, loaded from data/<stage>/<stage>/ (parts, scaling.dat,
    // proportions.dat) with the hero texture pages tpage55..59 (0x37..0x3b) from data/<stage>/. SetPCModel /
    // ClearPCModel reload both at once (model_set_player_stage_name_and_reload 0x5f7e74 ->
    // model_reload_stage_model_and_tpages 0x5949a0), so the new outfit shows the next frame; a save keeps the name
    // in s_script.sav (save_write_greg_logic_section 0x59dab4) and loading reloads it (save_read_game_file 0x598190).
    // Stages 2..5 ship no tpage59: gfx_tex_try_load (0x492788) then keeps stage 1's page, which none of their parts use.
    public static class HeroStage
    {
        public const string Default = "pcstage1";   // was: string 0x36908ec

        // The stage drawn for a stored name. was: game_get_stage_name (0x616030)
        public static string Name(string stored)
        {
            return string.IsNullOrEmpty(stored) ? Default : stored;
        }

        // The game-relative model directory, lower case as the imported assets are (the original's chdir is
        // case-insensitive): "data/pcstage3b/pcstage3b".
        public static string DataDir(string stored)
        {
            string s = Name(stored).ToLowerInvariant();
            return "data/" + s + "/" + s;
        }

        // SetPCModel keeps the stored name when the new one only differs in case (crt_stricmp) and nothing reloads.
        // was: model_set_player_stage_name_and_reload (0x5f7e74)
        public static bool Same(string a, string b)
        {
            if (a == null || b == null)
                return a == b;
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
