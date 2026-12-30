// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Ui;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // One of the original's bitmap fonts (data/*.fnt, imported to assets/ui/fonts/<name>.json; glyph images on
    // assets/ui/fonts/page78..81.png). Glyphs are drawn 1:1 in the 640x480 virtual space, as the original drew
    // them on a 640x480 screen. was: ui_font_draw_glyph_clipped (0x433714), font_get_glyph_advance (0x6245c4)
    public class UiFont
    {
        public string Name;
        public int LineHeight;
        FontGlyph[] direct = new FontGlyph[512];
        Dictionary<int, int> kerning = new Dictionary<int, int>();

        public UiFont(FontFile file)
        {
            Name = file.Name;
            LineHeight = file.MaxExtent;
            for (int i = 0; i < file.Glyphs.Count; i++)
            {
                FontGlyph g = file.Glyphs[i];
                if (g.Code >= 0 && g.Code < direct.Length && direct[g.Code] == null)
                    direct[g.Code] = g;
            }
            for (int i = 0; i < file.Kerning.Count; i++)
            {
                FontKerning k = file.Kerning[i];
                kerning[k.First * 65536 + k.Second] = k.Adjust;
            }
        }

        public static UiFont Load(string path)
        {
            if (!File.Exists(path))
                return null;
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            FontFile f = JsonSerializer.Deserialize<FontFile>(File.ReadAllText(path), o);
            return new UiFont(f);
        }

        // Unicode -> font code: Latin-1 maps to itself, OE/oe to 338/339; anything else falls back to '?'.
        FontGlyph Glyph(char c)
        {
            int code = c;
            if (code == 0x152) code = 338;
            if (code == 0x153) code = 339;
            if (code < direct.Length && direct[code] != null)
                return direct[code];
            return direct['?'];
        }

        // The gap after a glyph whose pair has no kerning entry. The original's widget text adds 1 then
        // (ui_text_measure_word_width 0x4345a4: "spacing + 1 when no pair"); 0 keeps the older screens' layout.
        public int UnpairedGap;

        int Kern(char a, char b)
        {
            int v;
            if (kerning.TryGetValue(a * 65536 + b, out v))
                return v;
            return UnpairedGap;
        }

        public int Measure(string text)
        {
            return (int)System.Math.Ceiling(Measure(text, 1f));
        }

        public float Measure(string text, float scale)
        {
            float w = 0;
            for (int i = 0; i < text.Length; i++)
            {
                FontGlyph g = Glyph(text[i]);
                if (g == null)
                    continue;
                w += g.Width * scale;
                if (i + 1 < text.Length)
                    w += Kern(text[i], text[i + 1]) * scale;
            }
            return w;
        }

        // Queues the glyph quads of text with its pen at (x, y): y is the top of the line.
        public void Draw(UiDrawList list, string text, float x, float y, Color32 tint)
        {
            Draw(list, text, x, y, tint, 1f);
        }

        // As Draw, with glyphs and advances scaled (rebuild: smaller inventory labels).
        public void Draw(UiDrawList list, string text, float x, float y, Color32 tint, float scale)
        {
            float pen = (float)System.Math.Floor(x);
            float top = (float)System.Math.Floor(y);
            for (int i = 0; i < text.Length; i++)
            {
                FontGlyph g = Glyph(text[i]);
                if (g == null)
                    continue;
                if (g.Page != 0 && g.Width > 0 && g.Height > 0)
                {
                    UiRect dst = new UiRect(pen, top + g.YOffset * scale, pen + g.Width * scale, top + (g.YOffset + g.Height) * scale);
                    list.Image("fonts/page" + g.Page, g.U, g.V, g.Width, g.Height, dst, tint);
                }
                pen += g.Width * scale;
                if (i + 1 < text.Length)
                    pen += Kern(text[i], text[i + 1]) * scale;
            }
        }

        // Centred in r horizontally and vertically (gfx_queue_text_centered_in_rect_cmd).
        public void DrawCentred(UiDrawList list, string text, UiRect r, Color32 tint)
        {
            DrawCentred(list, text, r, tint, 1f);
        }

        public void DrawCentred(UiDrawList list, string text, UiRect r, Color32 tint, float scale)
        {
            float x = r.X0 + (r.Width - Measure(text, scale)) * 0.5f;
            float y = r.Y0 + (r.Height - LineHeight * scale) * 0.5f;
            Draw(list, text, x, y, tint, scale);
        }
    }
}
