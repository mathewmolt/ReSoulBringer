// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Fx;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // The ball of a blade chain's special: it flies to its goal, strikes the first person it meets and comes back.
    public class ThrownChain
    {
        public const float FlightTime = 70;    // 30 ms units for the way out, and again for the way back

        public MagicProjectile Ball;
        public FxParticle Head;
        public bool Returning;
        public float Timer = FlightTime;

        public bool Blue { get { return Ball.ActionId == ItemSpecials.BlueChain; } }
        public int Damage { get { return Blue ? 100 : 50; } }
    }
}
