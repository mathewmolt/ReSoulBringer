// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;
using Soulbringer.Ui;

namespace Soulbringer.Dialogue
{
    // Draws the conversation in the original's screen positions, computed for a 640x480 screen as the original
    // computed them from the screen size: the portrait (0.225 w x 0.3 h) top right left of the HUD panel, or top
    // left for the hero's "Hx" lines, the text vertically centred beside it on a dark box (margin w/200, h/154),
    // magc.fnt; the choice menu top left with the person's portrait; the EpiText subtitle centred near the top.
    // Widescreen = the script's cinematic bars (0x357dba4), which move the portrait to the corner.
    // was: ui_portrait_speech_start (0x5444ac, layout), ui_draw_portrait_overlay (0x54a590),
    // ui_draw_screen_scaled_tex_quad(_b) (0x629b24 / 0x629894), ui_text_driver_draw_entries (0x549e40),
    // game_run_frame's text box (0x5edbd4), gfx_subtitle_setup (0x672fe0), gfx_subtitle_draw_box (0x608450)
    public static class DialogueView
    {
        public const int W = VirtualScreen.Width;
        public const int H = VirtualScreen.Height;
        public const double PortraitW = 0.225;
        public const double PortraitH = 0.3;
        public const double ConversationAspect = 4.0;   // gfx_object_init_defaults +0x50
        public const double SubtitleAspect = 10.0;      // gfx_subtitle_setup +0x50
        public const string Font = UiFonts.Menu;        // magc.fnt (ui_init_fonts_and_conv_widgets, gfx_subtitle_setup)
        public static readonly Color32 BoxColor = new Color32(0, 0, 0, 128);   // unverified: the original's box colour is set at run time
        public static readonly Color32 White = new Color32(255, 255, 255, 255);

        public static string PortraitImage(string stem)
        {
            return "../textures/ports/" + stem;
        }

        // Portrait rect: right side (NPC) or left (hero).
        public static UiRect PortraitRect(bool heroSide, bool widescreen)
        {
            int pw = (int)(W * PortraitW);
            int ph = (int)(H * PortraitH);
            int x, y;
            if (heroSide)
            {
                x = widescreen ? W / 50 : W / 25;
                y = widescreen ? H / 25 : H / 15;
            }
            else
            {
                x = widescreen ? (W - pw) - W / 25 : (W - pw) - W / 25 - W / 6;
                y = widescreen ? H / 25 : H / 15;
            }
            return new UiRect(x, y, x + pw, y + ph);
        }

        // The speech text block beside the portrait.
        public static TextBlock SpeechBlock(UiFont font, string page, bool heroSide, bool widescreen)
        {
            UiRect p = PortraitRect(heroSide, widescreen);
            int ph = (int)(H * PortraitH);
            if (heroSide)
            {
                int ax = (int)p.X1 + W / 100;
                int ay = (int)p.Y0 + ph / 2;
                return TextLayout.Layout(font, page, ax, 0, W, H, ConversationAspect, TextLayout.AnchorLeftMiddle, ax, ay, 0);
            }
            int x = (int)(p.X0 - W * 0.01);
            int y = (int)p.Y0 + ph / 2;
            return TextLayout.Layout(font, page, 0, 0, x, H, ConversationAspect, TextLayout.AnchorRightMiddle, x, y, 1);
        }

        public static TextBlock SubtitleBlock(UiFont font, string page, int align)
        {
            int w160 = W / 160;
            double wk = W * 0.225;
            int x0 = (int)(W / 50 + wk + w160);
            int x1 = (int)(W - W / 25 - w160 - wk);
            int y = H / 25 + (H * 13) / 100;
            if (align == 0)
                return TextLayout.Layout(font, page, x0, W / 25, (W * 7) / 8, H, SubtitleAspect, TextLayout.AnchorLeftMiddle, x0, y, 0);
            if (align == 1)
                return TextLayout.Layout(font, page, W / 8, W / 25, x1, H, SubtitleAspect, TextLayout.AnchorRightMiddle, x1, y, 1);
            return TextLayout.Layout(font, page, x0, W / 25, x1, H, SubtitleAspect, TextLayout.AnchorCentre, (x0 + x1) / 2, y, 2);
        }

        static void Box(UiDrawList list, UiRect r)
        {
            float a = W / 200, b = H / 154;
            list.Fill(new UiRect(r.X0 - a, r.Y0 - b, r.X1 + a, r.Y1 + b), BoxColor);
        }

        // OB-003: keep the original active-menu positions (0x549e40: 10 and 30), including before hover.
        public const int ChoiceX = 10;
        public const int ChoiceIndent = 20;
        public static TextBlock ChoiceBlock(UiFont font, DialogueSystem d, int i, float y)
        {
            int x = ChoiceX + (i == d.Hover ? ChoiceIndent : 0);
            return TextLayout.Layout(font, d.Choices[i].Text, 0, 0, W, H, 99999.0, TextLayout.AnchorTopLeft, x, y, 0);
        }

        // The entry under virtual y, or -1.
        public static int ChoiceAt(UiFont font, DialogueSystem d, float y)
        {
            if (font == null)
                return -1;
            float top = 10;
            for (int i = 0; i < d.Choices.Count; i++)
            {
                TextBlock b = ChoiceBlock(font, d, i, top);
                if (y >= b.Box.Y0 && y <= b.Box.Y1)
                    return i;
                top += b.Box.Height + 1 + 1;
            }
            return -1;
        }

        public static void Build(UiDrawList list, UiFonts fonts, DialogueSystem d, bool widescreen)
        {
            UiFont font = fonts != null ? fonts.Get(Font) : null;
            if (d.SubtitleShown && d.SubtitlePage != null)
            {
                TextBlock s = SubtitleBlock(font, d.SubtitlePage, d.SubtitleAlign);
                Box(list, s.Box);
                TextLayout.Draw(list, font, s, White);
            }
            if (d.Choosing)
            {
                float y = 10;
                for (int i = 0; i < d.Choices.Count; i++)
                {
                    TextBlock b = ChoiceBlock(font, d, i, y);
                    TextLayout.Draw(list, font, b, White);
                    y += b.Box.Height + 1 + 1;
                }
                if (d.ChoicePortrait != null)
                    list.Image(PortraitImage(d.ChoicePortrait), 0, 0, 256, 256, PortraitRect(false, widescreen));
                return;
            }
            if (!d.Speaking || d.Page == null)
                return;
            TextBlock t = SpeechBlock(font, d.Page, d.HeroSide, widescreen);
            Box(list, t.Box);
            if (d.Portrait != null)
                list.Image(PortraitImage(d.Portrait), 0, 0, 256, 256, PortraitRect(d.HeroSide, widescreen));
            TextLayout.Draw(list, font, t, White);
        }
    }
}
