// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // The map screen. In the original this is only the hex-stone travel map (screen 6), opened by the script command
    // DoHexStone when the hero touches a hex stone; the rebuild also opens it with M as a world map with the hero's
    // position (docs/mechanics/map.md B). was: ui_run_map_screen (0x43bbc0), ui_hex_map_draw_panel_and_stone_buttons
    // (0x43e2e0), gfx_load_map_frame_and_ui_textures (0x6361f0), gfx_tex_load_ea_or_el_set (0x655db0),
    // hud_update_hover_tooltip_d (0x43dea0).
    //
    // Art: a 1024x768 map (ea1..12 = earth, el1..12 = elemental, 4x3 pages) drawn at 4/3 x 3/2 of the screen, i.e.
    // one map texel = one 768x512 art pixel, panned by dragging; over it the map_u frame (maptlu..mapbru), whose
    // top-middle page is maphrt (a gem) instead of maptmu (pentagram) once mj_DEFEAT_GARGOS_2 is set.
    public class MapScreen : MenuScreen
    {
        public const int MapWidth = 1024, MapHeight = 768;     // map art texels (= 768x512 art pixels)
        public const int MarkerSize = 30;                      // stone marker: uihex UV (184, 0, 30, 30), quad 30x30 art px
        public const float PanMinX = -256, PanMinY = -256;     // offset clamps: -W/3 and -H/2 (0x36798a0, 0x3679898)
        public const float DragDelay = 0.25f;                  // a press held over 250 ms pans (GetTickCount > 0xfa)
        public const float DragScaleX = 1.0f / 3.0f;           // MOUSE_X / 3
        public const float DragScaleY = 0.9f;                  // MOUSE_Y / 2 * 1.8 (0x36797f0)
        public const float KeyPanSpeed = 420;                  // WASD / arrows: top speed, art px/s (rebuild addition)
        public const float KeyPanEase = 9;                     // velocity approaches its target at 1 - e^(-9 t)
        public const float TooltipDelay = 0.2f;                // a stone's name after 200 ms over it
        public const int SndToggle = 0x1cc, SndClose = 0x1cd;
        public const float HeroMarkerSize = 24;                 // compass ring tpage89 (12, 12, 40, 40), art px (rebuild)

        // Hit codes
        public const int Inventory = 100, Close = 101, Character = 102, TopButton = 103;
        static readonly float[] InventoryRect = { 112, 448, 172, 512 };
        static readonly float[] PortraitRect = { 596, 448, 660, 512 };
        static readonly float[] TopRect = { 334, 0, 434, 104 };   // the pentagram / gem disc of the frame's top page

        public HexStoneList Stones;
        public string AtStone;          // DoHexStone's stone (travel mode); null = the rebuild's world map (M key)
        public bool GargosDefeated;     // mj_DEFEAT_GARGOS_2: the top button toggles earth/elemental (else: go to Hex)
        public bool Earth = true;       // 0x6b8900: ea (earth) or el (elemental) art; starts at earth
        public System.Action<int> Sound;
        public System.Func<string, string> PlaceName;   // arrival point -> location name (tnames.dat + e_tnames.uni)
        public System.Func<string, string> Panel;       // e_panel.uni by key (tip014..016; the host's LangText)

        // The hero (rebuild addition): map art position and heading, or HeroShown false.
        public bool HeroShown;
        public bool HeroEarth = true;
        public float HeroX, HeroY, HeroHeading;
        public string HeroPlace;        // "Near Madrigal Town Square" for levels placed at a neighbour's stone

        public float OffsetX, OffsetY;  // pan in art px, PanMin..0
        public string Travel;           // the chosen tele message ("t_FS_HEXSTONE"); null = none
        public int Hover = -1;          // hit code, or 0.. = index into Stones
        float hoverSeconds;
        float holdSeconds;
        bool dragging;
        float lastX, lastY;
        float panVX, panVY;             // key pan velocity, art px/s
        bool ignoreUntilRelease;        // 0x1e4853c: after the toggle, until the button is released

        public MapScreen(HexStoneList stones, string atStone)
        {
            Stones = stones ?? new HexStoneList();
            AtStone = atStone;
            Background = "screens/map_u";
        }

        public bool IsTravel { get { return AtStone != null; } }

        static UiRect Art(float[] a)
        {
            return UiRect.FromArt(a[0], a[1], a[2], a[3]);
        }

        // Centres the view on a map texel (clamped).
        public void CentreOn(float mapX, float mapY)
        {
            OffsetX = 384 - mapX;
            OffsetY = 256 - mapY;
            Clamp();
        }

        void Clamp()
        {
            OffsetX = Math.Max(PanMinX, Math.Min(0, OffsetX));
            OffsetY = Math.Max(PanMinY, Math.Min(0, OffsetY));
        }

        // A map texel's rect in the 640x480 space.
        public UiRect MapRect(float x0, float y0, float x1, float y1)
        {
            return UiRect.FromArt(x0 + OffsetX, y0 + OffsetY, x1 + OffsetX, y1 + OffsetY);
        }

        // The stones the current art shows as buttons: earth = active kind 0 (drawn with a marker), elemental =
        // active kind 1 (painted into the art, not drawn).
        public bool Clickable(HexStone s)
        {
            if (!s.Active)
                return false;
            return Earth ? s.Kind == HexStone.Earth : s.Kind == HexStone.Elemental;
        }

        // The drawn marker (earth art): 30x30 art px at the stone's (x, y).
        public UiRect StoneRect(HexStone s)
        {
            return MapRect(s.X, s.Y, s.X + MarkerSize, s.Y + MarkerSize);
        }

        public const int StoneHitSize = 0x23;   // an earth stone's button: 35x35 art px from its (x, y)

        // The elemental art's five orbs: fixed rectangles (top, left, bottom, right as fractions of the screen
        // height / width, plus the pan offset), each the whole painted orb; the stones' own (x, y) are not used.
        // was: ui_button_find_under_mouse (0x636970), doubles 0x36a09b8..0x36a0a50
        static readonly string[] OrbNames = { "HEX", "CHAOS", "WELL", "MINE", "RIM" };
        static readonly double[,] OrbRects =
        {
            { 0.05859375, 0.5520833333333333, 0.3984375, 0.7786458333333333 },
            { 0.404296875, 0.24348958333333331, 0.705078125, 0.49609375 },
            { 0.94921875, 0.3645833333333333, 1.283203125, 0.5859375 },
            { 0.40234375, 0.86328125, 0.7421875, 1.08984375 },
            { 0.953125, 0.75, 1.279296875, 0.9635416666666666 },
        };

        // Where a click picks the stone. was: ui_button_find_under_mouse (0x636970)
        public UiRect StoneHitRect(HexStone s)
        {
            if (!Earth)
            {
                int k = Array.FindIndex(OrbNames, n => string.Equals(n, s.Name, StringComparison.OrdinalIgnoreCase));
                if (k < 0)
                    return new UiRect(0, 0, 0, 0);   // no rectangle: the original never hits it
                return MapRect((float)(OrbRects[k, 1] * 768), (float)(OrbRects[k, 0] * 512),
                    (float)(OrbRects[k, 3] * 768), (float)(OrbRects[k, 2] * 512));
            }
            return MapRect(s.X, s.Y, s.X + StoneHitSize, s.Y + StoneHitSize);
        }

        public int HitTestAt(float x, float y)
        {
            int panelHit = PanelButtons.Hit(x, y);
            if (panelHit >= 0) return Inventory + panelHit;
            if (PanelButtons.Contains(Art(TopRect), x, y)) return TopButton;
            for (int i = 0; i < Stones.Stones.Count; i++)
            {
                HexStone s = Stones.Stones[i];
                if (Clickable(s) && StoneHitRect(s).Contains(x, y))
                    return i;
            }
            return -1;
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        MenuEvent Leave(string id, float[] rect)
        {
            return new MenuEvent(MenuEventKind.Activate, MenuItem.Button(id, "", Art(rect)));
        }

        // The tele message for travelling to stone s from AtStone: "m_" + point within the level, else "t_" + point.
        // was: the stone click block at 0x43d8a0 / misc_hex_stone_record_list_queue_teleport (0x61efc4)
        public static string TeleMessage(HexStone s, string currentLevel)
        {
            bool same = string.Equals(s.Level, currentLevel, StringComparison.OrdinalIgnoreCase);
            return (same ? "m_" : "t_") + s.Point;
        }

        public string CurrentLevel;     // level directory (for m_ / t_)

        PanelButtons navigation = new PanelButtons();

        public override MenuEvent Handle(UiInput input)
        {
            int panelHit = PanelButtons.Hit(input.PointerX, input.PointerY);
            if (PanelButtons.Contains(Art(TopRect), input.PointerX, input.PointerY)) panelHit = 3;
            int panelClick = navigation.Handle(input, panelHit);
            hoverX = input.PointerX;
            hoverY = input.PointerY;
            int hit = HitTestAt(input.PointerX, input.PointerY);
            if (hit != Hover)
                hoverSeconds = 0;
            else
                hoverSeconds += input.Seconds;
            Hover = hit;
            if (!input.PointerDown)
                ignoreUntilRelease = false;
            if (!dragging)
            {
                MenuEvent e = Buttons(input, panelClick);
                if (e.Kind != MenuEventKind.None)
                    return e;
            }
            Drag(input);
            KeyPan(input);
            return new MenuEvent();
        }

        // Held WASD / arrows pan the view (rebuild addition; the original only drags): W shows more of the top. The
        // velocity eases toward the held direction's top speed and back to rest on release; a drag or an edge stops it.
        void KeyPan(UiInput input)
        {
            float dt = input.Seconds;
            float len = (float)Math.Sqrt(input.PanX * input.PanX + input.PanY * input.PanY);
            float tx = 0, ty = 0;
            if (len > 0)
            {
                tx = -input.PanX / len * KeyPanSpeed;
                ty = -input.PanY / len * KeyPanSpeed;
            }
            float blend = 1 - (float)Math.Exp(-KeyPanEase * dt);
            panVX += (tx - panVX) * blend;
            panVY += (ty - panVY) * blend;
            if (dragging || (len == 0 && Math.Abs(panVX) < 1 && Math.Abs(panVY) < 1))
            {
                panVX = panVY = 0;
                return;
            }
            float x = OffsetX + panVX * dt, y = OffsetY + panVY * dt;
            OffsetX = x;
            OffsetY = y;
            Clamp();
            if (OffsetX != x) panVX = 0;
            if (OffsetY != y) panVY = 0;
        }

        MenuEvent Buttons(UiInput input, int panelClick)
        {
            // Esc (0x202f52d) and Space (0x202f565): sound 0x1cd, back to the game.
            if (input.Escape || input.Enter)
            {
                Play(SndClose);
                return new MenuEvent(MenuEventKind.Back, null);
            }
            if (panelClick >= 0 && !ignoreUntilRelease)
            {
                if (panelClick == 0) return Leave("inventory", InventoryRect);
                if (panelClick == 1) return new MenuEvent(MenuEventKind.Back, null);
                if (panelClick == 2) return Leave("character", PortraitRect);
            }
            bool topClick = panelClick == 3;
            if ((!topClick && (!input.Click || Hover == TopButton || PanelButtons.Hit(input.PointerX, input.PointerY) >= 0))
                || Hover < 0 || ignoreUntilRelease)
                return new MenuEvent();
            switch (Hover)
            {
                case TopButton:
                    if (GargosDefeated)
                    {
                        Earth = !Earth;
                        ignoreUntilRelease = true;
                        Play(SndToggle);
                        return new MenuEvent();
                    }
                    if (!IsTravel)
                        return new MenuEvent();
                    // "Go to Hex": travel to the HEX stone unless standing at it
                    if (!string.Equals(AtStone, "HEX", StringComparison.OrdinalIgnoreCase))
                    {
                        HexStone hex = Stones.Find("HEX");
                        if (hex != null)
                            Travel = TeleMessage(hex, CurrentLevel);
                    }
                    return new MenuEvent(MenuEventKind.Back, null);
            }
            // a stone (travel mode only; the M map just shows them)
            if (!IsTravel)
                return new MenuEvent();
            HexStone s = Stones.Stones[Hover];
            if (!string.Equals(s.Name, AtStone, StringComparison.OrdinalIgnoreCase))
                Travel = TeleMessage(s, CurrentLevel);
            return new MenuEvent(MenuEventKind.Back, null);
        }

        // A press held for more than 250 ms pans: x by a third of the pointer motion, y by 0.9 of it (both in
        // screen pixels in the original; art pixels here). was: the drag block of ui_run_map_screen
        void Drag(UiInput input)
        {
            if (!input.PointerDown)
            {
                holdSeconds = 0;
                dragging = false;
                return;
            }
            holdSeconds += input.Seconds;
            float ax = input.PointerX / UiRect.ArtScaleX, ay = input.PointerY / UiRect.ArtScaleY;
            if (holdSeconds <= DragDelay)
                return;
            if (!dragging)
            {
                dragging = true;
                lastX = ax;
                lastY = ay;
                return;
            }
            OffsetX += (ax - lastX) * DragScaleX;
            OffsetY += (ay - lastY) * DragScaleY;
            lastX = ax;
            lastY = ay;
            Clamp();
        }

        public bool Dragging { get { return dragging; } }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            string art = Earth ? "map/earth" : "map/elemental";
            // 12 pages of 256, cut to the 640x480 space (the frame covers the rest)
            for (int py = 0; py < 3; py++)
            {
                for (int px = 0; px < 4; px++)
                    ClippedImage(list, art, px * 256, py * 256, 256, 256);
            }
            if (Earth)
            {
                for (int i = Stones.Stones.Count - 1; i >= 0; i--)
                {
                    HexStone s = Stones.Stones[i];
                    if (s.Active && s.Kind == HexStone.Earth)
                        list.Image("map/uihex", 184, 0, MarkerSize, MarkerSize, StoneRect(s));
                }
            }
            if (HeroShown && HeroEarth == Earth)
            {
                float h = HeroMarkerSize / 2;
                list.Image("map/tpage89", 12, 12, 40, 40, MapRect(HeroX - h, HeroY - h, HeroX + h, HeroY + h));
                list.Cmds[list.Cmds.Count - 1].Angle = HeroHeading;
            }
            list.Image(Background, 0, 0, 768, 512, new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height));
            if (GargosDefeated)
                list.Image("map/maphrt", 0, 0, 256, 256, UiRect.FromArt(256, 0, 512, 256));
            Tooltip(list, fonts, text);
        }

        // Map texels (sx, sy, w, h) at their panned place, clipped to the 640x480 space.
        void ClippedImage(UiDrawList list, string art, int sx, int sy, int w, int h)
        {
            float x0 = sx + OffsetX, y0 = sy + OffsetY, x1 = x0 + w, y1 = y0 + h;
            float cx0 = Math.Max(x0, 0), cy0 = Math.Max(y0, 0), cx1 = Math.Min(x1, 768), cy1 = Math.Min(y1, 512);
            if (cx1 <= cx0 || cy1 <= cy0)
                return;
            int u = sx + (int)Math.Round(cx0 - x0), v = sy + (int)Math.Round(cy0 - y0);
            int uw = (int)Math.Round(cx1 - cx0), vh = (int)Math.Round(cy1 - cy0);
            list.Image(art, u, v, uw, vh, UiRect.FromArt(cx0, cy0, cx0 + uw, cy0 + vh));
        }

        // The hover text: the top button's tip (tip016 "Go to Hex", tip014 "Otherworlds" on the earth art, tip015
        // "Rathenna" on the elemental art) at once, a stone's place name after 200 ms; the hero's place (rebuild).
        void Tooltip(UiDrawList list, UiFonts fonts, UiText text)
        {
            string s = null;
            if (Hover == TopButton)
            {
                if (!GargosDefeated)
                    s = IsTravel ? Get("tip016") : null;
                else
                    s = Get(Earth ? "tip014" : "tip015");
            }
            else if (Hover >= 0 && Hover < Stones.Stones.Count && hoverSeconds >= TooltipDelay)
            {
                HexStone st = Stones.Stones[Hover];
                s = PlaceName != null ? PlaceName(st.Point) : null;
                if (string.IsNullOrEmpty(s))
                    s = st.Name;
            }
            UiFont font = fonts.Get(UiFonts.Hud);
            if (font != null && HeroShown && HeroEarth == Earth && HeroPlace != null)
            {
                UiRect r = UiRect.FromArt(200, 412, 568, 440);
                font.DrawCentred(list, HeroPlace, r, MenuScreen.Normal);
            }
            if (string.IsNullOrEmpty(s) || font == null)
                return;
            // at the pointer + (8, 36) art px (0x1e4aed4/0x1e4aed8 x W/768, H/512), on a dark pad of W/200, H/154
            float x = hoverX + 8 * UiRect.ArtScaleX, y = hoverY + 36 * UiRect.ArtScaleY;
            float w = font.Measure(s);
            float padX = VirtualScreen.Width / 200.0f, padY = VirtualScreen.Height / 154.0f;
            list.Fill(new UiRect(x - padX, y - padY, x + w + padX, y + font.LineHeight + padY), new Color32(0, 0, 0, 160));
            font.Draw(list, s, x, y, MenuScreen.Normal);
        }

        float hoverX, hoverY;   // the pointer (tooltip anchor)

        string Get(string key)
        {
            string s = Panel != null ? Panel(key) : null;
            return string.IsNullOrEmpty(s) ? key : s;
        }
    }
}
