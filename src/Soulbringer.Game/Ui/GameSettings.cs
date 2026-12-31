// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Ui
{
    // The options screen's settings. The first eight are the original's (soul.opt, ui_options_poll_input_and_dispatch
    // 0x448260: five cycled settings 0x6b80ec..0x6b80fc, three 0..100 volume sliders 0x6b8100/04/08); the rest are
    // the rebuild's display settings (design.md, "Modern display"). All are kept in options.ini (GameSettingsStore).
    public class GameSettings
    {
        public bool ToolTips = true;          // opt001
        public int Blood = 1;                 // opt004: 0 Off, 1 Normal, 2 Gore
        public int TextDelay = 2;             // opt023: 0 Click, 1 Low, 2 Medium, 3 High; Medium by default like the original
        public int Effects = 2;               // opteff: particle amount 0 Low, 1 Medium, 2 High
        public bool AlwaysRun = false;        // opteax -> MoveParams.AlwaysRun
        public int SoundFx = 100;             // opt014, 0..100
        public int Speech = 100;              // opt015
        public int Music = 100;               // opt016
        public HudMode Hud = HudMode.Widescreen;
        public bool Fullscreen = false;
        // NF-030 Retro look (Render/RetroLook.cs): the 3D view at RetroHeight lines, point-scaled up, optionally
        // quantised to 16-bit RGB565 with an ordered dither. Off by default; saved in options.ini (GameSettingsStore).
        public bool RetroLook = false;
        public int RetroHeight = Soulbringer.Render.RetroLook.DefaultHeight;
        public bool Retro16Bit = true;
        // NF-035 The title screen's music-note toggle: the frontend music (MenuMusic) on or off. Menu music only: the
        // in-game music and the Options music volume are not affected. Saved in options.ini (menu_music).
        public bool MenuMusic = true;

        // Rows (OptionsMenu ids) set for this run only, by a start switch or variable (--hud, SB_MUSIC, ...):
        // options.ini keeps its own value until the player changes the row.
        public readonly HashSet<string> ThisRun = new HashSet<string>();

        // The volume sliders (0..100) on the audio's 0..10 scale.
        // was: ui_options_poll_input_and_dispatch (0x448260), sys_load_soul_opt (0x631b80): VOL_A / VOL_B
        public void ApplyVolumes(Soulbringer.Audio.AudioSettings audio)
        {
            audio.Music = Music / 10.0f;
            audio.Effects = SoundFx / 10.0f;
        }

        // The options-menu row: 0 Off, 1 On (pixels only), 2 On + 16-bit colour.
        public int RetroMode
        {
            get { return !RetroLook ? 0 : Retro16Bit ? 2 : 1; }
            set
            {
                if (value != RetroMode) Soulbringer.Play.PlayEvents.Emit("retro", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                RetroLook = value != 0;
                if (value != 0)
                    Retro16Bit = value == 2;
            }
        }

        public static readonly string[] BloodKeys = { "optoff", "optnor", "optgor" };
        public static readonly string[] TextDelayKeys = { "optclk", "optlow", "optmed", "opt0hi" };
        public static readonly string[] EffectsKeys = { "optlow", "optmed", "opt0hi" };
        public static readonly string[] RetroModeLabels = { "Off", "Pixels", "16-bit" };
        public static readonly string[] OnOffKeys = { "optoff", "opt0on" };
    }
}
