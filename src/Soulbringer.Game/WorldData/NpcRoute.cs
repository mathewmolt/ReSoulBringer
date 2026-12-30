// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // A behaviour program a script gives a character in one go: MoveC / AddControl MoveC waypoints, idle
    // captures, then SequenceLoops (cycle) or SequenceRandomlySelects (pick at random), plus what to switch to
    // on sight of the hero. This is how the original makes people walk patrols and fidget (ai.dll control list).
    public class NpcRoute
    {
        public string Where;
        public string Trigger;
        public string Guard;
        public string Mode = "once";        // once | loop | random
        public List<string> Steps = new List<string>();   // "walk pMG_PAT2 @ 1234,5678", "idle cM_GUARD_STAND1", "wander 4 12"
        public List<int[]> Waypoints = new List<int[]>(); // resolved walk targets in order
        public string OnSight;              // SwitchOnSightOfPlayer action, null = none
    }
}
