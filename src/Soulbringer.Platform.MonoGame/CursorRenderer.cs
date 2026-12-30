// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Interaction;

namespace Soulbringer.Platform.MonoGame
{
    // The original's software mouse cursor (docs/mechanics/interaction.md "Cursor"): 32x32 frames cut from texture
    // pages 82..84 (assets/textures/tpage8x.png, `sbtool import textures`), 16 frames per cursor mode, drawn last
    // at the mouse position plus the mode's hotspot, in the 640x480 virtual space scaled uniformly to the window.
    // Animated modes step one frame per 30 ms tick of the 1.5x game clock; the others hold their first frame
    // unless a mouse button is down. was: ui_update_cursor_mode (0x554f10), ui_draw_cursor_and_tooltip (0x631720),
    // game_run_frame (0x5edbd4) draw_cursor, map_init_tile_presets (0x682410)
    public class CursorRenderer
    {
        public const int FrameSize = 32;
        public const double TickSeconds = 0.030 / 1.5;   // real seconds per 30 ms game tick
        Texture2D[] pages = new Texture2D[3];
        Texture2D white;
        GalleryFont font;
        public CursorMode Mode = CursorMode.Normal;
        public string Label;            // hover label drawn next to the cursor (the original's widget 0x213aefc)
        public bool Visible = true;
        double frame;                   // 0x213cb30 relative to the mode's start frame

        public CursorRenderer(GraphicsDevice device, string texturesDir)
        {
            for (int i = 0; i < 3; i++)
            {
                string path = Path.Combine(texturesDir, "tpage" + (82 + i) + ".png");
                if (File.Exists(path))
                {
                    using (FileStream f = File.OpenRead(path))
                        pages[i] = Texture2D.FromStream(device, f);
                }
            }
            white = new Texture2D(device, 1, 1);
            white.SetData(new Color[] { Color.White });
            font = new GalleryFont(device);
        }

        public bool Loaded()
        {
            return pages[0] != null && pages[1] != null && pages[2] != null;
        }

        // First frame, animated flag and hotspot (added to x and y) of a mode. was: ui_update_cursor_mode (0x554f10)
        public static void ModeFrames(CursorMode mode, out int start, out bool animated, out int hotspot)
        {
            switch (mode)
            {
                case CursorMode.Hidden: start = 0x00; animated = false; hotspot = -16; return;
                case CursorMode.Unknown7: start = 0x10; animated = false; hotspot = -1; return;
                case CursorMode.Spell: start = 0x30; animated = true; hotspot = -16; return;
                case CursorMode.Item: start = 0x40; animated = true; hotspot = -30; return;
                case CursorMode.Talk: start = 0x50; animated = true; hotspot = -30; return;
                case CursorMode.Attack: start = 0x60; animated = true; hotspot = -1; return;
                case CursorMode.Unknown9: start = 0x70; animated = false; hotspot = -1; return;
                case CursorMode.Use: start = 0x80; animated = false; hotspot = -1; return;
                default: start = 0x20; animated = false; hotspot = -2; return;   // Normal, Hud, 8
            }
        }

        // Source rectangle of preset frame f: page 82 + f / 64, 8x8 grid of 32x32 cells.
        public static Rectangle FrameRect(int f, out int page)
        {
            page = f / 64;
            int cell = f % 64;
            return new Rectangle((cell % 8) * FrameSize, (cell / 8) * FrameSize, FrameSize, FrameSize);
        }

        public void Update(float realSeconds, CursorMode mode, bool buttonDown)
        {
            if (mode != Mode)
            {
                Mode = mode;
                frame = 0;
            }
            int start;
            bool animated;
            int hot;
            ModeFrames(mode, out start, out animated, out hot);
            // A still cursor finishes its current cycle and rests on its first frame.
            if (animated || buttonDown || frame > 0)
                frame += realSeconds / TickSeconds;
            if (frame >= 16)
                frame = animated || buttonDown ? frame % 16 : 0;
        }

        // Draws at window pixel (mx, my) for a window of width x height.
        public void Draw(SpriteBatch batch, int mx, int my, int width, int height)
        {
            if (!Visible || !Loaded())
                return;
            float s = Math.Min((float)width / ConsoleOverlay.VirtualWidth, (float)height / ConsoleOverlay.VirtualHeight);
            int start;
            bool animated;
            int hot;
            ModeFrames(Mode, out start, out animated, out hot);
            int page;
            Rectangle src = FrameRect(start + (int)frame, out page);
            int size = (int)Math.Round(FrameSize * s);
            int x = mx + (int)Math.Round(hot * s);
            int y = my + (int)Math.Round(hot * s);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            batch.Draw(pages[page], new Rectangle(x, y, size, size), src, Color.White);
            if (!string.IsNullOrEmpty(Label))
            {
                int scale = Math.Max(1, (int)Math.Round(s));
                int lx = x + size + 2;
                int ly = my + (int)(4 * s);
                int w = GalleryFont.Width(Label, scale);
                batch.Draw(white, new Rectangle(lx - 2, ly - 2, w + 4, GalleryFont.CellHeight * scale + 4), new Color(0, 0, 0) * 0.6f);
                font.Draw(batch, Label, lx, ly, scale, new Color(230, 200, 120));
            }
            batch.End();
        }
    }
}
