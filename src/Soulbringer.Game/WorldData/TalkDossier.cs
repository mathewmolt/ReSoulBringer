// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // What happens when the hero clicks (or presses E on) a character: the VIG whose condition holds
    // MSG-i<ID>, the lines it may say (with the conditions choosing between them) and its side effects.
    public class TalkDossier
    {
        public string Vig;
        public string Where;
        public string Trigger;
        public bool Letterbox;
        public List<DialogueLine> Lines = new List<DialogueLine>();
        public List<string> Choices = new List<string>();   // addchoice keys (dialogue menu)
        public List<string> Shop = new List<string>();      // ShopPanel / Stock lines
        public List<string> Rewards = new List<string>();   // Gold+ / Gold- / AwardOb / AwardEP
        public List<string> Identify = new List<string>();  // Identify / ChangeProfileToIdentified
        public List<string> FlagsSet = new List<string>();
        public List<string> Quest = new List<string>();     // QLAdd / QLRemove keys with text
        public List<string> Behaviour = new List<string>(); // controls given after talking (Wander, RunS ...Orders)
    }
}
