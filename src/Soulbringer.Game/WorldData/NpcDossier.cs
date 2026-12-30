// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // One scripted character of a level: identity (chars.s AddCharacter -> cinfo.dat profile -> cinfo.uni
    // names), where and when it is placed, how it behaves and what it says.
    public class NpcDossier
    {
        public string Id;            // script id (PlaceC / MSG-i<ID>)
        public string Profile;       // cinfo.dat archetype from AddCharacter (null = none: script id is the name)
        public string Name;          // cinfo.uni name (shown once known) ...
        public string Title;         // ... or title ("Brigand", "Madrigal Guard")
        public string Model;
        public string Portrait;
        public string SpeechPrefix;
        public int Hp;
        public string Held;
        public string Macro;         // attack macro of macros.s
        public string Hostility;     // hostile | hostile-when | provoked | friendly | neutral
        public List<string> HostilityWhy = new List<string>();
        public List<NpcAction> Placements = new List<NpcAction>();
        public List<NpcAction> Removals = new List<NpcAction>();
        public List<NpcRoute> Routes = new List<NpcRoute>();
        public List<NpcAction> Actions = new List<NpcAction>();   // every other command naming it (cutscene moves, looks ...)
        public List<TalkDossier> Talk = new List<TalkDossier>();
        public List<string> ProfileChanges = new List<string>();  // ChangeProfile / SwapModel / SetGoodBad lines
    }
}
