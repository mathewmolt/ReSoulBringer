// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Ui;

namespace Soulbringer.Platform.MonoGame
{
    // MonoGame side of the dialogue (Soulbringer.Dialogue): feeds the advance key (Space / Enter; the original's
    // bindable speech key 0x202f565), the mouse and real time, and draws DialogueView through a UiRenderer in the
    // same 640x480 placement as the HUD. Portraits come from assets/textures/ports. docs/mechanics/dialogue.md.
    public class DialogueOverlay
    {
        public DialogueSystem Dialogue = new DialogueSystem();
        UiRenderer renderer;
        UiFonts fonts;
        UiDrawList list = new UiDrawList();
        MouseState lastMouse;

        public DialogueOverlay(GraphicsDevice device, string assetsDir, string language)
        {
            string ui = Path.Combine(assetsDir, "ui");
            renderer = new UiRenderer(device, ui);
            fonts = UiFonts.Load(Path.Combine(ui, "fonts"));
            string dir = Path.Combine(assetsDir, "dialogue");
            Dialogue.Language = language;
            Dialogue.Text = DialogueText.Load(dir, language);
            Dialogue.Speakers = SpeakerTable.Load(dir);
            Dialogue.AudioFiles = AudioIndex.Load(Path.Combine(assetsDir, "audio"));
        }

        // simulated: the game ticks step the dialogue (ScriptWorld.Tick); the keys are only fed to it.
        public void Update(float dt, KeyboardState k, MouseState m, VirtualScreen v, bool simulated)
        {
            bool key = k.IsKeyDown(Keys.Space) || k.IsKeyDown(Keys.Enter);
            bool mouse = m.LeftButton == ButtonState.Pressed;
            if (Dialogue.Choosing)
            {
                bool click = mouse && lastMouse.LeftButton == ButtonState.Released;
                int entry = DialogueView.ChoiceAt(fonts.Get(DialogueView.Font), Dialogue, v.ToVirtualY(m.Y));
                Dialogue.PointChoice(entry, click);
            }
            if (simulated)
                Dialogue.Feed(key, mouse);
            else
                Dialogue.Update(dt, key, mouse);
            lastMouse = m;
        }

        // True while the dialogue wants the mouse (choice menu up).
        public bool TakesMouse()
        {
            return Dialogue.Choosing;
        }

        public void Draw(SpriteBatch batch, VirtualScreen v)
        {
            Draw(batch, v, null, false);
        }

        // With the epilogue: its portrait panels under the conversation / EpiText subtitle, the credits over it.
        public void Draw(SpriteBatch batch, VirtualScreen v, Epilogue epilogue, bool widescreen)
        {
            list.Clear();
            EpilogueView.BuildPanels(list, epilogue, widescreen);
            DialogueView.Build(list, fonts, Dialogue, false);
            EpilogueView.BuildCredits(list, fonts, epilogue, widescreen);
            renderer.Draw(batch, list, v);
        }
    }
}
