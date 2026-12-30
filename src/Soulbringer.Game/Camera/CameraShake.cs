// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Camera
{
    // The drunken camera roll of ale and booze (docs/mechanics/camera.md A9). An intensity that decays linearly; above
    // 2 it rolls the view about the view axis by cos(phase) * min((intensity - 2) * 0.1, 22.5 degrees), the phase
    // turning at 0.015625 rad per 30 ms tick (a 12 s period). The roll follows its goal by the A3 smoothing. The only
    // callers in the original are ale (+1) and ptn_booze (+5); nothing else writes the intensity (the explosion-style
    // positional shake 0x202f864 of gfx_update_camera_view_with_shake 0x67c310 is read but never written).
    // was: gfx_camera_shake_add_and_maybe_apply_sickman (0x47e084), gfx_camera_shake_step (0x44d640),
    //      gfx_camera_smooth_scalar_step (0x454380); state 0x3575f40 / 0x3575f8c / 0x3575f80 / 0x3575f7c
    public class CameraShake
    {
        public const double Decay = 0.004;               // double 0x367a778, intensity per tick
        public const float Threshold = 2.0f;             // float 0x367a788: no roll at or below
        public const double Scale = 0.1;                 // double 0x367a7a0
        public const double PhaseRate = 0.015625;        // double 0x367a798, rad per tick
        public const double MaxRoll = 0.392657475;       // doubles 0x367a7a8 / 0x367a7b0 / 0x367a7b8 (22.5 degrees)
        public const float SickmanAbove = 5.0f;          // float 0x367d318: a total above this may make the hero sick
        public const float RollFraction = 0.1f;          // 0x6b812c, the A3 smoothing fraction per tick
        public const double RollSnap = 0.001;            // double 0x367adc8
        public const float TickSeconds = 0.03f;          // g_frame_dt unit

        public float Intensity;      // 0x3575f40 (saved in the misc section)
        public float Phase;          // 0x3575f8c (saved in the misc section)
        public float RollGoal;       // 0x3575f80
        public float Roll;           // 0x3575f7c: radians about the view axis

        // Adds to the intensity. When the new total is above 5, one rand() (0..32767) decides: trunc(rand * 2 / 32768)
        // != 0 (half the time) returns true, and the caller applies the SICKMAN special to the hero.
        public bool Add(int amount, Func<int> rand)
        {
            float sum = amount + Intensity;
            Intensity = sum;
            if (!(sum <= SickmanAbove))
                return (int)(rand() * 2.0f * (1.0f / 32768.0f)) != 0;
            return false;
        }

        // One frame of `ticks` 30 ms ticks, in the original's order: the roll moves toward the goal of the last frame,
        // then (only while the intensity is not 0) the shake step decays it and sets the new goal.
        public void Tick(float ticks)
        {
            SmoothRoll(ticks);
            if (Intensity != 0)
                Step(ticks);
        }

        // was: gfx_camera_shake_step (0x44d640)
        public void Step(float ticks)
        {
            double v = Intensity - Decay * ticks;
            Intensity = (float)v;
            if (0.0 > v)
            {
                Intensity = 0;
                v = 0;
            }
            double w = v - Threshold;
            if (0.0 > w)
                w = 0;
            w *= Scale;
            Phase = (float)(ticks * PhaseRate + Phase);
            if (MaxRoll >= w && 0.0 > w)
                w = 0;
            else if (!(MaxRoll >= w))
                w = MaxRoll;
            RollGoal = (float)(Math.Cos(Phase) * w);
        }

        // was: gfx_camera_smooth_scalar_step (0x454380): k = min(ticks * 0.1, 1); snaps when within 0.001.
        public void SmoothRoll(float ticks)
        {
            float k = ticks * RollFraction;
            if (!(1.0f >= k))
                k = 1.0f;
            float stepped = (RollGoal - Roll) * k + Roll;
            Roll = stepped;
            if (!(Math.Abs(stepped - RollGoal) >= RollSnap))
                Roll = RollGoal;
        }

        // misc_reset_camera_fade_state (0x455eb0) zeroes the intensity; gfx_camera_reset (0x689bc0) the roll.
        public void Reset()
        {
            Intensity = 0;
            Roll = RollGoal = 0;
        }
    }
}
