// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Ui;

namespace Soulbringer.Dialogue
{
    // Text widget layout: picks a wrap width, then places the block by an anchor mode.
    // was: ui_widget_refresh_layout (0x411634), ui_widget_compute_anchor_offset (0x621774)
    public static class TextLayout
    {
        public const int Candidates = 6;   // GfxObject +0x1c8

        // Anchor modes (GfxObject +0x70): where the anchor point sits on the block.
        public const int AnchorCentre = 1;
        public const int AnchorBottomCentre = 2;
        public const int AnchorLeftMiddle = 3;
        public const int AnchorRightMiddle = 4;
        public const int AnchorTopLeft = 6;

        // Aspect mode (GfxObject +0x58 = 1): of the wrap widths maxWord .. min(total, rect width) in 6 steps,
        // the one whose integer width/height is closest to targetAspect, among those that fit the rect.
        public static TextBlock Layout(UiFont font, string text, float rectX0, float rectY0, float rectX1, float rectY1,
            double targetAspect, int anchorMode, float anchorX, float anchorY, int align)
        {
            TextBlock b = new TextBlock();
            b.Align = align;
            if (font == null || text == null)
                return b;
            b.LineHeight = font.LineHeight + 1;
            int rectW = (int)(rectX1 - rectX0);
            int rectH = (int)(rectY1 - rectY0);
            int total = font.Measure(text);
            int maxWord = MaxWordWidth(font, text);
            if (maxWord > rectW)
                return b;
            int bestWidth = maxWord;
            if (total - maxWord > 0)
            {
                int lim = total > rectW ? rectW : total;
                int span = lim - maxWord;
                double bestScore = 99999.0;
                int best = -1;
                for (int i = 0; i < Candidates; i++)
                {
                    int w = i == Candidates - 1 ? lim : maxWord + i * (span / (Candidates - 1));
                    List<string> lines = Wrap(font, text, w);
                    int bw = Widest(font, lines);
                    int bh = lines.Count * b.LineHeight;
                    if (bw > rectW || bh > rectH || bh == 0)
                        continue;
                    double a = targetAspect - bestScore;
                    if (a < 0) a = -a;
                    int q = bw / bh;
                    double d = targetAspect - q;
                    if (d < 0) d = -d;
                    if (!(d >= a))
                    {
                        best = i;
                        bestScore = q;
                        bestWidth = w;
                    }
                }
                if (best < 0)
                    bestWidth = lim;
            }
            else
                bestWidth = total;
            b.Lines = Wrap(font, text, bestWidth);
            int width = 0;
            for (int i = 0; i < b.Lines.Count; i++)
            {
                int lw = font.Measure(b.Lines[i]);
                b.LineWidths.Add(lw);
                if (lw > width)
                    width = lw;
            }
            int height = b.Lines.Count * b.LineHeight;
            float ox = 0, oy = 0;
            switch (anchorMode)
            {
                case AnchorCentre: ox = -(int)(width * 0.5); oy = -(int)(height * 0.5); break;
                case AnchorBottomCentre: ox = -(int)(width * 0.5); oy = -height; break;
                case AnchorLeftMiddle: ox = 0; oy = -(int)(height * 0.5); break;
                case AnchorRightMiddle: ox = -width; oy = -(int)(height * 0.5); break;
                default: break;
            }
            float x = anchorX + ox, y = anchorY + oy;
            b.Box = new UiRect(x, y, x + width, y + height);
            return b;
        }

        // Greedy word wrap at width (words wider than width get a line of their own).
        public static List<string> Wrap(UiFont font, string text, int width)
        {
            List<string> lines = new List<string>();
            string[] words = text.Replace('\r', ' ').Replace('\n', ' ').Split(' ');
            string cur = "";
            for (int i = 0; i < words.Length; i++)
            {
                if (words[i].Length == 0)
                    continue;
                string next = cur.Length == 0 ? words[i] : cur + " " + words[i];
                if (cur.Length > 0 && font.Measure(next) > width)
                {
                    lines.Add(cur);
                    cur = words[i];
                }
                else
                    cur = next;
            }
            if (cur.Length > 0)
                lines.Add(cur);
            return lines;
        }

        static int Widest(UiFont font, List<string> lines)
        {
            int w = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                int lw = font.Measure(lines[i]);
                if (lw > w)
                    w = lw;
            }
            return w;
        }

        static int MaxWordWidth(UiFont font, string text)
        {
            string[] words = text.Split(' ');
            int max = 0;
            for (int i = 0; i < words.Length; i++)
            {
                int w = font.Measure(words[i]);
                if (w > max)
                    max = w;
            }
            return max;
        }

        // Draws the block's lines, each aligned inside the block.
        public static void Draw(UiDrawList list, UiFont font, TextBlock b, Soulbringer.Maths.Color32 tint)
        {
            if (font == null)
                return;
            float w = b.Box.Width;
            for (int i = 0; i < b.Lines.Count; i++)
            {
                float x = b.Box.X0;
                if (b.Align == 1)
                    x = b.Box.X0 + (w - b.LineWidths[i]);
                else if (b.Align == 2)
                    x = b.Box.X0 + (int)((w - b.LineWidths[i]) * 0.5f);
                font.Draw(list, b.Lines[i], x, b.Box.Y0 + i * b.LineHeight, tint);
            }
        }
    }
}
