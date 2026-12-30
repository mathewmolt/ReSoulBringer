// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.DevTools;

namespace Soulbringer.Platform.MonoGame
{
    // MonoGame side of the developer console: keyboard into DevConsole, and drawing it as a translucent panel
    // over the top half of the 640x480 virtual HUD space (scaled uniformly and centred, plan.md "Display").
    // Toggle key: the key left of 1. Detected layout-independently: the typed character ('§' on Nordic layouts,
    // '`' on US) from Window.TextInput, plus the physical key as a fallback for layouts where it types nothing
    // (SDL reports it as OemTilde (SDL backquote); Oem8 / OemPipe are accepted too). Those characters are never typed.
    public class ConsoleOverlay
    {
        public const int VirtualWidth = 640;
        public const int VirtualHeight = 480;
        public const int PanelHeight = 240;
        public const int LineHeight = 9;
        const float RepeatDelay = 0.4f;
        const float RepeatEvery = 0.035f;

        public DevConsole Console;
        public System.Func<bool> SuppressInput;
        GalleryFont font;
        Texture2D white;
        List<char> typed = new List<char>();
        bool textToggle;
        float sinceTextToggle = 10;
        KeyboardState last;
        Keys repeatKey = Keys.None;
        float repeatTime;
        float blink;

        static readonly Keys[] ToggleKeys = { Keys.OemTilde, Keys.Oem8, Keys.OemPipe };
        static readonly Keys[] EditKeys = { Keys.Enter, Keys.Back, Keys.Delete, Keys.Left, Keys.Right, Keys.Home, Keys.End,
            Keys.Up, Keys.Down, Keys.Tab, Keys.PageUp, Keys.PageDown, Keys.Escape };
        static readonly ConsoleEditKey[] EditCodes = { ConsoleEditKey.Enter, ConsoleEditKey.Backspace, ConsoleEditKey.Delete, ConsoleEditKey.Left,
            ConsoleEditKey.Right, ConsoleEditKey.Home, ConsoleEditKey.End, ConsoleEditKey.Up, ConsoleEditKey.Down, ConsoleEditKey.Tab,
            ConsoleEditKey.PageUp, ConsoleEditKey.PageDown, ConsoleEditKey.Escape };

        public ConsoleOverlay(GameWindow window, DevConsole console)
        {
            Console = console;
            window.TextInput += OnTextInput;
            last = Keyboard.GetState();
        }

        public static bool IsToggleChar(char c)
        {
            return c == '§' || c == '`' || c == '½';   // § ; ` ; ½ (Shift+§ on Nordic layouts)
        }

        void OnTextInput(object sender, TextInputEventArgs e)
        {
            if (SuppressInput != null && SuppressInput()) return;
            if (IsToggleChar(e.Character))
            {
                textToggle = true;
                return;
            }
            if (Console.IsOpen)
                typed.Add(e.Character);
        }

        // Call once per frame before the game reads input. Returns true while the console is open (the game
        // should then ignore the keyboard and not advance).
        public bool Update(float dt, KeyboardState k)
        {
            if (SuppressInput != null && SuppressInput())
            {
                typed.Clear();
                textToggle = false;
                last = k;
                return false;
            }
            blink += dt;
            sinceTextToggle += dt;
            bool keyToggle = false;
            for (int i = 0; i < ToggleKeys.Length; i++)
            {
                if (k.IsKeyDown(ToggleKeys[i]) && !last.IsKeyDown(ToggleKeys[i]))
                    keyToggle = true;
            }
            if (textToggle)
            {
                Console.Toggle();
                textToggle = false;
                sinceTextToggle = 0;
            }
            else if (keyToggle && sinceTextToggle > 0.2f)
            {
                // The key typed nothing this frame; if its character arrives next frame it is ignored above.
                Console.Toggle();
                sinceTextToggle = 0;
            }
            if (!Console.IsOpen)
            {
                typed.Clear();
                last = k;
                return false;
            }
            for (int i = 0; i < typed.Count; i++)
                Console.Type(typed[i]);
            typed.Clear();
            for (int i = 0; i < EditKeys.Length; i++)
            {
                Keys key = EditKeys[i];
                if (!k.IsKeyDown(key))
                {
                    if (repeatKey == key)
                        repeatKey = Keys.None;
                    continue;
                }
                bool fire = false;
                if (!last.IsKeyDown(key))
                {
                    fire = true;
                    repeatKey = key;
                    repeatTime = -RepeatDelay;
                }
                else if (repeatKey == key && key != Keys.Enter && key != Keys.Escape && key != Keys.Tab)
                {
                    repeatTime += dt;
                    if (repeatTime >= RepeatEvery)
                    {
                        repeatTime = 0;
                        fire = true;
                    }
                }
                if (fire)
                {
                    Console.Key(EditCodes[i]);
                    blink = 0;
                }
            }
            last = k;
            return Console.IsOpen;
        }

        public void Draw(GraphicsDevice device, SpriteBatch batch, int width, int height)
        {
            if (!Console.IsOpen)
                return;
            if (font == null)
            {
                font = new GalleryFont(device);
                white = new Texture2D(device, 1, 1);
                white.SetData(new Color[] { Color.White });
            }
            float s = Math.Min((float)width / VirtualWidth, (float)height / VirtualHeight);
            float ox = (width - VirtualWidth * s) * 0.5f;
            float oy = (height - VirtualHeight * s) * 0.5f;
            int panelBottom = (int)(oy + PanelHeight * s);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            batch.Draw(white, new Rectangle(0, 0, width, panelBottom), new Color(8, 10, 16) * 0.78f);
            batch.Draw(white, new Rectangle(0, panelBottom, width, Math.Max(1, (int)s)), new Color(150, 120, 60));
            batch.End();

            Matrix m = Matrix.CreateScale(s, s, 1) * Matrix.CreateTranslation(ox, oy, 0);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, m);
            int inputY = PanelHeight - LineHeight - 3;
            int visible = (inputY - 4) / LineHeight;
            Console.PageLines = Math.Max(1, visible - 1);
            int last = Console.Lines.Count - 1 - Console.Scroll;
            int y = inputY - 4 - LineHeight;
            for (int i = last; i >= 0 && y >= 2; i--)
            {
                string line = Console.Lines[i];
                Color c = line.StartsWith("> ") ? new Color(230, 200, 120) : new Color(205, 205, 205);
                font.Draw(batch, Clip(line), 4, y, 1, c);
                y -= LineHeight;
            }
            if (Console.Scroll > 0)
            {
                string more = "-- " + Console.Scroll + " more below (PgDn) --";
                font.Draw(batch, more, VirtualWidth - 4 - GalleryFont.Width(more, 1), inputY - 4 - LineHeight, 1, new Color(150, 120, 60));
            }
            batch.Draw(white, new Rectangle(0, inputY - 3, VirtualWidth, 1), new Color(150, 120, 60) * 0.6f);
            string prompt = "] ";
            int px = 4 + font.Draw(batch, prompt, 4, inputY, 1, new Color(230, 200, 120));
            font.Draw(batch, Clip(Console.Input), px, inputY, 1, Color.White);
            if ((blink % 1.0f) < 0.6f)
            {
                int cx = px + Console.Cursor * GalleryFont.CellWidth;
                batch.Draw(white, new Rectangle(cx, inputY - 1, 1, GalleryFont.CellHeight), Color.White);
            }
            batch.End();
        }

        // Draws "fps N" in the top-right corner of the virtual space (--fps).
        public void DrawFps(GraphicsDevice device, SpriteBatch batch, int width, int height, float fps)
        {
            if (font == null)
            {
                font = new GalleryFont(device);
                white = new Texture2D(device, 1, 1);
                white.SetData(new Color[] { Color.White });
            }
            float s = Math.Min((float)width / VirtualWidth, (float)height / VirtualHeight);
            float ox = (width - VirtualWidth * s) * 0.5f;
            float oy = (height - VirtualHeight * s) * 0.5f;
            Matrix m = Matrix.CreateScale(s, s, 1) * Matrix.CreateTranslation(ox, oy, 0);
            string text = "fps " + ((int)Math.Round(fps)).ToString();
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, m);
            font.Draw(batch, text, VirtualWidth - 4 - GalleryFont.Width(text, 1), Console.IsOpen ? PanelHeight + 4 : 4, 1, Color.Yellow);
            batch.End();
        }

        // A one-line game message (locked door, talk placeholder) centred near the top of the virtual space
        // (until the HUD's message area takes it).
        public void DrawMessage(GraphicsDevice device, SpriteBatch batch, int width, int height, string text)
        {
            if (font == null)
            {
                font = new GalleryFont(device);
                white = new Texture2D(device, 1, 1);
                white.SetData(new Color[] { Color.White });
            }
            float s = Math.Min((float)width / VirtualWidth, (float)height / VirtualHeight);
            float ox = (width - VirtualWidth * s) * 0.5f;
            float oy = (height - VirtualHeight * s) * 0.5f;
            Matrix m = Matrix.CreateScale(s, s, 1) * Matrix.CreateTranslation(ox, oy, 0);
            string t = Clip(text);
            int w = GalleryFont.Width(t, 1);
            int x = (VirtualWidth - w) / 2, y = 40;
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, m);
            batch.Draw(white, new Rectangle(x - 4, y - 3, w + 8, GalleryFont.CellHeight + 5), new Color(0, 0, 0) * 0.6f);
            font.Draw(batch, t, x, y, 1, new Color(230, 200, 120));
            batch.End();
        }

        static string Clip(string s)
        {
            int max = (VirtualWidth - 16) / GalleryFont.CellWidth;
            return s.Length > max ? s.Substring(0, max) : s;
        }
    }
}
