// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Animation
{
    // Feet follow slopes and steps (docs/mechanics/animation.md A10): the body stays at the actor's ground
    // height; a leg point gets the ground difference under itself, clamped to +-MaxFootMovement (ctype.txt
    // maxfootmovement x actor scale); secondary leg points (knees, hips) get half of it.
    // was: ai_body_compute_joint_positions_on_ground (ai 0x10033f40)
    public static class GroundFit
    {
        public const float MaxFootMovement = 30.0f;

        // Height correction of point class k (TransitionBlend.PointClass) for ground `under` the point and the
        // actor's ground `actor`.
        public static float Lift(int pointClass, float under, float actor, float scale)
        {
            if (pointClass < 0)
                return 0;
            float m = MaxFootMovement * scale;
            float d = Math.Max(-m, Math.Min(m, under - actor));
            return pointClass < 2 ? d : d * 0.5f;
        }
    }
}
