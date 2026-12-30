// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // A value that moves linearly to a target over a timer, the original's scripted-transition pattern.
    // Timer counts in units of 33 ticks (33 x 30 ms = 0.99 s), so script durations read as seconds.
    // was: wx_ease in fx_weather_update (0x49bd50); the same code for the fade radii in
    // map_update_vis_cells_and_fade_bounds (0x5438d0) and the wind in misc_move_vec_ease_update (0x560210)
    public class EasedValue
    {
        public const double StepPerTick = 1.0 / 33.0;   // 0x367f848 etc.

        public float Current;
        public float Target;
        public float Timer;

        public void Cue(float target, float duration)
        {
            Target = target;
            Timer = duration;
        }

        public void Set(float value)
        {
            Current = value;
            Target = value;
            Timer = 0;
        }

        // ticks = elapsed time in 30 ms units (g_frame_dt).
        // alwaysCountDown: the fade radii decrement the timer even when current == target; weather skips.
        public void Step(double ticks, bool alwaysCountDown)
        {
            if (Timer > 0)
            {
                if (!alwaysCountDown && Current == Target)
                    return;
                double k = StepPerTick * ticks;
                double f = k / Timer;
                if (f > 1.0)
                    f = 1.0;
                Current = (float)(Current + (Target - Current) * f);
                Timer = (float)(Timer - k);
            }
            else
            {
                Timer = 0;
                Current = Target;
            }
        }
    }
}
