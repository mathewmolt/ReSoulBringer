// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // The options screen on the opt art (768x512 idle set opt_u): five cycled settings, three volume sliders and the
    // buttons. In the game (the HUD's options button or Esc, ui_run_ingame_screen_loop screen 0xf) this is the
    // original's game menu: Load / Save / Quit in a row at 640x480 y 384.3..420 (x 83.3..175, 275..366.6,
    // 465..556.6) and Resume bottom centre (275..366.6, 440.6..476.2); from the title only Back (pan167) there.
    // Each button is the opt_d frame at optbmd UV (74,178) 110x38 (preset 0x1e4cb74) stretched over the frame
    // rect, with the label centred in the inset rect (+16.6, +9.4 .. -18.3, -9.4) over the frame's inner art
    // (preset 0x1e4cbbc / 0x1e4cbe0). Quit asks "Quit the game?" on the qu panel (213.3..426.6 x 120..300,
    // Yes 213.3..319.1 / No 320.8..426.6 x 232.5..300); Yes returns to the title screen (code 0xe), not the desktop.
    // Rows top to bottom: Blood, Effects, Tool Tips, Text Delay, Always Run; sliders: Music, Sound FX, Speech.
    // The rebuild's display settings (HUD mode, fullscreen, NF-030 retro look) sit side by side on one line (y 252..266) in the free band
    // between the rows and the sliders. Rects traced by running the lifted ui_build_options_screen (0x64f040) with stubbed queue calls.
    // was: ui_build_options_screen (0x64f040), ui_options_poll_input_and_dispatch (0x448260)
    public class OptionsMenu : MenuScreen
    {
        public GameSettings Settings;
        public bool InGame;
        public bool Confirming;                    // the Quit confirmation (0x1e4852c)
        MenuScreen confirm = new MenuScreen();
        public System.Action<int> Sound;           // UI sounds (host): 0x1cd click, 0x1ca no

        public const int SndClick = 0x1cd, SndDeny = 0x1ca;

        // The four game-menu buttons in the 640x480 virtual space (ui_build_options_screen constants).
        public static readonly UiRect LoadRect = new UiRect(83.3f, 384.3f, 175.0f, 420.0f);
        public static readonly UiRect SaveRect = new UiRect(275.0f, 384.3f, 366.6f, 420.0f);
        public static readonly UiRect QuitRect = new UiRect(465.0f, 384.3f, 556.6f, 420.0f);
        public static readonly UiRect ResumeRect = new UiRect(275.0f, 440.6f, 366.6f, 476.2f);

        public OptionsMenu(GameSettings settings, bool inGame)
        {
            Settings = settings;
            InGame = inGame;
            Background = "screens/opt_u";
            string[] ids = { "blood", "effects", "tooltips", "textdelay", "alwaysrun" };
            string[] labels = { "opt004", "opteff", "opt001", "opt023", "opteax" };
            string[][] choices = { GameSettings.BloodKeys, GameSettings.EffectsKeys, GameSettings.OnOffKeys,
                GameSettings.TextDelayKeys, GameSettings.OnOffKeys };
            int[] values = { settings.Blood, settings.Effects, settings.ToolTips ? 1 : 0, settings.TextDelay,
                settings.AlwaysRun ? 1 : 0 };
            for (int i = 0; i < 5; i++)
            {
                float y0 = 46 + 42 * i, y1 = 60 + 42 * i;
                Items.Add(MenuItem.Choice(ids[i], labels[i], UiRect.FromArt(256, y0, 356, y1), UiRect.FromArt(412, y0, 512, y1),
                    choices[i], values[i]));
            }
            Items.Add(MenuItem.Choice("hud", "HUD", UiRect.FromArt(112, 252, 152, 266), UiRect.FromArt(158, 252, 244, 266),
                new string[] { "Widescreen", "Classic" }, (int)settings.Hud));
            Items.Add(MenuItem.Choice("fullscreen", "Fullscreen", UiRect.FromArt(262, 252, 330, 266), UiRect.FromArt(334, 252, 374, 266),
                GameSettings.OnOffKeys, settings.Fullscreen ? 1 : 0));
            Items.Add(MenuItem.Choice("retro", "Retro look", UiRect.FromArt(398, 252, 468, 266), UiRect.FromArt(478, 252, 534, 266),
                GameSettings.RetroModeLabels, settings.RetroMode));
            string[] sids = { "music", "sfx", "speech" };
            string[] slabels = { "opt016", "opt014", "opt015" };
            int[] svalues = { settings.Music, settings.SoundFx, settings.Speech };
            for (int j = 0; j < 3; j++)
            {
                float y0 = 288 + 42 * j, y1 = 306 + 42 * j;
                Items.Add(MenuItem.Slider(sids[j], slabels[j], UiRect.FromArt(120, y0, 190, y1), UiRect.FromArt(210, y0, 558, y1), svalues[j]));
            }
            if (inGame)
            {
                Items.Add(MenuItem.Button("load", "opt020", LoadRect));
                Items.Add(MenuItem.Button("save", "opt021", SaveRect));
                Items.Add(MenuItem.Button("quit", "optqut", QuitRect));
                Items.Add(MenuItem.Button("resume", "optext", ResumeRect));
            }
            else
                Items.Add(MenuItem.Button("back", "pan167", ResumeRect));
            foreach (MenuItem m in Items)
            {
                if (m.Kind == MenuItemKind.Button)
                    m.ValueRect = LabelRect(m.Rect);
            }
            Focus = 0;
            confirm.Items.Add(MenuItem.Button("quit_title", "optlso", new UiRect(213.3f, 232.5f, 319.1f, 300.0f)));
            confirm.Items.Add(MenuItem.Button("quit_no", "optlsn", new UiRect(320.8f, 232.5f, 426.6f, 300.0f)));
            confirm.Focus = 1;
        }

        // The label rect inside a button frame: (291.6, 450.0, 348.3, 466.8) in the Resume frame.
        public static UiRect LabelRect(UiRect frame)
        {
            return new UiRect(frame.X0 + 16.6f, frame.Y0 + 9.4f, frame.X1 - 18.3f, frame.Y1 - 9.4f);
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        public override MenuEvent Handle(UiInput input)
        {
            if (Confirming)
            {
                MenuEvent c = confirm.Handle(input);
                if (c.Kind == MenuEventKind.Back || (c.Kind == MenuEventKind.Activate && c.Item.Id == "quit_no"))
                {
                    Play(SndDeny);
                    Confirming = false;
                    return new MenuEvent();
                }
                if (c.Kind == MenuEventKind.Activate)
                    Play(SndClick);
                return c;
            }
            MenuEvent e = base.Handle(input);
            if (e.Kind == MenuEventKind.Activate)
            {
                Play(SndClick);
                if (e.Item.Id == "quit")
                {
                    Confirming = true;
                    confirm.Focus = 1;
                    return new MenuEvent();
                }
            }
            if (e.Kind == MenuEventKind.Changed)
                Apply(e.Item);
            return e;
        }

        // The display rows follow a change made with a key while the screen is open (F11, F4).
        public void ShowDisplay()
        {
            Find("fullscreen").Value = Settings.Fullscreen ? 1 : 0;
            Find("retro").Value = Settings.RetroMode;
        }

        void Apply(MenuItem m)
        {
            Settings.ThisRun.Remove(m.Id);   // the player's own choice from here on: saved
            switch (m.Id)
            {
                case "tooltips": Settings.ToolTips = m.Value == 1; break;
                case "blood": Settings.Blood = m.Value; break;
                case "textdelay": Settings.TextDelay = m.Value; break;
                case "effects": Settings.Effects = m.Value; break;
                case "alwaysrun": Settings.AlwaysRun = m.Value == 1; break;
                case "hud": Settings.Hud = (HudMode)m.Value; break;
                case "fullscreen": Settings.Fullscreen = m.Value == 1; break;
                case "retro": Settings.RetroMode = m.Value; break;
                case "sfx": Settings.SoundFx = m.Value; break;
                case "speech": Settings.Speech = m.Value; break;
                case "music": Settings.Music = m.Value; break;
            }
        }

        // Button frames (opt_d's middle frame, preset 0x1e4cb74) and their inner art (0x1e4cbbc idle / 0x1e4cbe0
        // focused) under the labels.
        protected override void BuildUnderItems(UiDrawList list)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Kind != MenuItemKind.Button)
                    continue;
                list.Image("screens/opt_d", 330, 434, 110, 38, Items[i].Rect);
                if (i == Focus)
                    list.Image("screens/opt_d", 350, 444, 68, 18, LabelRect(Items[i].Rect));
                else
                    list.Image("screens/opt_d", 120, 444, 68, 18, LabelRect(Items[i].Rect));
            }
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            base.Build(list, fonts, text);
            if (!Confirming)
                return;
            list.ModalBackdrop();
            list.Image("screens/confirm", 0, 0, 256, 192, new UiRect(213.3f, 120.0f, 426.6f, 300.0f));
            UiFont font = fonts.Get(UiFonts.Menu);
            if (font != null)
                font.DrawCentred(list, text.Get("rb_quit_to_main_menu"), UiRect.FromArt(284, 165, 484, 195), Normal);
            confirm.Build(list, fonts, text);
        }
    }
}
