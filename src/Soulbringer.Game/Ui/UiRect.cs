// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // An axis-aligned rectangle in the 640x480 virtual UI space (x1/y1 exclusive).
    public struct UiRect
    {
        public float X0, Y0, X1, Y1;

        public UiRect(float x0, float y0, float x1, float y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }

        public float Width { get { return X1 - X0; } }
        public float Height { get { return Y1 - Y0; } }

        public bool Contains(float x, float y)
        {
            return x >= X0 && x < X1 && y >= Y0 && y < Y1;
        }

        // A rectangle given in the original's 768x512 art space (menu screens, HUD constants), scaled the way
        // the original scales it to a 640x480 screen (x * 640/768, y * 480/512: non-uniform, like the original).
        public static UiRect FromArt(float x0, float y0, float x1, float y1)
        {
            return new UiRect(x0 * ArtScaleX, y0 * ArtScaleY, x1 * ArtScaleX, y1 * ArtScaleY);
        }

        public const float ArtScaleX = 640.0f / 768.0f;
        public const float ArtScaleY = 480.0f / 512.0f;
    }
}
