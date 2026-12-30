// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Dialogue;

namespace Soulbringer.Scripting
{
    // UUEpi: while an EpiText subtitle is up.
    public class SubtitleWait : ScriptWait
    {
        public DialogueSystem Dialogue;

        public override bool Done(ScriptEngine engine)
        {
            // UUEpi's loop also breaks on the '.' run-out flag 0x2b92004 (script_handler_profile_quest_epilogue_commands 0x5e9d30)
            return Dialogue.FastSkip || !Dialogue.SubtitleBusy();
        }

        public override void FastForward(ScriptEngine engine)
        {
            Dialogue.HideSubtitle();
        }
    }
}
