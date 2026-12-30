// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // Text on the inventory and item info screens. The original draws it in the HUD default font (5pxy, the yellow
    // 5-pixel font it picks below 800 pixels wide: ui_init_fonts_and_conv_widgets 0x67f950), glyph colours as drawn
    // (no tint), at 640x480 pixel size: that is the default (decided 2026-10-22). Vector = true switches back
    // to the Cinzel path (UiDrawKind.Text) with the given sizes and colours (docs/mechanics/inventory.md 4).
    public static class InvText
    {
        public static bool Vector = false;

        // The bitmap font as a measurer for the line fitting (size is ignored: one pixel size).
        class BitmapMeasure : IUiVectorFont
        {
            public UiFont Font;
            public float Measure(string text, float size)
            {
                return Font.Measure(text, 1f);
            }
        }

        static UiFont Bitmap(UiFonts fonts)
        {
            UiFont f = Vector || fonts == null ? null : fonts.Get(UiFonts.Hud);
            if (f != null)
                f.UnpairedGap = 1;   // digits have no kerning pairs: the original's 1-pixel gap
            return f;
        }

        // The measurer matching Draw.
        public static IUiVectorFont Measurer(UiFonts fonts)
        {
            UiFont f = Bitmap(fonts);
            if (f == null)
                return fonts != null ? fonts.Vector : null;
            BitmapMeasure m = new BitmapMeasure();
            m.Font = f;
            return m;
        }

        // Line height in virtual pixels for a vector size.
        public static float LineHeight(UiFonts fonts, float size)
        {
            UiFont f = Bitmap(fonts);
            return f != null ? f.LineHeight : size;
        }

        // Keep Draw's alignment and bitmap pen rounding; pad only the visible name, not its layout slot.
        public static void DrawTooltip(UiDrawList list, UiFonts fonts, string s, float size, UiRect r, Color32 c)
        {
            if (string.IsNullOrEmpty(s))
                return;
            IUiVectorFont measure = Measurer(fonts);
            if (measure != null)
            {
                float width = measure.Measure(s, size);
                float height = LineHeight(fonts, size);
                float x = r.X0 + (r.Width - width) * 0.5f;
                float y = r.Y0 + (r.Height - height) * 0.5f;
                if (Bitmap(fonts) != null)
                {
                    x = (float)System.Math.Floor(x);
                    y = (float)System.Math.Floor(y);
                }
                list.TooltipBackdrop(new UiRect(x, y, x + width, y + height));
            }
            Draw(list, fonts, s, size, r, c, UiAlign.Centre);
        }

        public static void Draw(UiDrawList list, UiFonts fonts, string s, float size, UiRect r, Color32 c, UiAlign align)
        {
            UiFont f = Bitmap(fonts);
            if (f == null)
            {
                list.Text(s, size, r, c, align);
                return;
            }
            float w = f.Measure(s, 1f);
            float x = align == UiAlign.Left ? r.X0 : align == UiAlign.Right ? r.X1 - w : r.X0 + (r.Width - w) * 0.5f;
            float y = r.Y0 + (r.Y1 - r.Y0 - f.LineHeight) * 0.5f;
            f.Draw(list, s, x, y, new Color32(255, 255, 255, 255));
        }
    }
}
