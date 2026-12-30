// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // Shared bottom bar: ui_init_screen_uv_presets (0x679710), gfx_cmd_poll_mouse_hit (0x44cb30).
    // Hover leaves the art alone; the alternate texture is drawn only while held inside (0x630cc4).
    public class PanelButtons
    {
        public static readonly UiRect Inventory = UiRect.FromArt(112, 448, 172, 512);
        public static readonly UiRect Close = UiRect.FromArt(352, 448, 416, 512);
        public static readonly UiRect Character = UiRect.FromArt(596, 448, 660, 512);
        int held = -1;
        int hover = -1;
        bool down;

        // The original mouse poller includes both edges; keep this local to the original panel controls.
        public static bool Contains(UiRect rect, float x, float y)
        {
            return x >= rect.X0 && x <= rect.X1 && y >= rect.Y0 && y <= rect.Y1;
        }

        public static int Hit(float x, float y)
        {
            if (Contains(Inventory, x, y)) return 0;
            if (Contains(Close, x, y)) return 1;
            if (Contains(Character, x, y)) return 2;
            return -1;
        }

        public int Handle(UiInput input)
        {
            return Handle(input, Hit(input.PointerX, input.PointerY));
        }

        // A screen can supply an additional navigation target (journal pill or page edge) as code 3.
        public int Handle(UiInput input, int hit)
        {
            hover = hit;
            down = input.PointerDown;
            if (down)
            {
                held = hover;
                return -1;
            }
            int clicked = held >= 0 && held == hover ? hover : -1;
            held = -1;
            // A complete click can also be supplied in a single input sample.
            if (input.Click) clicked = hover;
            return clicked;
        }

        public void Build(UiDrawList list, string pressed)
        {
            if (!down || hover < 0 || hover > 2 || pressed == null) return;
            UiRect rect = hover == 0 ? Inventory : (hover == 1 ? Close : Character);
            MenuScreen.PressedImage(list, pressed, rect);
        }
    }
}
