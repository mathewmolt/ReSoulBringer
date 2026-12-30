// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Gfx
{
    // Prepare imported straight-alpha UI pixels before GPU filtering. Keep the correction
    // at load time so existing imports work and the shipped source files stay untouched.
    public static class UiSpritePixels
    {
        public static void Prepare(byte[] rgba)
        {
            for (int i = 0; i < rgba.Length; i += 4)
            {
                int alpha = rgba[i + 3];
                for (int c = 0; c < 3; c++)
                    rgba[i + c] = (byte)((rgba[i + c] * alpha + 127) / 255);
            }
        }
    }
}
