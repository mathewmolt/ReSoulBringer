// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Actors
{
    // Movement keys sampled once per tick: Forward/Right in -1..1 (W - S, D - A).
    public struct MoveInput
    {
        public float Forward;
        public float Right;
        public bool Run;
        public bool RejectCollision; // go-to tasks reject a blocked step instead of sliding
        // Distance to the point a go-to task steers at (0 = none, keyboard). The mover keeps that point outside
        // its turning circle, so a fixed turn rate can never orbit a close goal (PlayerMover.Tick).
        public float GoalDistance;
    }
}
