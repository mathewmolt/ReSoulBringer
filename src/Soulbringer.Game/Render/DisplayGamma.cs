// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Render
{
    // The original's brightness keys: F2 darker, F3 brighter (DIK 0x3C / 0x3D through the key map, 0x202f568 /
    // 0x202f569). Each game frame a key is held, the percent 0x6b8574 (starts at 100) moves by 10, with no limit;
    // both held cancel out. The display gamma ramp is then the desktop ramp read at start-up times percent / 100,
    // a negative factor taken as 0 and each entry clamped to 0xffff: a plain brightness scale of the final image,
    // black at 0 and saturating above 100. Not saved anywhere: every start is 100. The rebuild steps once per 30 ms
    // of held time (the original's frame unit) instead of once per drawn frame; the platform layer multiplies the
    // finished frame by Scale.
    // was: input_poll_global_hotkeys (0x58d900), d3d_gamma_ramp_apply_scaled_by_percent (D3d7Lib 0x10007650)
    public class DisplayGamma
    {
        public const int DefaultPercent = 100;   // int 0x6b8574
        public const int Step = 10;
        public const float StepSeconds = 0.03f;

        public int Percent = DefaultPercent;
        float untilNext;
        bool held;

        // Ramp factor: percent * 0.01 (double 0x1001c168); below 0 (0x1001c160) it is 0 (float 0x1001c158).
        public float Scale
        {
            get
            {
                float s = Percent * 0.01f;
                return s >= 0 ? s : 0;
            }
        }

        // Real seconds `dt` with the two keys' held state; a fresh press acts at once. Returns whether Percent changed.
        public bool Update(float dt, bool darker, bool brighter)
        {
            if (!darker && !brighter)
            {
                held = false;
                return false;
            }
            if (!held)
            {
                held = true;
                untilNext = 0;
            }
            else
                untilNext -= dt;
            int before = Percent;
            while (untilNext <= 0)
            {
                if (darker)
                    Percent -= Step;
                if (brighter)
                    Percent += Step;
                untilNext += StepSeconds;
            }
            return Percent != before;
        }
    }
}
