// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // A SETUP or VIG block of a script file. A VIG's trigger condition is the words after its name
    // (`VIG ErivFerryVig !gd_PLAYED_INTRO && gg_PLAY_INTRO`); a vignette without a condition word never fires on its
    // own and only runs through RunS. was: the interpreter's script node (+0 file, +4 kind, +8 name, +0xc lines,
    // +0x10 condition, +0x14 next), script_interp_add_script_node (0x604fd0)
    public class ScriptBlock
    {
        public string File;            // the .s file it came from (LoadScript / UnloadScript / map unload match on it)
        public ScriptBlockKind Kind;
        public string Name;            // "setup" for a SETUP block
        public List<string> Condition; // raw condition words; null when none
        public ScriptExpr Trigger;     // parsed Condition; null when none
        public List<ScriptLine> Lines = new List<ScriptLine>();
        public int Line;               // line number of the VIG/SETUP keyword

        public override string ToString()
        {
            return Kind + " " + Name + " (" + File + ":" + Line + ")";
        }
    }
}
