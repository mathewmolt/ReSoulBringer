// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Character
{
    // Measures the ground speed of a looping gait (e.g. walkr then <flip>walkr) the way ai.dll plays it:
    // each clip lasts (FrameCount - 1) frames at 120 frames/s x rate, its root delta (channels 0 and 2) is
    // rotated by the heading and added to the position, and at the clip end its heading channel (1) is added
    // to the heading. Used to derive walk/run speeds for the movement spec; see docs/mechanics/animation.md.
    // was: ai_obj_advance_anim_and_root_motion (ai 0x10053f00), ai_obj_select_next_motion (ai 0x10055440)
    public static class GaitMeasure
    {
        public const double FramesPerSecond = 120.0;

        // Net speed in world units per second at rate 1.0 and actor scale 1.0, over `steps` clips
        // played in a cycle (the net displacement divided by the total time).
        public static double Speed(MotionClip[] cycle, int steps)
        {
            double h = 0, x = 0, y = 0;
            int frames = 0;
            for (int i = 0; i < steps; i++)
            {
                MotionClip c = cycle[i % cycle.Length];
                int last = (c.FrameCount - 1) * 3;
                double dx = c.Root[last] - c.Root[0];
                double dz = c.Root[last + 2] - c.Root[2];
                double s = Math.Sin(h);
                double co = Math.Cos(h);
                x += dx * s - dz * co;
                y += dz * s + dx * co;
                h += c.Root[last + 1];
                frames += c.FrameCount - 1;
            }
            return Math.Sqrt(x * x + y * y) / frames * FramesPerSecond;
        }

        // Playback rate from the actor's Speed attribute (GameObj attr[6]) and the crowd speed scale
        // (1.0, 0.85 or 1.15): (speed * 0.1 * 0.75 + 0.25) * scale below 10, else scale; at most 2.0.
        // was: ai_obj_advance_anim_and_root_motion (ai 0x10053f00), obj_get_attr6_of_record_stdcall (0x533590)
        public static float Rate(int speedAttribute, float speedScale)
        {
            float rate;
            if (speedAttribute < 10)
                rate = (speedAttribute * 0.1f * 0.75f + 0.25f) * speedScale;
            else
                rate = speedScale;
            if (rate > 2.0f)
                rate = 2.0f;
            return rate;
        }
    }
}
