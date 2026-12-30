// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Dialogue;

namespace Soulbringer.Scripting
{
    // getchoice: until the player picks; the pick becomes CHOICE. was: get_choice in 0x5eb490
    public class ChoiceWait : ScriptWait
    {
        public DialogueSystem Dialogue;

        public override bool Interactive { get { return true; } }

        public override bool Done(ScriptEngine engine)
        {
            if (Dialogue.Choosing && !engine.Skipping)
                return false;
            engine.Choice = engine.Skipping ? 0 : Dialogue.Choice;
            return true;
        }
    }
}
