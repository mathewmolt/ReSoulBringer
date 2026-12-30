// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.Ui;

namespace Soulbringer.Dialogue
{
    // Draws the epilogue (Epilogue) in the 640x480 virtual screen: the portrait panels before the EpiText subtitle,
    // the credits roll and the caption after it, as gfx_render_frame_passes (0x596670) orders them.
    // docs/mechanics/epilogue.md.
    public static class EpilogueView
    {
        public const int W = VirtualScreen.Width;
        public const int H = VirtualScreen.Height;
        public const string Font = "cred";   // cred.fnt (ui_rolling_credits_open 0x676f80, ui_rolling_credits_setup 0x677170)

        // Left panel: slot 0x35 at (W/25, H/15), widescreen (W/50, H/25), 0.225 W x 0.3 H (0x608950).
        // Right panel: slot 0x36 at (W - w - W/25 - W/6, H/15), widescreen (W - w - W/25, H/25), drawn mirrored
        // (the corner swap of 0x6086b0). The same rects as the conversation portraits (DialogueView.PortraitRect).
        public static void BuildPanels(UiDrawList list, Epilogue e, bool widescreen)
        {
            if (e == null)
                return;
            if (e.ShowLeft && e.LeftPortrait != null)
                list.Image(DialogueView.PortraitImage(e.LeftPortrait), 0, 0, 256, 256, DialogueView.PortraitRect(true, widescreen));
            if (e.ShowRight && e.RightPortrait != null)
            {
                list.Image(DialogueView.PortraitImage(e.RightPortrait), 0, 0, 256, 256, DialogueView.PortraitRect(false, widescreen));
                list.Cmds[list.Cmds.Count - 1].FlipX = true;
            }
        }

        public static void BuildCredits(UiDrawList list, UiFonts fonts, Epilogue e, bool widescreen)
        {
            if (e == null)
                return;
            UiFont font = fonts != null ? fonts.Get(Font) : null;
            if (font == null)
                return;
            BuildRoll(list, font, e);
            BuildCaption(list, font, e, widescreen);
            if (e.Banner != null)   // centred on (W/2, H/4), 0x45fbe0
                Draw(list, font, e.Banner, W, 1, W / 2, H / 4, 2, new Color32(255, 255, 255, 255));
        }

        // was: ui_rolling_credits_update_and_draw (0x5e2034), ui_rolling_credits_sync_entry_widgets (0x5e09c4)
        static void BuildRoll(UiDrawList list, UiFont font, Epilogue e)
        {
            if (e.CreditsPaused)
                return;
            int h = e.CreditLineHeight;
            int third = h / 3;
            for (int i = 0; i < e.Credits.Count; i++)
            {
                Epilogue.CreditRow r = e.Credits[i];
                if (r.Left == null && r.Right == null)
                    continue;
                int y = e.CreditRowY(i, e.NowMs, H);
                if (!(y > -h && y <= H))
                    continue;
                Color32 tint = new Color32(255, 255, 255, (byte)Epilogue.CreditAlpha(y, H, h));
                if (r.Left != null && r.Right != null)
                {
                    Draw(list, font, Text(e, r.Left), W / 2 - third, 8, W / 2 - third, y, 1, tint);
                    Draw(list, font, Text(e, r.Right), W / 2 - third, 6, W / 2 + third, y, 0, tint);
                }
                else
                    Draw(list, font, Text(e, r.Left ?? r.Right), W, 5, W / 2, y, 2, tint);
            }
        }

        // was: misc_font_file_owner_draw_timed_caption (0x5dfc94)
        static void BuildCaption(UiDrawList list, UiFont font, Epilogue e, bool widescreen)
        {
            int n = e.CaptionIds.Count;
            if (n == 0 || e.NowMs > e.CaptionStartMs + e.CaptionDurationMs)
                return;
            Color32 tint = new Color32(255, 255, 255, (byte)e.CaptionAlpha(e.NowMs));
            int pitch = e.CreditLineHeight;      // +0x24
            int m = pitch / 6;                   // +0x28
            for (int k = 0; k < n && k < 3; k++)
            {
                int x, y, width, anchor, align;
                if (e.CaptionPosition == 0)
                {
                    if (n == 1) { width = W; align = 2; anchor = 1; x = W / 2; y = H / 2; }
                    else if (k == 0) { width = W; align = 2; anchor = 2; x = W / 2; y = H / 2 - m / 2; }
                    else if (n == 2) { width = W; align = 2; anchor = 5; x = W / 2; y = H / 2 + m / 2; }
                    else if (k == 1) { width = W / 2 - m / 2; align = 1; anchor = 8; x = W / 2 - m / 2; y = H / 2 + m / 2; }
                    else { width = W / 2 - m / 2; align = 0; anchor = 6; x = W / 2 + m / 2; y = H / 2 + m / 2; }
                }
                else
                {
                    bool right = e.CaptionPosition >= 3;
                    bool bottom = e.CaptionPosition == 2 || e.CaptionPosition == 4;
                    width = W - m;
                    align = right ? 1 : 0;
                    anchor = e.CaptionPosition == 1 ? 6 : e.CaptionPosition == 2 ? 7 : e.CaptionPosition == 3 ? 8 : 9;
                    int kk = k;
                    if (bottom && k != 1)
                        kk = 2 - k;
                    y = kk == 0 ? m : kk == 1 ? pitch + m * 2 : m * 3 + pitch * 2;
                    y += H / 8;
                    if (bottom)
                        y = H - y;
                    x = right ? W - m : m;
                }
                if (!widescreen)
                {
                    x = (int)((uint)x * 0x286u) / 0x300;
                    y = (int)((uint)y * 7u) / 8;
                }
                Draw(list, font, Text(e, e.CaptionIds[k]), width, anchor, x, y, align, tint);
            }
        }

        static string Text(Epilogue e, string id)
        {
            string s;
            if (e.CreditText != null && id != null && e.CreditText.Table.TryGetValue(id, out s) && s.Trim().Length > 0)
                return s;
            return "TEXT ERROR: Script ID " + id + " has a blank text field";
        }

        // A text widget in fixed-width mode (+0x58 = 2): wrapped at `width`, placed by anchor mode 1..9
        // (ui_widget_compute_anchor_offset 0x621774), lines aligned 0 left / 1 right / 2 centred.
        public static TextBlock Place(UiFont font, string text, int width, int anchor, int x, int y, int align)
        {
            TextBlock b = new TextBlock();
            b.Align = align;
            b.LineHeight = font.LineHeight + 1;
            b.Lines = TextLayout.Wrap(font, text, width);
            int bw = 0;
            foreach (string l in b.Lines)
            {
                int lw = font.Measure(l);
                b.LineWidths.Add(lw);
                if (lw > bw)
                    bw = lw;
            }
            int bh = b.Lines.Count * b.LineHeight;
            int ox = 0, oy = 0;
            switch (anchor)
            {
                case 1: ox = -(int)(bw * 0.5); oy = -(int)(bh * 0.5); break;
                case 2: ox = -(int)(bw * 0.5); oy = -bh; break;
                case 3: oy = -(int)(bh * 0.5); break;
                case 4: ox = -bw; oy = -(int)(bh * 0.5); break;
                case 5: ox = -(int)(bw * 0.5); break;
                case 7: oy = -bh; break;
                case 8: ox = -bw; break;
                case 9: ox = -bw; oy = -bh; break;
            }
            b.Box = new UiRect(x + ox, y + oy, x + ox + bw, y + oy + bh);
            return b;
        }

        static void Draw(UiDrawList list, UiFont font, string text, int width, int anchor, int x, int y, int align, Color32 tint)
        {
            TextLayout.Draw(list, font, Place(font, text, width, anchor, x, y, align), tint);
        }
    }
}
