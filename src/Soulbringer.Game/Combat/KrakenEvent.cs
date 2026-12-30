// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.Combat
{
    // One event the kraken controller fired this tick (KrakenController.Events).
    public class KrakenEvent
    {
        public KrakenEventKind Kind;
        public int Tentacle;            // Strike: the struck tentacle (Sector)
        public double RingAngle;        // Ring: the start angle (0.1 / 0.22 / 0.34) added to i * 0.785315
        public double RingDistance;     // Ring: how far out the spells aim (1000 / 1100 / 1200)
    }
}
