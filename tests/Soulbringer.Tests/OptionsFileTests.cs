// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Audio;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // The options are kept between starts, as the original keeps its eight in data/soul.opt (options.ini, GameSettingsStore).
    public class OptionsFileTests : IDisposable
    {
        readonly string dir = Path.Combine(Path.GetTempPath(), "sb-options-" + Guid.NewGuid().ToString("N"));
        readonly string path;

        public OptionsFileTests()
        {
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "options.ini");
        }

        public void Dispose()
        {
            Directory.Delete(dir, true);
        }

        GameSettings NextStart()
        {
            GameSettings s = new GameSettings();
            GameSettingsStore.Load(s, path);
            return s;
        }

        // Every row of the options screen, changed there, is what the next start's options screen shows.
        [Fact]
        public void EveryRowIsKeptBetweenStarts()
        {
            GameSettings s = new GameSettings();
            UiFlow flow = new UiFlow { Settings = s };
            flow.OpenGameMenu();
            OptionsMenu menu = (OptionsMenu)flow.Menu;
            OptionsMenu untouched = new OptionsMenu(new GameSettings(), true);
            int rows = 0;
            foreach (MenuItem m in menu.Items)
            {
                if (m.Kind != MenuItemKind.Choice && m.Kind != MenuItemKind.Slider)
                    continue;
                menu.Focus = menu.Items.IndexOf(m);
                Assert.Equal(UiAction.SettingsChanged, flow.Update(new UiInput { Left = true }));
                Assert.NotEqual(untouched.Find(m.Id).Value, m.Value);
                rows++;
            }
            Assert.Equal(11, rows);
            Assert.True(GameSettingsStore.Save(s, path));
            OptionsMenu next = new OptionsMenu(NextStart(), true);
            foreach (MenuItem m in menu.Items)
                Assert.Equal(m.Id + " " + m.Value, m.Id + " " + next.Find(m.Id).Value);
        }

        [Fact]
        public void ValuesOutOfRangeLeaveTheDefaults()
        {
            File.WriteAllText(path, "text_delay=4\neffects=-1\nmusic=101\nsound_fx=loud\nspeech=\nhud=round\nfullscreen=maybe\ntool_tips=2\nalways_run=x\n");
            GameSettings s = NextStart(), d = new GameSettings();
            Assert.Equal(d.TextDelay, s.TextDelay);
            Assert.Equal(d.Effects, s.Effects);
            Assert.Equal(d.Music, s.Music);
            Assert.Equal(d.SoundFx, s.SoundFx);
            Assert.Equal(d.Speech, s.Speech);
            Assert.Equal(d.Hud, s.Hud);
            Assert.Equal(d.Fullscreen, s.Fullscreen);
            Assert.Equal(d.ToolTips, s.ToolTips);
            Assert.Equal(d.AlwaysRun, s.AlwaysRun);
        }

        // --hud classic for one run: another option's change does not write it; the player's own change does.
        [Fact]
        public void AStartSwitchHoldsForItsRunOnly()
        {
            File.WriteAllText(path, "hud=widescreen\nmusic=60\n");
            GameSettings s = NextStart();
            s.Hud = HudMode.Classic;
            s.ThisRun.Add("hud");
            UiFlow flow = new UiFlow { Settings = s };
            flow.OpenGameMenu();
            OptionsMenu menu = (OptionsMenu)flow.Menu;
            menu.Focus = menu.Items.IndexOf(menu.Find("music"));
            flow.Update(new UiInput { Left = true });
            GameSettingsStore.Save(s, path);
            Assert.Equal(HudMode.Classic, s.Hud);
            Assert.Equal(50, NextStart().Music);
            Assert.Equal(HudMode.Widescreen, NextStart().Hud);
            menu.Focus = menu.Items.IndexOf(menu.Find("hud"));
            flow.Update(new UiInput { Left = true });
            flow.Update(new UiInput { Left = true });
            GameSettingsStore.Save(s, path);
            Assert.Equal(HudMode.Classic, NextStart().Hud);
        }

        [Fact]
        public void TheSlidersSetTheVolumes()
        {
            AudioSettings audio = new AudioSettings();
            new GameSettings { Music = 40, SoundFx = 0 }.ApplyVolumes(audio);
            Assert.Equal(0.4f, audio.MusicGain(), 3);
            Assert.Equal(0.0f, audio.EffectsGain());
        }

        // F11 / F4 while the options screen is open.
        [Fact]
        public void TheDisplayRowsFollowTheKeys()
        {
            GameSettings s = new GameSettings();
            OptionsMenu menu = new OptionsMenu(s, true);
            s.Fullscreen = true;
            s.RetroLook = true;
            menu.ShowDisplay();
            Assert.Equal(1, menu.Find("fullscreen").Value);
            Assert.Equal(2, menu.Find("retro").Value);
        }
    }
}
