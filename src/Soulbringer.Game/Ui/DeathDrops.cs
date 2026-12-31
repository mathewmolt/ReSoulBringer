// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;

namespace Soulbringer.Ui
{
    // When the game is lost, red drops run down the picture, each column at its own speed, and leave it tinted red.
    // docs/mechanics/combat-melee.md A6.
    // was: ui_death_screen_update (0x456650) state 3, gfx_generate_smoothed_noise_table_640 (0x4573b0)
    // Rebuild (the user's choice): they run at once, not after the click, and the red stays; the black drops that follow in
    // the original (state 4, 0x456df0) are left out.
    public class DeathDrops
    {
        public const int Levels = 640;                  // the table; 639 of them are drawn
        public const int Columns = 639;                 // 0x27f
        public const double RatePerTick = 1.0 / 300.0;  // double 0x367af90
        const int SmoothingPasses = 3;

        public float[] Level = new float[Levels];       // 0x3557bb0: 0 nothing .. 1 all the way down
        public float[] Rate = new float[Levels];        // 0x35585b0: 4 .. 14, neighbours alike
        public bool Shown;

        public void Start(CrtRandom rand)
        {
            Shown = true;
            Roll(rand);
        }

        public void Stop()
        {
            Shown = false;
        }

        public void Tick(float ticks)
        {
            if (!Shown)
                return;
            for (int i = 0; i < Levels; i++)
            {
                Level[i] = (float)(Level[i] + Rate[i] * RatePerTick * ticks);
                if (Level[i] > 1.0f)
                    Level[i] = 1.0f;
            }
        }

        // Every column at the top with a new speed: random, then smoothed over the neighbours. The filter reads zero past
        // both ends, so the outermost drops are the slowest, as in the original.
        void Roll(CrtRandom rand)
        {
            for (int i = 0; i < Levels; i++)
            {
                Level[i] = 0;
                Rate[i] = (float)(((int)(rand.Next() * 1000.0f / 32768.0f) + 400) * 0.01);
            }
            float[] temp = new float[Levels];
            for (int pass = 0; pass < SmoothingPasses; pass++)
            {
                Smooth(Rate, temp);
                Smooth(temp, Rate);
            }
        }

        static void Smooth(float[] from, float[] to)
        {
            for (int i = 1; i < Levels - 1; i++)
                to[i] = from[i - 1] * 0.25f + from[i + 1] * 0.25f + from[i] * 0.5f;
        }

        // Column i on a picture of this size: its left and right edge, where it begins (under the letterbox bar, if there
        // is one) and how far down its drop has come.
        public void Column(int i, int width, int height, bool letterbox, out int x0, out int x1, out int top, out int bottom)
        {
            int bar = letterbox ? height / 8 : 0;
            x0 = width * i / Columns;
            x1 = width * (i + 1) / Columns;
            top = bar;
            bottom = top + (int)(Level[i] * (height - 2 * bar));
        }
    }
}
