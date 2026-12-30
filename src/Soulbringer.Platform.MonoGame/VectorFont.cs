// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Ui;

namespace Soulbringer.Platform.MonoGame
{
    // The inventory's TrueType font (Cinzel, SIL OFL, Fonts/Cinzel next to the executable) through FontStashSharp.
    // Glyphs are rasterized at the on-screen pixel size (virtual size * VirtualScreen.Scale), so text stays crisp at
    // any window size instead of being an upscaled 640x480 bitmap.
    public class VectorFont : IUiVectorFont
    {
        FontSystem system;
        Dictionary<int, SpriteFontBase> sizes = new Dictionary<int, SpriteFontBase>();

        public static VectorFont Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fonts", "Cinzel", "Cinzel-Bold.ttf");
            if (!File.Exists(path))
                return null;
            VectorFont f = new VectorFont();
            f.system = new FontSystem(new FontSystemSettings { FontResolutionFactor = 1, KernelWidth = 0, KernelHeight = 0 });
            f.system.AddFont(File.ReadAllBytes(path));
            return f;
        }

        public SpriteFontBase At(float pixels)
        {
            int px = Math.Max(4, (int)Math.Round(pixels));
            SpriteFontBase f;
            if (!sizes.TryGetValue(px, out f))
            {
                f = system.GetFont(px);
                sizes[px] = f;
            }
            return f;
        }

        // Measured at a large size and scaled, so layout does not depend on the window size.
        public float Measure(string text, float size)
        {
            if (string.IsNullOrEmpty(text))
                return 0;
            return At(64).MeasureString(text).X * size / 64f;
        }

        // Text in dst (screen px): aligned horizontally, vertically centred on the line box, snapped to pixels, with a
        // dark drop shadow.
        public void Draw(SpriteBatch batch, string text, float pixels, Rectangle dst, Color color, UiAlign align)
        {
            SpriteFontBase f = At(pixels);
            Vector2 m = f.MeasureString(text);
            float x = dst.X;
            if (align == UiAlign.Centre)
                x = dst.X + (dst.Width - m.X) * 0.5f;
            else if (align == UiAlign.Right)
                x = dst.Right - m.X;
            float y = dst.Y + (dst.Height - f.LineHeight) * 0.5f;
            Vector2 at = new Vector2((float)Math.Round(x), (float)Math.Round(y));
            // a one-pixel drop shadow keeps the thin serifs readable over the busy panel art
            float d = Math.Max(1f, (float)Math.Round(pixels / 14f));
            batch.DrawString(f, text, at + new Vector2(d, d), new Color((byte)0, (byte)0, (byte)0, (byte)(color.A * 3 / 4)));
            batch.DrawString(f, text, at, color);
        }
    }
}
