// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.Combat
{
    // A one-shot event of ai_state_fire_timer_threshold_events (ai 0x1002cfc0), handed to the world (ScriptWorld.TickKrakens).
    public enum KrakenEventKind
    {
        Spit,           // state 9, frame 50: spell 0x148 from each tentacle tip at the target +-35
        Strike,         // state 8, frame 110: the struck tentacle's tip: sound 747, hits on the target near it
        Ring            // state 6, frames 70/85/100: spell 0x149 from each tip, outwards
    }
}
