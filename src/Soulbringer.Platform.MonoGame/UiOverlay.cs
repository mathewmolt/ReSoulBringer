// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.Ui;

namespace Soulbringer.Platform.MonoGame
{
    // MonoGame side of the HUD and menus (Soulbringer.Ui.UiFlow): mouse/keyboard -> UiInput in the virtual space,
    // the UiDrawList -> UiRenderer, and the 3D viewport for the Classic HUD mode. docs/mechanics/hud.md.
    public class UiOverlay
    {
        public UiFlow Flow = new UiFlow();
        UiRenderer renderer;

        // Where item models in the UI get their level texture pages.
        public void SetPageSource(System.Func<int, Texture2D> pages)
        {
            renderer.Page = pages;
        }
        public UiInput Input;
        public ItemNameTags ItemTags = new ItemNameTags();
        UiDrawList list = new UiDrawList();
        KeyboardState lastKeys;
        MouseState lastMouse;
        bool first = true;
        System.Text.StringBuilder typed = new System.Text.StringBuilder();

        public void OnTextInput(object sender, TextInputEventArgs e)
        {
            if (Flow.IsEditingSaveName()) typed.Append(e.Character);
        }

        public UiOverlay(GraphicsDevice device, string assetsDir)
        {
            string ui = Path.Combine(assetsDir, "ui");
            renderer = new UiRenderer(device, ui);
            Flow.Fonts = UiFonts.Load(Path.Combine(ui, "fonts"));
            renderer.Vector = VectorFont.Load();
            if (renderer.Vector != null)
                Flow.Fonts.Vector = renderer.Vector;
            Flow.Text = UiText.Load(Path.Combine(ui, "text", "english.json"));
        }

        // --togglehud off: the in-game HUD frame is not drawn, takes no clicks, and Classic mode's 3D view gets the
        // whole window. Menus are unaffected.
        public bool HudHidden;

        bool GameHudHidden()
        {
            return HudHidden && Flow.Screen == UiScreen.Game;
        }

        public bool Paused()
        {
            return Flow.IsPaused();
        }

        // The death screen: its texts are centred on the whole screen, not on the HUD's space.
        public bool CentreTexts;

        // Where the 640x480 space sits on the screen for the current screen and HUD mode.
        public VirtualScreen Placement(int width, int height)
        {
            if (Flow.Screen == UiScreen.Game && Flow.Settings.Hud == HudMode.Widescreen && !CentreTexts)
                return VirtualScreen.RightAnchored(width, height);
            return VirtualScreen.BottomAligned(width, height);
        }

        // The 3D view's rectangle: the whole screen, or (Classic) the original's 536x420 view inside the frame.
        public Rectangle WorldViewport(int width, int height)
        {
            if (Flow.Screen != UiScreen.Game || Flow.Settings.Hud != HudMode.Classic || HudHidden)
                return new Rectangle(0, 0, width, height);
            VirtualScreen v = VirtualScreen.Centred(width, height);
            int x = (int)System.Math.Round(v.OffsetX);
            int y = (int)System.Math.Round(v.OffsetY);
            return new Rectangle(x, y, (int)System.Math.Round(HudLayout.ViewWidth * v.Scale), (int)System.Math.Round(HudLayout.ViewHeight * v.Scale));
        }

        // True when the pointer is over the HUD frame (left clicks there are the HUD's, not the world's). The
        // widescreen fillers count: the rail left of the bar (x < 0, y >= 420) and above the panel (x >= 536, y < 0).
        public bool PointerOnHud(int width, int height, int mx, int my)
        {
            if (Flow.Screen != UiScreen.Game)
                return true;
            if (HudHidden)
                return false;
            VirtualScreen v = Placement(width, height);
            float x = v.ToVirtualX(mx), y = v.ToVirtualY(my);
            return Hud.OnFrame(x, y) && x <= VirtualScreen.Width;
        }

        public UiAction Update(float realSeconds, KeyboardState k, MouseState m, int width, int height, bool active)
        {
            if (first)
            {
                lastKeys = k;
                lastMouse = m;
                first = false;
            }
            VirtualScreen v = Placement(width, height);
            UiInput input = new UiInput();
            input.PointerX = v.ToVirtualX(m.X);
            input.PointerY = v.ToVirtualY(m.Y);
            input.PointerMoved = m.X != lastMouse.X || m.Y != lastMouse.Y;
            input.Click = active && m.LeftButton == ButtonState.Pressed && lastMouse.LeftButton == ButtonState.Released;
            input.PointerDown = m.LeftButton == ButtonState.Pressed;
            input.RightClick = active && m.RightButton == ButtonState.Pressed && lastMouse.RightButton == ButtonState.Released;
            input.LeftAlt = active && k.IsKeyDown(Keys.LeftAlt);
            input.Shift = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift);
            input.Wheel = active ? (m.ScrollWheelValue - lastMouse.ScrollWheelValue) / 120 : 0;
            input.PageUp = Edge(k, Keys.PageUp);
            input.PageDown = Edge(k, Keys.PageDown);
            input.Seconds = realSeconds;
            input.Text = active ? typed.ToString() : "";
            typed.Clear();
            Keys[] digitKeys = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };
            for (int d = 0; d < digitKeys.Length; d++)
            {
                if (active && Edge(k, digitKeys[d]))
                    input.Digit = d + 1;
            }
            input.Backspace = active && Edge(k, Keys.Back);
            input.Delete = active && Edge(k, Keys.Delete);
            input.Home = active && Edge(k, Keys.Home);
            input.End = active && Edge(k, Keys.End);
            bool editing = Flow.IsEditingSaveName();
            if (GameHudHidden())
                input.Click = input.PointerDown = input.RightClick = false;
            bool menu = Flow.Screen != UiScreen.Game;
            input.Escape = active && Edge(k, Keys.Escape);
            input.Enter = active && Edge(k, Keys.Enter) && !k.IsKeyDown(Keys.LeftAlt) && !k.IsKeyDown(Keys.RightAlt);
            // In game WASD walk; in menus they navigate too.
            input.Up = Edge(k, Keys.Up) || (menu && !editing && Edge(k, Keys.W));
            input.Down = Edge(k, Keys.Down) || (menu && !editing && Edge(k, Keys.S));
            input.Left = Edge(k, Keys.Left) || (menu && !editing && Edge(k, Keys.A));
            input.Right = Edge(k, Keys.Right) || (menu && !editing && Edge(k, Keys.D));
            if (menu && !editing && Edge(k, Keys.Space))
                input.Enter = true;
            if (menu && !editing && active)
            {
                input.PanX = (k.IsKeyDown(Keys.D) || k.IsKeyDown(Keys.Right) ? 1 : 0) - (k.IsKeyDown(Keys.A) || k.IsKeyDown(Keys.Left) ? 1 : 0);
                input.PanY = (k.IsKeyDown(Keys.S) || k.IsKeyDown(Keys.Down) ? 1 : 0) - (k.IsKeyDown(Keys.W) || k.IsKeyDown(Keys.Up) ? 1 : 0);
            }
            if (!active)
                input.Up = input.Down = input.Left = input.Right = input.Enter = false;
            if (!menu)
            {
                Flow.Hud.ToolTips = Flow.Settings.ToolTips;
                Flow.Hud.Update(realSeconds * Soulbringer.Play.PlaySession.GameTimeScale);
                if (active && !GameHudHidden())
                    HudKeys(k, input);   // before lastKeys = k: its Edge checks compare against the previous frame
            }
            lastKeys = k;
            lastMouse = m;
            Input = input;
            return Flow.Update(input);
        }

        // The item selector's keys (docs/mechanics/hud-actions.md B): 1..5 run action slot 0..4 (the original's Q..T,
        // now walking/interact keys), [ / ] previous / next item, Insert Home PageUp Delete End PageDown pick the list
        // (as the original). A right click on the HUD frame cancels an action waiting for its target.
        void HudKeys(KeyboardState k, UiInput input)
        {
            Hud hud = Flow.Hud;
            Keys[] slots = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5 };
            bool ctrl = k.IsKeyDown(Keys.LeftControl) || k.IsKeyDown(Keys.RightControl);   // Ctrl+digit: combos
            for (int i = 0; i < slots.Length; i++)
            {
                if (Edge(k, slots[i]) && !ctrl)
                {
                    hud.Refresh();
                    hud.Activate(i);
                }
            }
            if (Edge(k, Keys.OemOpenBrackets))
                hud.Items.Step(-1, hud.Inv, hud.Catalog, hud.Flags);
            if (Edge(k, Keys.OemCloseBrackets))
                hud.Items.Step(1, hud.Inv, hud.Catalog, hud.Flags);
            Keys[] modes = { Keys.Insert, Keys.Home, Keys.PageUp, Keys.Delete, Keys.End, Keys.PageDown };
            for (int i = 0; i < modes.Length; i++)
            {
                if (Edge(k, modes[i]))
                    hud.Items.SwitchMode(i, hud.Inv, hud.Catalog, hud.Flags);
            }
            if (input.RightClick && Hud.OnFrame(input.PointerX, input.PointerY) && hud.Cancel != null)
                hud.Cancel();
        }

        bool Edge(KeyboardState k, Keys key)
        {
            return k.IsKeyDown(key) && !lastKeys.IsKeyDown(key);
        }

        public void DrawItemTags(SpriteBatch batch, VirtualScreen placement)
        {
            list.Clear();
            ItemTags.Build(list, Flow.Fonts.Get(UiFonts.Hud));
            renderer.Draw(batch, list, placement);
        }

        public void Draw(SpriteBatch batch, int width, int height)
        {
            VirtualScreen v = Placement(width, height);
            if (GameHudHidden())
            {
                // no HUD, but the message line still shows (item gains during cutscenes)
                list.Clear();
                Flow.MessageFullWidth = true;
                Flow.BuildMessage(list);
                renderer.Draw(batch, list, v);
                return;
            }
            Flow.MessageFullWidth = false;
            Flow.Build(list, v.LeftEdge(), v.TopEdge());
            renderer.Draw(batch, list, v);
        }
    }
}
