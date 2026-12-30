// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The frontend main menu (title screen). was: ui_build_frontend_menu_screen (0x6647b0), ui_frontend_menu_handle_click
    // (0x425f10). Five entries centred in the fe art's slots at 768x512 x 289..478, y 81 + 75*i .. 130 + 75*i
    // (New Game, Load Game, Options, Credits, Quit), magc font; the copyright line right-aligned at the bottom.
    // Quit opens the confirmation page: "Quit the game?" over a panel 256..512 x 128..320, Yes 256..383 /
    // No 385..512 at y 248..320 (the original then fades out and exits).
    public class TitleMenu : MenuScreen
    {
        public bool Confirming;

        // "v0.1.0+abc1234": the assembly's informational version, commit hash shortened to 7.
        public static readonly string VersionText = MakeVersion();

        static string MakeVersion()
        {
            var a = (System.Reflection.AssemblyInformationalVersionAttribute)System.Attribute.GetCustomAttribute(
                typeof(TitleMenu).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            string v = a != null ? a.InformationalVersion : "0.0.0";
            int plus = v.IndexOf('+');
            if (plus >= 0 && v.Length > plus + 8)
                v = v.Substring(0, plus + 8);
            return "v" + v;
        }
        MenuScreen confirm = new MenuScreen();
        public GameSettings Settings;                  // NF-035: the note toggle shows Settings.MenuMusic

        // NF-035 The music-note toggle, top right over the fe art's outer ring (no such icon in the original's UI pages,
        // so a pixel note in the menu's gold; off = grey with a red slash).
        public static readonly UiRect MusicToggleRect = new UiRect(610, 8, 632, 30);   // 22 px (70 % of the first 32 px plate)
        static readonly string[] NoteBitmap =
        {
            ".....##...",
            ".....###..",
            ".....#.##.",
            ".....#..##",
            ".....#...#",
            ".....#...#",
            ".....#..#.",
            ".....#....",
            ".....#....",
            "..####....",
            ".#####....",
            "######....",
            "#####.....",
            ".###......",
        };

        public TitleMenu()
        {
            Background = "screens/fe_u";
            string[] ids = { "new", "load", "options", "credits", "quit" };
            string[] keys = { "opt0ng", "opt0lg", "optopt", "optcrd", "optqut" };
            for (int i = 0; i < 5; i++)
                Items.Add(MenuItem.Button(ids[i], keys[i], UiRect.FromArt(289, 81 + 75 * i, 478, 130 + 75 * i)));
            MenuItem note = MenuItem.Button("music_toggle", "", MusicToggleRect);
            note.ArtOnly = true;
            note.PointerOnly = true;
            Items.Add(note);
            Focus = 0;
            confirm.Items.Add(MenuItem.Button("quit_yes", "optlso", UiRect.FromArt(256, 248, 383, 320)));
            confirm.Items.Add(MenuItem.Button("quit_no", "optlsn", UiRect.FromArt(385, 248, 512, 320)));
            confirm.Focus = 1;
        }

        public override MenuEvent Handle(UiInput input)
        {
            if (Confirming)
            {
                MenuEvent e = confirm.Handle(input);
                if (e.Kind == MenuEventKind.Back || (e.Kind == MenuEventKind.Activate && e.Item.Id == "quit_no"))
                {
                    Confirming = false;
                    return new MenuEvent();
                }
                return e;
            }
            MenuEvent ev = base.Handle(input);
            if (ev.Kind == MenuEventKind.Activate && ev.Item.Id == "quit")
            {
                Confirming = true;
                confirm.Focus = 1;
                return new MenuEvent();
            }
            return ev;
        }

        public bool MusicOn()
        {
            return Settings == null || Settings.MenuMusic;
        }

        void BuildMusicToggle(UiDrawList list)
        {
            UiRect r = MusicToggleRect;
            bool focused = Focus >= 0 && Focus < Items.Count && Items[Focus].Id == "music_toggle";
            bool on = MusicOn();
            Color32 frame = focused ? new Color32(255, 230, 150, 255) : new Color32(196, 160, 72, 255);
            list.Fill(r, new Color32(0, 0, 0, 230));
            list.Fill(new UiRect(r.X0, r.Y0, r.X1, r.Y0 + 1), frame);
            list.Fill(new UiRect(r.X0, r.Y1 - 1, r.X1, r.Y1), frame);
            list.Fill(new UiRect(r.X0, r.Y0, r.X0 + 1, r.Y1), frame);
            list.Fill(new UiRect(r.X1 - 1, r.Y0, r.X1, r.Y1), frame);
            Color32 ink = on ? (focused ? Lit : new Color32(240, 210, 120, 255)) : new Color32(165, 165, 165, 255);
            const float px = 1.4f;
            float ox = r.X0 + (r.Width - NoteBitmap[0].Length * px) / 2, oy = r.Y0 + (r.Height - NoteBitmap.Length * px) / 2;
            for (int y = 0; y < NoteBitmap.Length; y++)
            {
                for (int x = 0; x < NoteBitmap[y].Length; x++)
                {
                    if (NoteBitmap[y][x] == '#')
                        list.Fill(new UiRect(ox + x * px, oy + y * px, ox + (x + 1) * px, oy + (y + 1) * px), ink);
                }
            }
            if (on)
                return;
            // Off: a red slash from the top right to the bottom left corner, in 2 px steps.
            Color32 red = new Color32(200, 40, 30, 255);
            for (float t = 3; t <= r.Width - 5; t += 1)
                list.Fill(new UiRect(r.X1 - 3 - t - 1, r.Y0 + 2 + t, r.X1 - 3 - t + 2, r.Y0 + 2 + t + 2), red);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            base.Build(list, fonts, text);
            BuildMusicToggle(list);
            UiFont small = fonts.Get(UiFonts.Hud);
            if (small != null)
            {
                string cop = text.Get("pancop");
                float right = 768 * UiRect.ArtScaleX - 4;
                small.Draw(list, cop, right - small.Measure(cop), 510 * UiRect.ArtScaleY - small.LineHeight, Normal);
                // Rebuild: the version (semver + short commit) bottom-left.
                // Drawn 1.2x with 2 px between letters so the tiny 5 px font stays readable.
                const float vs = 1.2f;
                float pen = 4, vy = 510 * UiRect.ArtScaleY - small.LineHeight * vs;
                foreach (char c in VersionText)
                {
                    string s = c.ToString();
                    small.Draw(list, s, pen, vy, Normal, vs);
                    pen += small.Measure(s, vs) + 2f;
                }
            }
            if (!Confirming)
                return;
            // Panel art: qu.bin (texture slot 0x0b, loaded with the frontend set by gfx_tex_load_frontend_set
            // 0x631a00), UV preset 0x1e4cd24 = 0,0 256x192 drawn 1:1 into 256..512 x 128..320 as an ordinary
            // opaque textured quad. Only the rounded corners are colour-keyed (palette index 0); the interior is
            // opaque, and the original draws no dim behind it. The Yes/No buttons use qd.bin (slot 0x0c, UV
            // 0/129,120 127x72), which is byte-identical to qu, so the panel already shows them.
            list.ModalBackdrop();
            list.Image("screens/confirm", 0, 0, 256, 192, UiRect.FromArt(256, 128, 512, 320));
            UiFont font = fonts.Get(UiFonts.Menu);
            if (font != null)
                font.DrawCentred(list, text.Get("optqt2"), UiRect.FromArt(284, 165, 484, 195), Normal);
            confirm.Build(list, fonts, text);
        }
    }
}
