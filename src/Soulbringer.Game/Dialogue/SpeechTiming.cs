// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Dialogue
{
    // How long speech pages and subtitles stay up (all in milliseconds, the original's GetTickCount/timeGetTime).
    public static class SpeechTiming
    {
        public const int MsPerCharacter = 60;
        public const int MinSpeechMs = 3000;      // a page without a voice clip
        public const int MinSubtitleMs = 4000;    // EpiText subtitle page
        public const double VoiceBytesPerSecond = 44100.0;   // was: (filelength - 0x2c) * 1000 * (1/44100) (0x367aba8)

        // Speech pages without a wav and the first subtitle page. was: 0x367ab88.. / 0x3697fe0..
        static readonly double[] Factors = { 0.7, 1.0, 1.5, 1000.0 };
        // Later subtitle pages: the original's table here runs the other way (0x369b8a0..): Low 1.5, High 0.7.
        static readonly double[] SubtitlePageFactors = { 1.5, 1.0, 0.7, 1000.0 };

        public static double Factor(TextDelay d)
        {
            int i = (int)d;
            return i >= 0 && i < 4 ? Factors[i] : 1.0;
        }

        // Duration of a voice clip from its sample data size (the game assumes 22050 Hz 16-bit mono, as shipped).
        // was: snd_get_speech_file_duration_ms (0x451464)
        public static uint VoiceMs(long dataBytes)
        {
            return (uint)(dataBytes * 1000 * (1.0 / VoiceBytesPerSecond));
        }

        // A page with no clip: max(characters * 60, 3000) * factor. (The original reads the length of the page
        // shown when the timing starts.)
        public static uint EstimateMs(int pageLength, TextDelay d)
        {
            int n = pageLength * MsPerCharacter;
            if (n < MinSpeechMs)
                n = MinSpeechMs;
            return (uint)(n * Factor(d));
        }

        // EpiText subtitle: max(4000, characters * 60) * factor. was: gfx_subtitle_show_script_text (0x5f4be4),
        // gfx_subtitle_update_and_draw (0x608240)
        public static int SubtitleMs(int pageLength, TextDelay d, bool firstPage)
        {
            int n = pageLength * MsPerCharacter;
            if (n < MinSubtitleMs)
                n = MinSubtitleMs;
            int i = (int)d;
            double f = firstPage ? Factor(d) : (i >= 0 && i < 4 ? SubtitlePageFactors[i] : 1.0);
            return (int)(n * f);
        }
    }
}
