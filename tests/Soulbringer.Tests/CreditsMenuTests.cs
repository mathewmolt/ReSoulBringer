// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-034 the title's Credits sub-menu, NF-035 the frontend music and its note toggle.
    public class CreditsMenuTests
    {
        static UiInput Key(string k)
        {
            UiInput i = new UiInput();
            i.PointerX = -100;
            i.PointerY = -100;
            if (k == "enter") i.Enter = true;
            if (k == "esc") i.Escape = true;
            if (k == "down") i.Down = true;
            if (k == "up") i.Up = true;
            return i;
        }

        static UiInput Click(UiRect r)
        {
            UiInput i = new UiInput();
            i.PointerX = (r.X0 + r.X1) * 0.5f;
            i.PointerY = (r.Y0 + r.Y1) * 0.5f;
            i.PointerMoved = true;
            i.Click = true;
            i.PointerDown = true;
            return i;
        }

        // The book's panel buttons act on release (PanelButtons), as in the spellbook.
        static void Press(UiFlow flow, UiRect r)
        {
            flow.Update(Click(r));
            UiInput up = Click(r);
            up.Click = false;
            up.PointerDown = false;
            flow.Update(up);
        }

        static UiFonts BookFonts()
        {
            Soulbringer.Formats.Ui.FontFile file = new Soulbringer.Formats.Ui.FontFile { MaxExtent = 12 };
            for (int ch = 32; ch < 256; ch++)
                file.Glyphs.Add(new Soulbringer.Formats.Ui.FontGlyph { Code = ch, Width = 7, Height = 12, Page = 78 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Panel, new UiFont(file));
            fonts.Add(UiFonts.Menu, new UiFont(file));
            return fonts;
        }

        [Fact]
        public void LicensingUsesTheSpellbookLayoutAndPaginatesAllText()
        {
            UiFlow flow = TitleFlow();
            CreditsMenu c = OpenCredits(flow);
            flow.Update(Click(c.Find("licensing").Rect));
            Assert.Equal(CreditsMenu.Page.Licensing, c.Shown);
            UiFonts fonts = BookFonts();
            UiDrawList list = new UiDrawList();
            c.Build(list, fonts, new UiText());
            Assert.Equal(SpellBookScreen.Book, list.Cmds[0].Image);
            Assert.Contains(list.Cmds, d => d.Text == "Licensing" || (d.Image != null && d.Image.StartsWith("fonts/")));
            Assert.DoesNotContain(list.Cmds, d => d.Image == "screens/fe_u" || d.Image == "screens/opt_u");
            Assert.True(c.PageCount() > 1);
            // Every wrapped line is on exactly one page, in order; no page overflows the book's body.
            int per = CreditsMenu.LinesPerPage(fonts.Get(UiFonts.Panel));
            List<string> all = new List<string>();
            for (int i = 0; i < c.PageCount(); i++)
            {
                List<string> page = c.PageLines(i);
                Assert.InRange(page.Count, 1, per);
                Assert.NotEqual("", page[0]);
                all.AddRange(page);
            }
            string joined = string.Join("\n", all);
            foreach (FrontendData.Paragraph p in FrontendData.ParsePage(FrontendData.Read(FrontendData.LicensingFile)))
                foreach (string w in p.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    Assert.Contains(w, joined);
            foreach (string l in all)
                Assert.True(fonts.Get(UiFonts.Panel).Measure(l) <= SpellBookScreen.BodyWidth() + 1, l);
            // Navigation: right button / wheel forward, left button / book edge back, clamped at both ends.
            Press(flow, CreditsMenu.NextRect);
            Assert.Equal(1, c.PageIndex);
            flow.Update(new UiInput { PointerX = 300, PointerY = 200, Wheel = -1 });
            Assert.Equal(System.Math.Min(2, c.PageCount() - 1), c.PageIndex);
            Press(flow, CreditsMenu.PrevRect);
            Press(flow, SpellBookScreen.LeftEdge);
            Assert.Equal(System.Math.Max(0, System.Math.Min(2, c.PageCount() - 1) - 2), c.PageIndex);
            for (int i = 0; i < 5; i++) Press(flow, CreditsMenu.PrevRect);
            Assert.Equal(0, c.PageIndex);
            for (int i = 0; i < c.PageCount() + 5; i++) flow.Update(Key("down"));
            Assert.Equal(c.PageCount() - 1, c.PageIndex);
            flow.Update(Key("esc"));
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            Assert.Equal(UiScreen.Credits, flow.Screen);
        }

        static UiInput Tick(float seconds)
        {
            UiInput i = Key("");
            i.Seconds = seconds;
            return i;
        }

        static UiFlow TitleFlow()
        {
            UiFlow flow = new UiFlow();
            flow.Open(UiScreen.Title);
            return flow;
        }

        static CreditsMenu OpenCredits(UiFlow flow)
        {
            Assert.Equal(UiAction.None, flow.Update(Click(flow.Menu.Find("credits").Rect)));
            Assert.Equal(UiScreen.Credits, flow.Screen);
            return (CreditsMenu)flow.Menu;
        }

        [Fact]
        public void CreditsOpensTheSubMenuOnTheTitleArtAndBackReturns()
        {
            UiFlow flow = TitleFlow();
            List<int> sounds = new List<int>();
            flow.InventorySound = delegate(int id) { sounds.Add(id); };
            CreditsMenu c = OpenCredits(flow);
            Assert.Equal(0x1cd, sounds[0]);                     // 0x425f10 entry 3
            Assert.True(flow.InFrontend());
            Assert.Equal("screens/fe_u", c.Background);
            Assert.Equal(CreditsMenu.Ids, c.Items.ConvertAll(m => m.Id).ToArray());
            for (int i = 0; i < 5; i++)
                Assert.Equal(UiRect.FromArt(289, 81 + 75 * i, 478, 130 + 75 * i), c.Items[i].Rect);   // the title's slots
            flow.Update(Click(c.Find("back").Rect));
            Assert.Equal(UiScreen.Title, flow.Screen);
            OpenCredits(flow);
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Title, flow.Screen);
        }

        [Fact]
        public void TrailerPlaysWhenAvailableAndExplainsWhenNot()
        {
            UiFlow flow = TitleFlow();
            string why = "Playing the intro movie needs FFmpeg.";
            flow.TrailerUnavailable = () => why;
            CreditsMenu c = OpenCredits(flow);
            Assert.Equal(UiAction.None, flow.Update(Click(c.Find("cinematic").Rect)));
            Assert.Equal(why, c.Notice);
            Assert.True(c.Find("cinematic").Dimmed);
            Assert.False(flow.TrailerPlaying);
            flow.Update(Key("enter"));                          // OK closes the panel
            Assert.Null(c.Notice);
            Assert.Equal(UiScreen.Credits, flow.Screen);
            why = null;
            Assert.Equal(UiAction.PlayTrailer, flow.Update(Click(c.Find("cinematic").Rect)));
            Assert.False(c.Find("cinematic").Dimmed);
            Assert.True(flow.TrailerPlaying);
            Assert.False(flow.InFrontend() && !flow.TrailerPlaying);
            flow.TrailerDone();
            Assert.False(flow.TrailerPlaying);
            Assert.Equal(UiScreen.Credits, flow.Screen);
        }

        [Fact]
        public void OriginalCreditsRollEndsOnAKeyOrAtItsEnd()
        {
            UiFlow flow = TitleFlow();
            flow.OriginalCredits = () => FrontendData.ParseRoll("Line one\nLeft | Right\n\nLast", CreditsMenu.RollLineHeight);
            CreditsMenu c = OpenCredits(flow);
            flow.Update(Click(c.Find("original_credits").Rect));
            Assert.Equal(CreditsMenu.Page.OriginalRoll, c.Shown);
            Assert.False(c.Roll.CreditsPaused);
            flow.Update(Tick(1.0f));
            Assert.Equal(CreditsMenu.Page.OriginalRoll, c.Shown);
            flow.Update(Key("esc"));                            // a key ends it: back to the sub-menu, not the title
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            Assert.Equal(UiScreen.Credits, flow.Screen);
            flow.Update(Click(c.Find("original_credits").Rect));
            for (int i = 0; i < 400 && c.Shown != CreditsMenu.Page.Menu; i++)
                flow.Update(Tick(0.1f));                        // 50 px/s: the four rows leave in about 13 s
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            // No game files: the panel says so.
            flow.OriginalCredits = () => null;
            c = OpenCreditsAgain(flow);
            flow.Update(Click(c.Find("original_credits").Rect));
            Assert.NotNull(c.Notice);
        }

        static CreditsMenu OpenCreditsAgain(UiFlow flow)
        {
            flow.Update(Key("esc"));
            return OpenCredits(flow);
        }

        [Fact]
        public void RemakeCreditsAndLicensingOpenFromTheirDataFiles()
        {
            UiFlow flow = TitleFlow();
            CreditsMenu c = OpenCredits(flow);
            flow.Update(Click(c.Find("remake_credits").Rect));
            Assert.Equal(CreditsMenu.Page.RemakeRoll, c.Shown);
            Assert.Contains(c.Roll.CreditText.Table.Values, v => v.StartsWith("With thanks to everyone"));
            flow.Update(Click(new UiRect(300, 200, 310, 210)));
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            flow.Update(Click(c.Find("licensing").Rect));
            Assert.Equal(CreditsMenu.Page.Licensing, c.Shown);
            flow.Update(Key("esc"));
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            flow.Update(Click(c.Find("licensing").Rect));
            Press(flow, CreditsMenu.BackRect);
            Assert.Equal(CreditsMenu.Page.Menu, c.Shown);
            Assert.Equal(UiScreen.Credits, flow.Screen);
        }

        [Fact]
        public void CreditsDataFilesLoad()
        {
            string remake = FrontendData.Read(FrontendData.RemakeCreditsFile);
            string licensing = FrontendData.Read(FrontendData.LicensingFile);
            Assert.NotNull(remake);
            Assert.NotNull(licensing);
            Epilogue roll = FrontendData.ParseRoll(remake, CreditsMenu.RollLineHeight);
            Assert.True(roll.Credits.Count > 10);
            Assert.NotNull(roll.Credits[roll.Credits.Count - 1].Left);   // the last row is text: the roll can end
            Assert.Contains(roll.Credits, r => r.Left != null && r.Right != null);
            foreach (string v in roll.CreditText.Table.Values)
                Assert.All(v, ch => Assert.True(ch < 256, "Latin-1 only: " + v));
            Assert.Contains(roll.CreditText.Table.Values, v => v.Contains("Gremlin Interactive"));
            List<FrontendData.Paragraph> page = FrontendData.ParsePage(licensing);
            Assert.Contains(page, p => p.Heading && p.Text.Contains("work in progress"));
            Assert.Contains(page, p => p.Text.Contains("GNU General Public License"));
            Assert.Contains(page, p => p.Text.Contains("legally owned copy"));
            foreach (FrontendData.Paragraph p in page)
                Assert.All(p.Text, ch => Assert.True(ch < 256, "Latin-1 only: " + p.Text));
        }

        // Every NuGet package the shipped projects reference is named on the licensing page.
        [Fact]
        public void LicensingNamesEveryShippedPackage()
        {
            string licensing = FrontendData.Read(FrontendData.LicensingFile);
            DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "src", "Soulbringer.Game")))
                d = d.Parent;
            Assert.NotNull(d);
            int packages = 0;
            foreach (string proj in Directory.GetFiles(Path.Combine(d.FullName, "src"), "*.csproj", SearchOption.AllDirectories))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(proj), "PackageReference Include=\"([^\"]+)\" Version=\"([^\"]+)\""))
                {
                    packages++;
                    Assert.Contains(m.Groups[1].Value + " " + m.Groups[2].Value, licensing);
                }
            }
            Assert.True(packages >= 2);
        }

        [Fact]
        public void MusicToggleFlipsAndPersists()
        {
            UiFlow flow = TitleFlow();
            TitleMenu t = (TitleMenu)flow.Menu;
            Assert.True(t.MusicOn());
            Assert.Equal(UiAction.SettingsChanged, flow.Update(Click(TitleMenu.MusicToggleRect)));
            Assert.False(flow.Settings.MenuMusic);
            Assert.False(t.MusicOn());
            Assert.Equal(UiScreen.Title, flow.Screen);
            // Up / Down keep the original five entries' wrap (the toggle is pointer-only).
            t.Focus = 0;
            flow.Update(Key("up"));
            Assert.Equal("quit", t.Items[t.Focus].Id);
            string path = Path.Combine(Path.GetTempPath(), "sb-nf035-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                File.WriteAllText(path, "retro_look=1\nother=keep\n");
                Assert.True(GameSettingsStore.Save(flow.Settings, path));
                string text = File.ReadAllText(path);
                Assert.Contains("menu_music=0", text);
                Assert.Contains("other=keep", text);
                GameSettings back = new GameSettings();
                GameSettingsStore.Load(back, path);
                Assert.False(back.MenuMusic);
                Assert.Equal(flow.Settings.Music, back.Music);   // the volume is not part of the toggle
                flow.Update(Click(TitleMenu.MusicToggleRect));
                GameSettingsStore.Save(flow.Settings, path);
                GameSettingsStore.Load(back, path);
                Assert.True(back.MenuMusic);
            }
            finally
            {
                File.Delete(path);
            }
            Assert.True(new GameSettings().MenuMusic);   // on by default
        }

        class FakeAudio : IAudio
        {
            public string Music;
            public bool Loop;
            public float Volume;
            public List<string> Log = new List<string>();
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan) { return 0; }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { }
            public bool IsPlaying(int voice) { return false; }
            public void PlayMusic(string name, bool loop, float volume) { Music = name; Loop = loop; Volume = volume; Log.Add("play " + name); }
            public void SetMusicVolume(float volume) { Volume = volume; }
            public void StopMusic() { if (Music != null) Log.Add("stop " + Music); Music = null; }
            public bool MusicPlaying() { return Music != null; }
        }

        // One host frame: the flow's frontend state and the toggle decide (TerrainViewer.UpdateMenuMusic).
        static void Frame(MenuMusic mm, FakeAudio dev, LevelAudio level, UiFlow flow, float dt = 0.1f)
        {
            level.Update(dt, default(Soulbringer.Maths.Vec3), default(Soulbringer.Maths.Vec3), 0, 0, 0);
            mm.Update(dt, dev, level, flow.InFrontend(), flow.Settings.MenuMusic && !flow.TrailerPlaying, flow.Settings.Music / 100.0f);
        }

        static void Frames(int n, MenuMusic mm, FakeAudio dev, LevelAudio level, UiFlow flow)
        {
            for (int i = 0; i < n; i++)
                Frame(mm, dev, level, flow);
        }

        [Fact]
        public void MenuMusicFollowsTheFrontendAndHandsTheStreamBack()
        {
            FakeAudio dev = new FakeAudio();
            LevelAudio level = new LevelAudio(dev, new AudioSettings(), null, null, null, null, null);
            level.Unloaded = true;   // music only (no terrain in the test)
            MenuMusic mm = new MenuMusic();
            UiFlow flow = new UiFlow();
            // The level's script music was asked for before the title came up.
            level.PlayMusic("rpg11.wav", true);
            Frames(2, mm, dev, level, flow);
            Assert.Equal("music/rpg11.wav", dev.Music);
            // The title: rpg11 fades, rpg02 loops at the Options music volume.
            flow.Open(UiScreen.Title);
            flow.Settings.Music = 80;
            Frames(8, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
            Assert.True(dev.Loop);
            Assert.Equal(0.8f, dev.Volume, 3);
            Assert.True(level.MusicSuspended);
            // A script PlayMusic while the menu owns the stream is only recorded.
            level.PlayMusic("rpg12.wav", true);
            Frames(3, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
            // Credits and Options from the title keep it (the original's credits screen leaves the music alone).
            flow.Update(Click(flow.Menu.Find("credits").Rect));
            Frames(3, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
            // The trailer silences it; back from the movie it starts again.
            flow.TrailerPlaying = true;
            Frames(8, mm, dev, level, flow);
            Assert.Null(dev.Music);
            Assert.True(level.MusicSuspended);   // the level does not get the stream under the movie
            flow.TrailerDone();
            Frames(2, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Title, flow.Screen);
            // The toggle off: fades out and stays off; on again: starts again.
            flow.Update(Click(TitleMenu.MusicToggleRect));
            Frames(8, mm, dev, level, flow);
            Assert.Null(dev.Music);
            flow.Update(Click(TitleMenu.MusicToggleRect));
            Frames(2, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
            // New Game: rpg02 fades and the level's last request (rpg12) starts.
            Assert.Equal(UiAction.NewGame, flow.Update(Click(flow.Menu.Find("new").Rect)));
            Frames(10, mm, dev, level, flow);
            Assert.False(level.MusicSuspended);
            Assert.Equal("music/rpg12.wav", dev.Music);
            // The in-game options screen is not the frontend: the level's music goes on.
            flow.OpenGameMenu();
            Assert.False(flow.InFrontend());
            Frames(5, mm, dev, level, flow);
            Assert.Equal("music/rpg12.wav", dev.Music);
            // The game menu's Quit -> Yes: the frontend again (0x4248c4 case 14 queues rpg02).
            flow.Update(Click(OptionsMenu.QuitRect));
            flow.Update(Click(new UiRect(213.3f, 232.5f, 319.1f, 300.0f)));
            Assert.Equal(UiScreen.Title, flow.Screen);
            Frames(8, mm, dev, level, flow);
            Assert.Equal(MenuMusic.Track, dev.Music);
        }

        [Fact]
        public void MenuMusicToggleOffSilencesTheFrontendOnly()
        {
            FakeAudio dev = new FakeAudio();
            LevelAudio level = new LevelAudio(dev, new AudioSettings(), null, null, null, null, null);
            level.Unloaded = true;
            MenuMusic mm = new MenuMusic();
            UiFlow flow = new UiFlow();
            flow.Settings.MenuMusic = false;
            level.PlayMusic("rpg11.wav", true);
            Frames(2, mm, dev, level, flow);
            Assert.Equal("music/rpg11.wav", dev.Music);
            flow.Open(UiScreen.Title);
            Frames(8, mm, dev, level, flow);
            Assert.Null(dev.Music);                  // a silent title: no rpg02, and the level's track is held
            Assert.DoesNotContain(dev.Log, l => l.Contains("rpg02"));
            flow.Update(Click(flow.Menu.Find("new").Rect));
            Frames(3, mm, dev, level, flow);
            Assert.Equal("music/rpg11.wav", dev.Music);   // in game the level's music plays regardless of the toggle
            Assert.False(mm.Owning);
        }
    }
}
