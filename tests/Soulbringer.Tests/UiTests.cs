// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Ui;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    public class UiTests
    {
        [Fact]
        public void VirtualScreenCentresAndAnchorsRight()
        {
            VirtualScreen v = VirtualScreen.Centred(1920, 1080);
            Assert.Equal(2.25f, v.Scale, 4);
            Assert.Equal(240f, v.OffsetX, 3);
            Assert.Equal(0f, v.OffsetY, 3);
            Assert.Equal(320f, v.ToVirtualX(v.ToScreenX(320)), 3);
            VirtualScreen r = VirtualScreen.RightAnchored(1920, 1080);
            Assert.Equal(480f, r.OffsetX, 3);
            Assert.Equal(1920f, r.ToScreenX(640), 3);
            Assert.True(r.LeftEdge() < -200);
            // 640x480 exactly: identity
            VirtualScreen o = VirtualScreen.RightAnchored(640, 480);
            Assert.Equal(1f, o.Scale, 4);
            Assert.Equal(0f, o.OffsetX, 4);
            // narrower than 4:3: letterboxed, never anchored off-screen
            VirtualScreen tall = VirtualScreen.RightAnchored(800, 1000);
            Assert.Equal(0f, tall.OffsetX, 3);
            Assert.True(tall.OffsetY > 0);
            Assert.Equal(1000f, tall.ToScreenY(480), 3);   // bottom anchored: the gap is above
        }

        // Widescreen fillers: at every size the frame plus fillers reach the screen's left, top and bottom edges
        // without gaps, and the filler areas count as HUD (Hud.OnFrame).
        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(1920, 1200)]
        [InlineData(2560, 1440)]
        [InlineData(1280, 1024)]
        [InlineData(3440, 1440)]
        [InlineData(800, 1000)]
        [InlineData(1000, 1600)]
        [InlineData(640, 480)]
        public void WidescreenHudFillsToTheEdges(int w, int h)
        {
            VirtualScreen v = VirtualScreen.RightAnchored(w, h);
            Assert.Equal((float)w, v.ToScreenX(640), 2);
            Assert.Equal((float)h, v.ToScreenY(480), 2);
            Assert.True(v.LeftEdge() <= 0.001f && v.TopEdge() <= 0.001f);
            Hud hud = new Hud();
            UiDrawList list = new UiDrawList();
            hud.Build(list, HudMode.Widescreen, v.LeftEdge(), v.TopEdge(), new UiFonts(), new UiText());
            float left = 0, top = 0;
            foreach (UiDrawCmd c in list.Cmds)
            {
                if (c.Kind != UiDrawKind.Image)
                    continue;
                if (c.Dst.X1 <= 0.001f && c.Dst.Y0 == HudLayout.BarTop)
                {
                    Assert.Equal(480f, c.Dst.Y1);
                    left = Math.Min(left, c.Dst.X0);
                }
                if (c.Dst.Y1 <= 0.001f)
                {
                    Assert.Equal(HudLayout.ViewWidth, c.Dst.X0);
                    Assert.Equal(640f, c.Dst.X1);
                    Assert.True(c.W > 0 && c.H > 0);
                    top = Math.Min(top, c.Dst.Y0);
                }
            }
            Assert.Equal(v.LeftEdge(), left, 3);
            Assert.Equal(v.TopEdge(), top, 3);
            // tiles are contiguous: total tiled length equals the gap
            float rail = 0;
            foreach (UiDrawCmd c in list.Cmds)
                if (c.Kind == UiDrawKind.Image && c.Dst.Y1 <= 0.001f)
                    rail += c.Dst.Y1 - c.Dst.Y0;
            Assert.Equal(-v.TopEdge(), rail, 2);
            Assert.True(Hud.OnFrame(600, v.TopEdge() + 1));
            Assert.True(Hud.OnFrame(v.LeftEdge() + 1, 450));
            Assert.False(Hud.OnFrame(100, v.TopEdge() + 1));
        }

        [Fact]
        public void ArtSpaceScalesLikeTheOriginal()
        {
            UiRect r = UiRect.FromArt(289, 81, 478, 130);   // New Game slot (ui_build_frontend_menu_screen)
            Assert.Equal(240.833f, r.X0, 2);
            Assert.Equal(75.9375f, r.Y0, 3);
            Assert.Equal(398.333f, r.X1, 2);
            Assert.Equal(121.875f, r.Y1, 3);
        }

        [Fact]
        public void HudLayoutMatchesTheOriginalAt640x480()
        {
            List<HudPiece> pieces = HudLayout.Pieces();
            HudPiece top = pieces[0];
            Assert.Equal("panel_top", top.Name);
            Assert.Equal(536f, top.Dst.X0);
            Assert.Equal(240f, top.Dst.Y1);
            float barWidth = 0;
            int slots = 0;
            foreach (HudPiece p in pieces)
            {
                if (p.Name.StartsWith("bar_"))
                    barWidth += p.Dst.Width;
                if (p.Name.StartsWith("slot_"))
                {
                    slots++;
                    Assert.True(p.Dst.X0 >= 536 && p.Dst.X1 <= 640 && p.Dst.Y0 >= 0 && p.Dst.Y1 <= 420, p.Name);
                }
            }
            Assert.Equal(640f, barWidth, 2);
            Assert.Equal(16, slots);
            Assert.True(HudLayout.HpBar.Y1 <= HudLayout.ManaBar.Y0);
            Assert.True(Hud.OnFrame(600, 100));
            Assert.True(Hud.OnFrame(100, 450));
            Assert.False(Hud.OnFrame(100, 100));
        }

        [Fact]
        public void HudBarsRiseSlowlyAndSnapDown()
        {
            Assert.Equal(0.505f, Hud.Approach(0.5f, 1.0f, 1), 5);    // 0.005 per 30 ms tick
            Assert.Equal(0.25f, Hud.Approach(0.9f, 0.25f, 1), 5);    // falling snaps
            Assert.Equal(0.6f, Hud.Approach(0.5f, 0.6f, 100), 5);    // capped at target
            Assert.Equal(0.6f, Hud.Approach(0.5995f, 0.6f, 0), 5);   // within 0.001 snaps
            Assert.Equal(1.0f, Hud.Approach(1.0f, 1.5f, 1), 5);      // clamped to 1
            Hud hud = new Hud();
            hud.ShownHp = 0.5f;
            hud.Vitals.Hp = 100;
            hud.Update(0.3f);   // 10 ticks
            Assert.Equal(0.55f, hud.ShownHp, 4);
        }

        [Fact]
        public void HudClickSelectsActionSlot()
        {
            Hud hud = new Hud();
            UiRect slot3 = HudLayout.Slot(3);
            HudPiece p = hud.Pointer(slot3.X0 + 5, slot3.Y0 + 5, true);
            Assert.NotNull(p);
            Assert.Equal(HudCommand.ActionSlot, p.Command);
            Assert.Equal(1, hud.SelectedSlot);   // an empty slot is not selectable (ui_try_select_slot)
            UiRect seq = HudLayout.Slot(9);
            p = hud.Pointer(seq.X0 + 5, seq.Y0 + 5, true);
            Assert.Equal(HudCommand.Sequence, p.Command);
            Assert.Equal(3, HudLayout.CommandIndex(p));
            Assert.Null(hud.Pointer(100, 100, true));
        }

        static UiInput Key(string k)
        {
            UiInput i = new UiInput();
            i.PointerX = -100;
            i.PointerY = -100;
            if (k == "up") i.Up = true;
            if (k == "down") i.Down = true;
            if (k == "left") i.Left = true;
            if (k == "right") i.Right = true;
            if (k == "enter") i.Enter = true;
            if (k == "esc") i.Escape = true;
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

        [Fact]
        public void KeyboardNavigationWrapsAndSkipsDisabled()
        {
            UiFlow flow = new UiFlow();
            flow.Open(UiScreen.Title);
            Assert.Equal(0, flow.Menu.Focus);
            flow.Update(Key("up"));
            Assert.Equal("quit", flow.Menu.Items[flow.Menu.Focus].Id);
            flow.Update(Key("down"));
            Assert.Equal("new", flow.Menu.Items[flow.Menu.Focus].Id);
            // Options from the title: no game buttons, only Back (pan167) at the Resume position
            flow.Update(Click(flow.Menu.Find("options").Rect));
            Assert.Equal(UiScreen.Options, flow.Screen);
            OptionsMenu o = (OptionsMenu)flow.Menu;
            Assert.Null(o.Find("resume"));
            Assert.Null(o.Find("load"));
            o.Focus = o.Items.IndexOf(o.Find("speech"));
            flow.Update(Key("down"));
            Assert.Equal("back", o.Items[o.Focus].Id);
            flow.Update(Key("down"));
            Assert.Equal("blood", o.Items[o.Focus].Id);
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Title, flow.Screen);
        }

        [Fact]
        public void OptionsChangeSettings()
        {
            UiFlow flow = new UiFlow();
            flow.OpenGameMenu();
            OptionsMenu o = (OptionsMenu)flow.Menu;
            Assert.True(o.Find("resume").Enabled);
            Assert.Equal(UiAction.SettingsChanged, flow.Update(Click(o.Find("alwaysrun").Rect)));
            Assert.True(flow.Settings.AlwaysRun);
            o.Focus = o.Items.IndexOf(o.Find("blood"));
            flow.Update(Key("left"));
            Assert.Equal(0, flow.Settings.Blood);
            flow.Update(Key("left"));
            Assert.Equal(2, flow.Settings.Blood);   // wraps
            o.Focus = o.Items.IndexOf(o.Find("music"));
            flow.Update(Key("left"));
            Assert.Equal(90, flow.Settings.Music);
            MenuItem sfx = o.Find("sfx");
            UiInput onBar = Click(sfx.ValueRect);
            onBar.PointerX = sfx.ValueRect.X0 + sfx.ValueRect.Width * 0.25f;
            flow.Update(onBar);
            Assert.Equal(25, flow.Settings.SoundFx);
            o.Focus = o.Items.IndexOf(o.Find("hud"));
            flow.Update(Key("enter"));
            Assert.Equal(HudMode.Classic, flow.Settings.Hud);
            // Resume goes back to the game
            flow.Update(Click(o.Find("resume").Rect));
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.False(flow.IsPaused());
        }

        [Fact]
        public void EscOpensTheGameMenuAndQuitAsksFirst()
        {
            UiFlow flow = new UiFlow();
            List<int> sounds = new List<int>();
            flow.InventorySound = delegate(int id) { sounds.Add(id); };
            Assert.Equal(UiScreen.Game, flow.Screen);
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Options, flow.Screen);
            Assert.True(flow.IsPaused());
            Assert.Equal(0x1cb, sounds[0]);
            OptionsMenu o = (OptionsMenu)flow.Menu;
            // The four game-menu buttons at the original's rects (ui_build_options_screen).
            Assert.Equal(OptionsMenu.LoadRect, o.Find("load").Rect);
            Assert.Equal(OptionsMenu.SaveRect, o.Find("save").Rect);
            Assert.Equal(OptionsMenu.QuitRect, o.Find("quit").Rect);
            Assert.Equal(OptionsMenu.ResumeRect, o.Find("resume").Rect);
            Assert.Equal(new UiRect(291.6f, 450.0f, 348.3f, 466.8f).X0, OptionsMenu.LabelRect(OptionsMenu.ResumeRect).X0, 2);
            flow.Update(Click(OptionsMenu.SaveRect));
            Assert.Equal(UiScreen.Save, flow.Screen);
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Options, flow.Screen);
            flow.Update(Click(OptionsMenu.LoadRect));
            Assert.Equal(UiScreen.Load, flow.Screen);
            flow.Update(Key("esc"));
            flow.Update(Key("esc"));
            Assert.Equal(UiScreen.Game, flow.Screen);
            // Quit asks first; No stays, Yes goes to the title screen (the original's code 0xe), not the desktop.
            flow.Update(Key("esc"));
            o = (OptionsMenu)flow.Menu;
            flow.Update(Click(OptionsMenu.QuitRect));
            Assert.True(o.Confirming);
            flow.Update(Click(new UiRect(320.8f, 232.5f, 426.6f, 300.0f)));
            Assert.False(o.Confirming);
            Assert.Equal(UiScreen.Options, flow.Screen);
            flow.Update(Click(OptionsMenu.QuitRect));
            Assert.Equal(UiAction.None, flow.Update(Click(new UiRect(213.3f, 232.5f, 319.1f, 300.0f))));
            Assert.Equal(UiScreen.Title, flow.Screen);
            flow.Open(UiScreen.Title);
            TitleMenu t = (TitleMenu)flow.Menu;
            Assert.Equal(UiAction.None, flow.Update(Click(t.Find("quit").Rect)));
            Assert.True(t.Confirming);
            flow.Update(Key("esc"));
            Assert.False(t.Confirming);
            flow.Update(Click(t.Find("quit").Rect));
            Assert.Equal(UiAction.QuitGame, flow.Update(Click(UiRect.FromArt(256, 248, 383, 320))));
            flow.Open(UiScreen.Title);
            Assert.Equal(UiAction.NewGame, flow.Update(Click(flow.Menu.Find("new").Rect)));
            Assert.Equal(UiScreen.Game, flow.Screen);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void QuitPopupDimsOnlyWhileOpenAndKeepsContextText(bool title)
        {
            UiFlow flow = new UiFlow();
            if (title)
                flow.Open(UiScreen.Title);
            else
                flow.OpenGameMenu();
            // Give every character a distinct source U so we can read the bitmap draw commands.
            FontFile file = new FontFile();
            file.MaxExtent = 9;
            for (int ch = 32; ch < 127; ch++)
                file.Glyphs.Add(new FontGlyph { Code = ch, Page = 78, U = ch, Width = 4, Height = 9 });
            flow.Fonts.Add(UiFonts.Menu, new UiFont(file));
            // Imported original text must not replace the rebuild-only return-to-menu label.
            flow.Text.Table["optqqt"] = "Old quit label";
            flow.Text.Table["optqt2"] = "Quit the game?";
            UiDrawList list = new UiDrawList();
            flow.Build(list, 0);
            Assert.DoesNotContain(list.Cmds, c => c.FullScreen);
            flow.Update(Click(flow.Menu.Find("quit").Rect));
            flow.Build(list, 0);
            int panel = list.Cmds.FindIndex(c => c.Image == "screens/confirm");
            Assert.True(panel > 1);
            UiDrawCmd dim = Assert.Single(list.Cmds, c => c.FullScreen);
            Assert.Same(dim, list.Cmds[panel - 1]);
            Assert.Equal(UiDrawKind.Fill, dim.Kind);
            Assert.Equal((byte)0, dim.Color.R);
            Assert.Equal((byte)0, dim.Color.G);
            Assert.Equal((byte)0, dim.Color.B);
            Assert.Equal((byte)160, dim.Color.A);
            StringBuilder label = new StringBuilder();
            for (int i = panel + 1; i < list.Cmds.Count; i++)
                if (list.Cmds[i].Image == "fonts/page78")
                    label.Append((char)list.Cmds[i].U);
            Assert.Equal((title ? "Quit the game?" : "Quit to main menu") + "YesNo", label.ToString());
            flow.Update(Key("esc"));
            flow.Build(list, 0);
            Assert.DoesNotContain(list.Cmds, c => c.FullScreen || c.Image == "screens/confirm");
        }

        [Fact]
        public void MenuBuildDrawsBackgroundFirst()
        {
            UiFlow flow = new UiFlow();
            flow.Open(UiScreen.Options);
            UiDrawList list = new UiDrawList();
            flow.Build(list, 0);
            Assert.Equal("screens/opt_u", list.Cmds[0].Image);
            flow.Back();
            flow.Build(list, -200);
            Assert.True(list.RightAnchored);
            Assert.Equal(UiDrawKind.Image, list.Cmds[0].Kind);
            Assert.True(list.Cmds[0].Dst.X0 < 0);   // widescreen extension of the bottom bar
        }

        [Fact]
        public void TextTableReadsKeysWithoutLanguagePrefix()
        {
            string text = "\r\nTHE PANEL\r\ne_opt0ng \"New Game\"\r\ne_opteax \"Always Run\"\t\t// comment\r\n// e_x \"no\"\r\n";
            byte[] bom = { 0xff, 0xfe };
            byte[] body = Encoding.Unicode.GetBytes(text);
            byte[] data = new byte[bom.Length + body.Length];
            Array.Copy(bom, data, 2);
            Array.Copy(body, 0, data, 2, body.Length);
            Dictionary<string, string> t = TextTable.Read(data);
            Assert.Equal("New Game", t["opt0ng"]);
            Assert.Equal("Always Run", t["opteax"]);
            Assert.Equal(2, t.Count);
        }

        static byte[] FontBytes()
        {
            MemoryStream m = new MemoryStream();
            BinaryWriter w = new BinaryWriter(m);
            w.Write((short)2);
            int[][] glyphs = { new int[] { 'A', 78, 10, 20, 7, 9, 0, 2 }, new int[] { 'V', 79, 30, 40, 6, 9, 0, 1 } };
            foreach (int[] g in glyphs)
            {
                w.Write((ushort)g[0]); w.Write((ushort)0xbff7);
                for (int i = 1; i < 7; i++) w.Write(g[i]);
                w.Write((short)g[7]); w.Write((short)0);
            }
            w.Write((ushort)1);      // one kerning entry
            w.Write((ushort)1);      // with one pair
            w.Write((ushort)'A'); w.Write((ushort)'V'); w.Write(-2);
            return m.ToArray();
        }

        [Fact]
        public void FontFileAndLayout()
        {
            FontFile f = FontFile.Read("t", FontBytes());
            Assert.Equal(2, f.Glyphs.Count);
            Assert.Equal(78, f.Find('A').Page);
            Assert.Equal(11, f.MaxExtent);
            Assert.Single(f.Kerning);
            UiFont font = new UiFont(f);
            Assert.Equal(7 + 6 - 2, font.Measure("AV"));
            UiDrawList list = new UiDrawList();
            font.Draw(list, "AV", 100, 50, new Soulbringer.Maths.Color32(255, 255, 255, 255));
            Assert.Equal(2, list.Cmds.Count);
            Assert.Equal("fonts/page78", list.Cmds[0].Image);
            Assert.Equal(52f, list.Cmds[0].Dst.Y0);
            Assert.Equal(105f, list.Cmds[1].Dst.X0);
        }

        [GameDataFact]
        public void ShippedFontsAndPanelText()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            FontFile magc = FontFile.Read("magc", fs.ReadAllBytes("data/magc.fnt"));
            Assert.Equal(202, magc.Glyphs.Count);
            FontGlyph a = magc.Find('A');
            Assert.InRange(a.Page, 78, 80);
            Assert.True(magc.Kerning.Count > 1000);
            Dictionary<string, string> t = TextTable.Read(fs.ReadAllBytes("data/lang/english/e_panel.uni"));
            Assert.Equal("New Game", t["opt0ng"]);
            Assert.Equal("Always Run", t["opteax"]);
        }
    }
}
