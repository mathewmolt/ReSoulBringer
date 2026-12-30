// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Ui
{
    // The original in-game HUD frame, as hud_rebuild_base_gfx_cmds (0x68a3a0) lays it out for a 640x480 screen
    // (its constants are screen-size fractions; the values below are those products at 640x480). UV presets:
    // ui_init_panel_uv_presets (0x689cd0); pages: texture slots 0x49..0x4d = tpage73..77 (docs/formats/ui.md).
    // The 3D view is the part not covered: x 0..536, y 0..420.
    public static class HudLayout
    {
        public const string Panel = "hud/panel";       // tpage73 (slot 0x49): the side panel, two 124-wide columns
        public const string Bar = "hud/bar";           // tpage74 (0x4a): three 256x64 bottom-bar strips
        public const string Buttons = "hud/buttons";   // tpage75 (0x4b): side panel buttons (arrows, list icons, slots)
        public const string Circles = "hud/circles";   // tpage76 (0x4c): round frames
        public const string Fills = "hud/fills";       // tpage77 (0x4d): bar fills (hp red, mana blue)

        public const float ViewWidth = 536;    // the 3D view inside the frame (Classic mode)
        public const float ViewHeight = 420;
        public const float BarTop = 420;

        // Bars: hit points / mana / target (0x357e150..0x357e17c), after the original's one-pixel shrink.
        public static readonly UiRect HpBar = new UiRect(163, 432, 285, 446);
        public static readonly UiRect ManaBar = new UiRect(163, 456, 285, 470);
        public static readonly UiRect TargetBar = new UiRect(355, 456, 476, 470);
        public static readonly UiRect TargetName = new UiRect(355, 432, 476, 446);   // plain rect above the target bar
        // Fill textures (UV presets 0x357e104 / 0x357e0e0): 148x14 on tpage77.
        public const int HpFillU = 0, HpFillV = 0, ManaFillU = 0, ManaFillV = 17, FillW = 148, FillH = 14;

        // Action menu column (16 slots): x 543.333..630.833, y pairs below.
        public const float SlotX0 = 543.333f, SlotX1 = 630.833f;
        public static readonly float[] SlotY = {
            101.25f, 115.312f, 118.125f, 132.188f, 135f, 149.062f, 151.875f, 165.938f, 168.75f, 182.812f,
            191.25f, 207.188f, 215.625f, 231.562f, 234.375f, 250.312f, 253.125f, 269.062f, 271.875f, 287.812f,
            290.625f, 306.562f, 309.375f, 325.312f, 328.125f, 344.062f, 346.875f, 362.812f, 365.625f, 381.562f,
            384.375f, 400.312f };

        public static UiRect Slot(int i)
        {
            return new UiRect(SlotX0, SlotY[2 * i], SlotX1, SlotY[2 * i + 1]);
        }

        // Held item: centred at (587.5, 25.312); an empty frame is 2*16.667 x 2*18.75.
        public const float HeldX = 587.5f, HeldY = 25.312f;

        public static List<HudPiece> Pieces()
        {
            List<HudPiece> p = new List<HudPiece>();
            p.Add(new HudPiece("panel_top", Panel, 132, 0, 124, 256, new UiRect(536, 0, 640, 240), HudCommand.None));
            p.Add(new HudPiece("panel_bottom", Panel, 0, 0, 124, 192, new UiRect(536, 240, 640, 420), HudCommand.None));
            p.Add(new HudPiece("bar_left", Bar, 0, 192, 256, 64, new UiRect(0, 420, 213.333f, 480), HudCommand.None));
            p.Add(new HudPiece("bar_mid", Bar, 0, 96, 256, 64, new UiRect(213.333f, 420, 426.667f, 480), HudCommand.None));
            p.Add(new HudPiece("bar_right", Bar, 0, 16, 256, 64, new UiRect(426.667f, 420, 640, 480), HudCommand.None));
            p.Add(new HudPiece("tab_left", Bar, 33, 177, 61, 15, new UiRect(27.5f, 405.938f, 78.333f, 420), HudCommand.None));
            p.Add(new HudPiece("tab_right", Bar, 161, 1, 61, 15, new UiRect(560.833f, 405.938f, 611.667f, 420), HudCommand.None));
            p.Add(new HudPiece("item_prev", Buttons, 143, 9, 25, 35, new UiRect(545.833f, 8.438f, 566.667f, 41.25f), HudCommand.PrevItem));
            p.Add(new HudPiece("item_next", Buttons, 219, 9, 24, 35, new UiRect(609.167f, 8.438f, 629.167f, 41.25f), HudCommand.NextItem));
            float[] ix = { 543.333f, 570.833f, 573.333f, 600.833f, 603.333f, 630.833f };
            float[] iy = { 49.688f, 70.312f, 73.125f, 93.75f };
            for (int i = 0; i < 6; i++)
            {
                int col = i % 3, row = i / 3;
                HudPiece icon = new HudPiece("list_" + i, Buttons, 140 + 36 * col, row == 0 ? 53 : 78, 33, 22,
                    new UiRect(ix[col * 2], iy[row * 2], ix[col * 2 + 1], iy[row * 2 + 1]), HudCommand.ListMode);
                p.Add(icon);
            }
            p.Add(new HudPiece("held_item", null, 0, 0, 0, 0, new UiRect(HeldX - 16.667f, HeldY - 18.75f, HeldX + 16.667f, HeldY + 18.75f), HudCommand.HeldItem));
            // Slots 0..4: 87x15 at (140, 108 + 18*i); COMBO: 105x17 at (140,204); sequences: (140,230) twice, then (8, 14..155).
            for (int i = 0; i < 16; i++)
            {
                int u = 140, v, w = 105, h = 17;
                HudCommand c = HudCommand.Sequence;
                if (i < 5) { v = 108 + 18 * i; w = 87; h = 15; c = HudCommand.ActionSlot; }
                else if (i == 5) { v = 204; c = HudCommand.Combo; }
                else if (i < 8) v = 230;
                else { u = 8; v = SequenceV[i - 8]; }
                p.Add(new HudPiece("slot_" + i, Buttons, u, v, w, h, Slot(i), c));
            }
            // Round buttons (plain hit rects in the original).
            p.Add(new HudPiece("button_inventory", null, 0, 0, 0, 0, new UiRect(95, 420.938f, 141.667f, 474.375f), HudCommand.Inventory));
            p.Add(new HudPiece("button_screen2", null, 0, 0, 0, 0, new UiRect(497.5f, 420.938f, 544.167f, 474.375f), HudCommand.Screen2));
            p.Add(new HudPiece("button_options", null, 0, 0, 0, 0, new UiRect(293.333f, 420, 346.667f, 480), HudCommand.Options));
            p.Add(new HudPiece("button_compass", null, 0, 0, 0, 0, new UiRect(36.667f, 423.75f, 70, 461.25f), HudCommand.Compass));
            return p;
        }

        // Widescreen gap fillers (HudFill), in draw order. Left of the bar: a plain double-rail section of the
        // middle strip (tpage74 u 4..84) at the bar's scale (213.333/256), then the left strip's end cap. Above the
        // side panel (screens taller than 4:3): one rail of the left panel column's bottom band (tpage73 v 174..185,
        // a rail and its dark gap, full 124 texels wide) at panel_bottom's scale (180/192), stacked up to the top.
        public static List<HudFill> Fillers()
        {
            const float barScale = 213.333f / 256.0f;
            const float panelScale = 180.0f / 192.0f;
            List<HudFill> f = new List<HudFill>();
            f.Add(new HudFill("rail_left", Bar, 4, 96, 80, 64, false, false, BarTop, VirtualScreen.Height, 80 * barScale));
            f.Add(new HudFill("cap_left", Bar, 0, 192, 20, 64, false, true, BarTop, VirtualScreen.Height, 20 * barScale));
            f.Add(new HudFill("rail_top", Panel, 0, 174, 124, 11, true, false, ViewWidth, VirtualScreen.Width, 11 * panelScale));
            return f;
        }

        static readonly int[] SequenceV = { 14, 34, 54, 74, 94, 114, 134, 155 };

        // Index of a list/slot piece within its group (list_3 -> 3, slot_7 -> 7 for Sequence -> 1).
        public static int CommandIndex(HudPiece piece)
        {
            int us = piece.Name.LastIndexOf('_');
            int n = int.Parse(piece.Name.Substring(us + 1));
            if (piece.Command == HudCommand.Sequence)
                return n - 6;
            return n;
        }
    }
}
