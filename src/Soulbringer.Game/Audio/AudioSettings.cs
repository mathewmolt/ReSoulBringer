// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // Options-screen volumes on the original's 0..10 scale (both start at 10).
    // was: ui_options_poll_input_and_dispatch (0x448260) sliders VOL_A 0x6b86c0 (music), VOL_B 0x6b86bc (effects)
    public class AudioSettings
    {
        public const float Max = 10.0f;
        public float Music = 10.0f;
        public float Effects = 10.0f;
        public bool OriginalMissingMusic;   // OB-026 off: the three misplaced tracks stay silent

        public float MusicGain()
        {
            return Clamp(Music) / Max;
        }

        public float EffectsGain()
        {
            return Clamp(Effects) / Max;
        }

        static float Clamp(float v)
        {
            if (v < 0)
                return 0;
            if (v > Max)
                return Max;
            return v;
        }
    }
}
