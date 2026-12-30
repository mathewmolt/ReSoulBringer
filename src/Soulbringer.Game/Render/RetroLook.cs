// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Render
{
    // NF-030 "Retro look": the 3D view rendered at an original-era height (480 by default; Hor+ width, so the
    // aspect stays the window's) and scaled up with point sampling, optionally quantised to the original's 16-bit
    // RGB565 back buffer with a 4x4 ordered dither. The original opened 640x480x16 (sys_startup_init 0x67c580:
    // crt_find_display_mode(640, 480, 16)), kept D3DRENDERSTATE_DITHERENABLE on (d3d_device_reset_default_states
    // 0x1000be60) and never enabled antialiasing. The host-free maths lives here; the MonoGame pass is
    // Platform.MonoGame/RetroLookPass.cs. Off by default; with it off nothing changes.
    public static class RetroLook
    {
        public const int DefaultHeight = 480;
        // The heights the options menu and the console cycle through: the original's mode3 / mode4 / mode5
        // (console_exec_game_command 0x496ea8: 640x480, 800x600, 1280x1024).
        public static readonly int[] Heights = { 480, 600, 1024 };

        // The low-resolution target for a view of viewWidth x viewHeight: height min(viewHeight, height), width
        // scaled by the same factor (rounded, at least 1). A view already at or below the height is left as is.
        public static void TargetSize(int viewWidth, int viewHeight, int height, out int width, out int targetHeight)
        {
            if (viewWidth <= 0 || viewHeight <= 0)
            {
                width = Math.Max(1, viewWidth);
                targetHeight = Math.Max(1, viewHeight);
                return;
            }
            if (height <= 0 || viewHeight <= height)
            {
                width = viewWidth;
                targetHeight = viewHeight;
                return;
            }
            targetHeight = height;
            width = Math.Max(1, (int)Math.Round((double)viewWidth * height / viewHeight));
        }

        // The classic 4x4 Bayer matrix (0..15), row-major.
        public static readonly int[] Bayer4 = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        // The ordered-dither offset added before rounding to a channel of `levels` steps (31 for RGB565 red and
        // blue, 63 for green), in 0..1 colour units: (b - 7.5) / 16 of one step, so the rounding error is spread
        // evenly over the 4x4 tile.
        public static float DitherOffset(int x, int y, int levels)
        {
            int b = Bayer4[(y & 3) * 4 + (x & 3)];
            return (b - 7.5f) / 16.0f / levels;
        }

        // Reference quantisation of one 0..1 channel to `levels` steps with the dither at pixel (x, y); what the GPU
        // pass approximates with 8-bit blending into an RGB565 target.
        public static float Quantise(float v, int x, int y, int levels, bool dither)
        {
            float d = dither ? DitherOffset(x, y, levels) : 0.0f;
            float q = (float)Math.Round(Math.Clamp(v + d, 0.0f, 1.0f) * levels, MidpointRounding.AwayFromZero);
            return q / levels;
        }

        // The next height in Heights after `height` (wrapping), for the menu / console cycle.
        public static int NextHeight(int height)
        {
            int i = Array.IndexOf(Heights, height);
            return Heights[(i + 1) % Heights.Length];
        }
    }
}
