// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // Maps the 640x480 virtual UI space onto a real back buffer (design.md, "Modern display"): one uniform scale, with an
    // x/y offset. Centred() pillarboxes/letterboxes; RightAnchored() puts the space's right edge on the screen's
    // right edge (widescreen HUD); on screens narrower than 4:3 it scales by width and puts the space's bottom on
    // the screen's bottom instead (the gap above is filled by the HUD, HudLayout.Fillers()).
    public struct VirtualScreen
    {
        public const int Width = 640;
        public const int Height = 480;

        public float Scale;
        public float OffsetX;
        public float OffsetY;
        public int ScreenWidth;
        public int ScreenHeight;

        public static VirtualScreen Centred(int screenWidth, int screenHeight)
        {
            VirtualScreen v = new VirtualScreen();
            v.ScreenWidth = screenWidth;
            v.ScreenHeight = screenHeight;
            float sx = (float)screenWidth / Width;
            float sy = (float)screenHeight / Height;
            v.Scale = sx < sy ? sx : sy;
            v.OffsetX = (screenWidth - Width * v.Scale) * 0.5f;
            v.OffsetY = (screenHeight - Height * v.Scale) * 0.5f;
            return v;
        }

        // Full-screen panels over the game (inventory, trade, menus): pillarboxed in the middle, but with the space's
        // bottom on the screen's bottom when the window is taller than 4:3 (the gap is above, 2026-10-22).
        public static VirtualScreen BottomAligned(int screenWidth, int screenHeight)
        {
            VirtualScreen v = Centred(screenWidth, screenHeight);
            if (v.OffsetY > 0)
                v.OffsetY = screenHeight - Height * v.Scale;
            return v;
        }

        public static VirtualScreen RightAnchored(int screenWidth, int screenHeight)
        {
            VirtualScreen v = Centred(screenWidth, screenHeight);
            if (v.OffsetX > 0)
                v.OffsetX = screenWidth - Width * v.Scale;
            if (v.OffsetY > 0)
                v.OffsetY = screenHeight - Height * v.Scale;
            return v;
        }

        public float ToScreenX(float x) { return OffsetX + x * Scale; }
        public float ToScreenY(float y) { return OffsetY + y * Scale; }
        public float ToVirtualX(float px) { return (px - OffsetX) / Scale; }
        public float ToVirtualY(float py) { return (py - OffsetY) / Scale; }

        // Virtual x of the screen's left edge (negative when there is room left of the 640 space).
        public float LeftEdge() { return ToVirtualX(0); }

        // Virtual y of the screen's top edge (negative when there is room above the 480 space).
        public float TopEdge() { return ToVirtualY(0); }
    }
}
