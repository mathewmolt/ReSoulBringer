// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.Combat
{
    // The kraken controller's states (ai object +4). Each one plays one TENTACLE clip (KrakenController.ClipIndex).
    // States 0 and 1 are the two rests; 2 and 3 move between them; 4..9 start from rest 1 (8 from rest 0) and fall back
    // to it when their time is up (ai_state_timer_advance ai 0x1002d940).
    public enum KrakenState
    {
        Coiled = 0,     // rest: tentacles raised (tmot8 frame 0)
        Spread = 1,     // rest: tentacles laid out on the sand (tmot8 last frame)
        Coil = 2,       // spread -> coiled (tmot8 backwards)
        Unfurl = 3,     // coiled -> spread (tmot8)
        Sweep = 4,      // tmot12, each tentacle 20 frames after the one before
        Ripple = 5,     // tmot11, tentacles 50 frames apart in the order 0 4 1 5 2 6 3 7
        Ring = 6,       // tmot10; rings of spell 0x149 at frames 70, 85, 100
        Dying = 7,      // tmot9, held at frame 60
        Strike = 8,     // one tentacle slams (tmot3..7 by the choice), its neighbours follow less; hit at frame 110
        Spit = 9        // tmot9; spell 0x148 from every tentacle tip at frame 50
    }
}
