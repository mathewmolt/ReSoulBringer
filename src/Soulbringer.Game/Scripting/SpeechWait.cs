// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Dialogue;

namespace Soulbringer.Scripting
{
    // Say / UUSay: while a speech line is up. was: wait_for_speech (0x5eb490)
    public class SpeechWait : ScriptWait
    {
        public DialogueSystem Dialogue;

        public SpeechWait(DialogueSystem d)
        {
            Dialogue = d;
        }

        public override bool Done(ScriptEngine engine)
        {
            return !Dialogue.IsBusy();
        }

        public override void FastForward(ScriptEngine engine)
        {
            Dialogue.StopSpeech();
        }
    }
}
