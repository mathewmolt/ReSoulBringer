// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // A full-screen menu over one of the original's 768x512 six-page backgrounds (assets/ui/screens/<set>.png,
    // stretched to 640x480 as the original stretched it to the screen). Mouse-driven like the original: hover
    // focuses, a click activates; the keyboard moves the same focus (Up/Down), changes values (Left/Right),
    // activates (Enter) and goes back (Esc).
    public class MenuScreen
    {
        public string Background;            // "screens/fe_u"
        public string Pressed;               // the pressed-state set ("screens/opt_d"), drawn under focused buttons
        public List<MenuItem> Items = new List<MenuItem>();
        public int Focus = -1;
        MenuItem dragging;
        float pointerX, pointerY;
        bool pointerDown;

        public static readonly Color32 Normal = new Color32(255, 255, 255, 255);
        public static readonly Color32 Lit = new Color32(255, 255, 190, 255);
        public static readonly Color32 Dim = new Color32(150, 150, 150, 255);

        public MenuItem Find(string id)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Id == id)
                    return Items[i];
            }
            return null;
        }

        public void MoveFocus(int dir)
        {
            int n = Items.Count;
            if (n == 0)
                return;
            int start = Focus < 0 ? (dir > 0 ? -1 : 0) : Focus;
            int i = start;
            for (int k = 0; k < n; k++)
            {
                i = ((i + dir) % n + n) % n;
                if (Items[i].Focusable() && !Items[i].PointerOnly)
                {
                    Focus = i;
                    return;
                }
            }
        }

        public int HitTest(float x, float y)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                MenuItem m = Items[i];
                if (!m.Focusable())
                    continue;
                if (m.Rect.Contains(x, y))
                    return i;
                if (m.Kind != MenuItemKind.Button && m.ValueRect.Contains(x, y))
                    return i;
            }
            return -1;
        }

        public virtual MenuEvent Handle(UiInput input)
        {
            pointerX = input.PointerX;
            pointerY = input.PointerY;
            pointerDown = input.PointerDown;
            if (input.PointerMoved || input.Click)
            {
                int hit = HitTest(input.PointerX, input.PointerY);
                if (hit >= 0)
                    Focus = hit;
            }
            if (dragging != null)
            {
                if (!input.PointerDown)
                    dragging = null;
                else
                {
                    int v = dragging.SliderValueAt(input.PointerX);
                    if (v != dragging.Value)
                    {
                        dragging.Value = v;
                        return new MenuEvent(MenuEventKind.Changed, dragging);
                    }
                    return new MenuEvent();
                }
            }
            if (input.Escape)
                return new MenuEvent(MenuEventKind.Back, null);
            if (input.Up)
                MoveFocus(-1);
            if (input.Down)
                MoveFocus(1);
            MenuItem f = Focus >= 0 && Focus < Items.Count ? Items[Focus] : null;
            if (f == null)
                return new MenuEvent();
            if (input.Click)
            {
                int hit = HitTest(input.PointerX, input.PointerY);
                if (hit < 0)
                    return new MenuEvent();
                if (f.Kind == MenuItemKind.Slider && f.ValueRect.Contains(input.PointerX, input.PointerY))
                {
                    dragging = f;
                    f.Value = f.SliderValueAt(input.PointerX);
                    return new MenuEvent(MenuEventKind.Changed, f);
                }
                return Activate(f, 1);
            }
            if (input.Enter)
                return Activate(f, 1);
            if (input.Left && f.Kind != MenuItemKind.Button)
            {
                f.Cycle(-1);
                return new MenuEvent(MenuEventKind.Changed, f);
            }
            if (input.Right && f.Kind != MenuItemKind.Button)
            {
                f.Cycle(1);
                return new MenuEvent(MenuEventKind.Changed, f);
            }
            return new MenuEvent();
        }

        static MenuEvent Activate(MenuItem f, int dir)
        {
            if (f.Kind == MenuItemKind.Button)
                return new MenuEvent(MenuEventKind.Activate, f);
            if (f.Kind == MenuItemKind.Choice)
            {
                f.Cycle(dir);
                return new MenuEvent(MenuEventKind.Changed, f);
            }
            return new MenuEvent();
        }

        public virtual void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            if (Background != null)
                list.Image(Background, 0, 0, 768, 512, new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height));
            BuildUnderItems(list);
            UiFont font = fonts.Get(UiFonts.Menu);
            UiFont value = fonts.Get(UiFonts.Button);
            for (int i = 0; i < Items.Count; i++)
            {
                MenuItem m = Items[i];
                bool focused = i == Focus;
                // Like the trade screen's bottom orb: idle art on hover, d art only while held inside.
                if (m.ArtOnly)
                {
                    if (m.Enabled && pointerDown && m.Rect.Contains(pointerX, pointerY) && Pressed != null)
                        PressedImage(list, Pressed, m.Rect);
                    continue;
                }
                if (focused && Pressed != null && m.Kind == MenuItemKind.Button)
                    PressedImage(list, Pressed, m.Rect);
                Color32 c = !m.Enabled || m.Dimmed ? Dim : (focused ? Lit : Normal);
                if (m.Kind == MenuItemKind.Button || m.Kind == MenuItemKind.Label)
                {
                    // A button's ValueRect, when set, is its label rect inside a larger frame (the options buttons).
                    if (font != null)
                        font.DrawCentred(list, text.Get(m.Label), m.ValueRect.Width > 0 ? m.ValueRect : m.Rect, c);
                    continue;
                }
                UiFont lf = value != null ? value : font;
                if (lf == null)
                    continue;
                lf.DrawCentred(list, text.Get(m.Label), m.Rect, c);
                if (m.Kind == MenuItemKind.Choice)
                    lf.DrawCentred(list, text.Get(m.Choices[m.Value]), m.ValueRect, c);
                else
                    BuildSlider(list, lf, m, c);
                if (focused)
                    list.Fill(m.Rect, new Color32(255, 220, 140, 40));
            }
        }

        protected virtual void BuildUnderItems(UiDrawList list)
        {
        }

        // Pressed-state art under a button: the same rect of the "d" set.
        public static void PressedImage(UiDrawList list, string image, UiRect r)
        {
            int u = (int)(r.X0 / UiRect.ArtScaleX + 0.5f);
            int v = (int)(r.Y0 / UiRect.ArtScaleY + 0.5f);
            int w = (int)(r.Width / UiRect.ArtScaleX + 0.5f);
            int h = (int)(r.Height / UiRect.ArtScaleY + 0.5f);
            list.Image(image, u, v, w, h, r);
        }

        static void BuildSlider(UiDrawList list, UiFont font, MenuItem m, Color32 c)
        {
            UiRect bar = m.ValueRect;
            float t = (float)(m.Value - m.Min) / (m.Max - m.Min);
            float x = bar.X0 + bar.Width * t;
            list.Fill(new UiRect(bar.X0, bar.Y0 + bar.Height * 0.35f, x, bar.Y1 - bar.Height * 0.35f), new Color32(200, 120, 40, 200));
            list.Fill(new UiRect(x - 2, bar.Y0, x + 2, bar.Y1), new Color32(240, 210, 120, 255));
            UiRect valueRect = new UiRect(bar.X1 + 29, bar.Y0, bar.X1 + 63, bar.Y1);
            font.DrawCentred(list, m.Value.ToString(), valueRect, c);
        }
    }
}
