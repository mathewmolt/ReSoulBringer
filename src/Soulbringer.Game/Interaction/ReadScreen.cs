// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;

namespace Soulbringer.Interaction
{
    // The script hook of the item info ("read") screen. was: ui_show_item_read_screen (0x62fe14): every time the
    // screen opens on an item, unless a shop is trading (0x1e4ae6c), the item's template name (stricmp) picks a
    // level-script vignette, run at once whatever its trigger says (script_run_named_script 0x5f483c, kind 3 VIG,
    // force 1 -> script_run_node_frame 0x618fe0):
    //   contract    -> ReadAboutContract (common.s: QLAdd ql024 unless gt_READ_ASSASSIN_DOC or f_ASH_WARNED)
    //   flutescroll -> ReadAboutFlute    (common.s: with dummyflute in the pack, swap it for flute, once)
    // The vignettes guard their own repeats; the screen runs them on every opening.
    public static class ReadScreen
    {
        public static string VignetteFor(string template)
        {
            if (string.Equals(template, "contract", StringComparison.OrdinalIgnoreCase))
                return "ReadAboutContract";
            if (string.Equals(template, "flutescroll", StringComparison.OrdinalIgnoreCase))
                return "ReadAboutFlute";
            return null;
        }

        // True when a vignette ran. Not called by the shop's info screen (the 0x1e4ae6c gate).
        public static bool Open(PlaySession s, Item item)
        {
            if (s == null || s.Script == null || item == null || item.Def == null)
                return false;
            string name = VignetteFor(item.Def.Name);
            if (name == null)
                return false;
            ScriptBlock b = s.Script.Engine.FindVig(name);
            if (b == null)
                return false;
            // script_run_node_frame runs the node to its end now, beside any vignette that is waiting
            s.Script.Engine.RunNotification(b);
            return true;
        }
    }
}
