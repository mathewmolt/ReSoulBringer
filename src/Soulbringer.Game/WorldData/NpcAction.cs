// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.WorldData
{
    // One script command acting on a character, with where and when it runs and, for commands naming a
    // script position, where that position is on the map.
    public class NpcAction
    {
        public string Kind;       // place | remove | wander | walk | patrol-step | idle-capture | capture | on-sight | attack | provoked | filter | look | sequence | other
        public string Command;    // the raw line
        public string Where;      // file:line block
        public string Trigger;    // condition of the block the walk started from ("SETUP", "MSG-iX", ...)
        public string Guard;
        public string Via;
        public string Point;      // position name the command uses, if any
        public int[] Pos;         // x, y of that point (world units) or null when unresolved / none
    }
}
