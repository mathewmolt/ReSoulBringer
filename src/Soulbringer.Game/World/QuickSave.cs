// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Play;
using Soulbringer.Ui;

namespace Soulbringer.World
{
    // F6 quicksave / F9 quickload (rebuild feature NF-013; the original has none: its F5 / F6 open the save / load
    // screens, hud_process_button_and_hotkey_input 0x4204f0). Hotkeys work under the same gate as the original's
    // in-game screen keys: only in the game screen (not in a menu or while typing a save name) and not while a
    // vignette runs (0x35767e4, gfx_refresh_player_effect 0x420490), i.e. no cutscene or scripted talk.
    public static class QuickSave
    {
        public const string Saved = "Quicksave";
        public const string Missing = "No quicksave";

        public static bool Allowed(PlaySession play, UiFlow flow)
        {
            if (flow != null && (flow.Screen != UiScreen.Game || flow.IsEditingSaveName()))
                return false;
            // nor while a level switch (a door, a teleport or a loaded save) waits for the host: the hero is between levels
            if (play.PendingLevel != null)
                return false;
            // on the death screen F9 works (F6 gives SaveBlock's reason)
            return play.Script == null || play.Script.DeathScreen != 0 || !play.Script.InputLocked();
        }

        // F6: overwrites the quick slot; returns the message to post (null = blocked, nothing done).
        public static string Save(SaveService saves, PlaySession play, UiFlow flow)
        {
            if (!Allowed(play, flow))
                return null;
            string why = SaveBlock.Reason(play);   // NF-037: not in a fight
            if (why != null)
                return why;
            string error;
            return saves.QuickSave(play, out error) ? Saved : error;
        }

        // F9: the quick slot's state, or null with `message` (Missing, an error, or null when blocked).
        public static WorldState Load(SaveService saves, PlaySession play, UiFlow flow, out string message)
        {
            message = null;
            if (!Allowed(play, flow))
                return null;
            int slot = saves.QuickSlot();
            if (slot < 0)
            {
                message = Missing;
                return null;
            }
            return saves.Load(play.Files, play.Items, slot, out message);
        }
    }
}
