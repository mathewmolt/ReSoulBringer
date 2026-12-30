// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Animation
{
    // The transition correction (docs/mechanics/animation.md A6): no crossfade; the new clip starts at frame 0
    // and a per-point offset off[i] = old final pose - new first pose fades out as the new clip plays. Leg points
    // consume their offset only as their foot travels through the air, so a planted foot never slides.
    // was: ai_named_resource_bundle_variant_ctor (ai 0x100461f0), ai_wrapper_eval_blend_weight_channel_with_curve
    //      (ai 0x10046a30), ai_motion_bundle_accumulate_track_offset (ai 0x100463f0)
    public class TransitionBlend
    {
        public const float WalkLead = 40.0f;   // leftover offset a walk-type transition may carry (x actor scale)

        public bool Active;
        public float[] Offset = new float[MotionLibrary.HumanoidPoints * 3];
        public float[] Length = new float[MotionLibrary.HumanoidPoints];
        public float Lead;
        // Existing rotation easing for non-staff items; staff points use their original offsets.
        public float[] BladeAxis = new float[2 * 3];
        public float[] BladeAngle = new float[2];

        // Point class of the humanoid skeleton: 18, 20 -> foot 0; 17, 19 -> foot 1; 14, 16, 28 -> 2 (leg 0
        // secondary); 11, 15, 27 -> 3 (leg 1 secondary); every other point -1 (upper body).
        // was: ai_index_map_init_humanoid (ai 0x10044060)
        public static int PointClass(int i)
        {
            switch (i)
            {
                case 18: case 20: return 0;
                case 17: case 19: return 1;
                case 14: case 16: case 28: return 2;
                case 11: case 15: case 27: return 3;
                default: return -1;
            }
        }

        // Weight w of the offset at (fractional) frame f of a clip with n frames. d = the foot track's travel at f,
        // dEnd = at the last frame, l = |offset| of this point, lead = Lead.
        public static float Weight(int pointClass, float f, int n, float d, float dEnd, float l, float lead)
        {
            if (pointClass == -1)
                return Math.Max(0.0f, (n - f - 1) / n);
            float x;
            float wd;
            float part;
            if (l <= 0.01f)
            {
                part = 0;
            }
            else if (dEnd == 0)
            {
                // This foot never lifts in the new clip.
                float r = l - lead;
                if (r <= 0)
                    return pointClass < 2 ? 1.0f : 1.0f - (f / (n - 1)) * 0.5f;
                x = f * r / (n - 1);
                wd = r;
                part = Math.Min(x / l, x / wd);
            }
            else
            {
                x = d;
                wd = dEnd;
                if (dEnd + lead < l)
                {
                    float q = (l - lead) / dEnd;
                    x *= q;
                    wd *= q;
                }
                part = Math.Min(x / l, x / wd);
            }
            if (pointClass >= 2)
                part = (f / (n - 1) + part) * 0.5f;
            float w = 1.0f - part;
            return w < 0 ? 0 : w;
        }
    }
}
