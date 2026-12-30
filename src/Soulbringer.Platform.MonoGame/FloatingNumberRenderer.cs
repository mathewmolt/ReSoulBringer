// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.Ui;

namespace Soulbringer.Platform.MonoGame
{
    // Original bitmap art carries the red/green colour. Draw after the world, without depth occlusion.
    public class FloatingNumberRenderer
    {
        UiFonts fonts;
        UiRenderer renderer;
        UiDrawList list = new UiDrawList();

        public FloatingNumberRenderer(GraphicsDevice device, string assetsDir)
        {
            string ui = Path.Combine(assetsDir, "ui");
            fonts = UiFonts.Load(Path.Combine(ui, "fonts"));
            renderer = new UiRenderer(device, ui);
            foreach (string name in new string[] { "numr", "numg" })
            {
                UiFont font = fonts.Get(name);
                if (font != null) font.UnpairedGap = 1; // widget text: font spacing + 1 (0x4345a4)
            }
        }

        public void Draw(SpriteBatch batch, FloatingNumbers numbers, Viewport world, Matrix view, Matrix projection,
            int width, int height)
        {
            list.Cmds.Clear();
            VirtualScreen screen = VirtualScreen.Centred(width, height);
            // The original draws widgets in slot order, including when a freed low slot is reused.
            for (int slot = 0; slot < FloatingNumbers.Capacity; slot++)
            {
                FloatingNumber number = null;
                foreach (FloatingNumber active in numbers.Active)
                    if (active.Slot == slot) number = active;
                if (number == null) continue;
                UiFont font = fonts.Get(number.FontName());
                if (font == null) continue;
                Vector3 position = TerrainRenderer.ToXna(number.Position);
                Vector3 camera = Vector3.Transform(position, view);
                if (-camera.Z < FloatingNumbers.Near) continue;
                Vector3 point = world.Project(position, projection, view, Matrix.Identity);
                string text = number.Text();
                // Widget anchor 1: centre of the text box (0x6898a0 -> 0x621774).
                float x = screen.ToVirtualX((int)point.X) - (int)(font.Measure(text) * 0.5f);
                float y = screen.ToVirtualY((int)point.Y) - (int)(font.LineHeight * 0.5f);
                // ui_widget_draw (0x432094) pushes the box inside the full screen bounds.
                x = Math.Clamp(x, screen.ToVirtualX(0), screen.ToVirtualX(width) - font.Measure(text));
                y = Math.Clamp(y, screen.ToVirtualY(0), screen.ToVirtualY(height) - font.LineHeight);
                font.Draw(list, text, x, y, new Color32(255, 255, 255, 255));
            }
            renderer.Draw(batch, list, screen);
        }
    }
}
