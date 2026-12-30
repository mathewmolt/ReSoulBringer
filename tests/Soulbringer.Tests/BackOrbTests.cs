// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Ui;
using Soulbringer.Ui;
using Soulbringer.World;

namespace Soulbringer.Tests
{
    public class BackOrbTests
    {
        static UiInput Pointer(bool down, bool click)
        {
            return new UiInput { PointerX = 320, PointerY = 450, PointerMoved = true, PointerDown = down, Click = click };
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void OrbReturnsToPreviousScreenAndPlaysOriginalSound(bool saving, bool fromTitle)
        {
            UiFlow flow = new UiFlow();
            flow.Open(fromTitle ? UiScreen.Title : UiScreen.Options);
            List<int> sounds = new List<int>();
            flow.InventorySound = sounds.Add;
            flow.Open(saving ? UiScreen.Save : UiScreen.Load);
            Assert.Equal(5, flow.Menu.HitTest(320, 450));
            Assert.Equal(-1, flow.Menu.HitTest(40, 400)); // removed lower-left text control
            Assert.Equal(UiAction.None, flow.Update(Pointer(true, true)));
            Assert.Equal(fromTitle ? UiScreen.Title : UiScreen.Options, flow.Screen);
            Assert.Equal(new int[] { 0x1cd }, sounds);
            Assert.Equal(-1, flow.PendingSlot);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OrbDrawsArtWithoutBackGlyphsAndOnlyDepressesWhileHeldInside(bool saving)
        {
            SaveLoadMenu menu = new SaveLoadMenu(saving, new SaveSlotIndex());
            UiRect expected = UiRect.FromArt(350, 452, 415, 511);
            Assert.Equal(expected, menu.Find("back").Rect);
            Assert.True(menu.Find("back").ArtOnly);
            Assert.Equal("", menu.Find("back").Label);
            // Every printable character is drawable, so a stray bitmap Back label cannot silently disappear.
            FontFile file = new FontFile { Name = "test", MaxExtent = 10 };
            for (int c = 32; c < 127; c++)
                file.Glyphs.Add(new FontGlyph { Code = c, Page = 78, Width = 6, Height = 10 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Menu, new UiFont(file));
            UiDrawList list = new UiDrawList();
            menu.Handle(Pointer(false, false));
            menu.Build(list, fonts, new UiText());
            Assert.Equal("screens/ls_u", list.Cmds[0].Image);
            foreach (UiDrawCmd cmd in list.Cmds)
            {
                Assert.False(cmd.Image == "screens/ls_d"); // hover keeps the embedded idle orb
                Assert.False(cmd.Image == "fonts/page78" && cmd.Dst.Y0 >= 390);
                Assert.NotEqual("Back", cmd.Text);
            }
            list.Clear();
            menu.Handle(Pointer(true, false));
            menu.Build(list, fonts, new UiText());
            UiDrawCmd pressed = Assert.Single(list.Cmds, c => c.Image == "screens/ls_d");
            Assert.Equal(expected, pressed.Dst);
            Assert.Equal(350, pressed.U);
            Assert.Equal(452, pressed.V);
            Assert.Equal(65, pressed.W);
            Assert.Equal(59, pressed.H);
            list.Clear();
            menu.Handle(new UiInput { PointerX = 200, PointerY = 450, PointerDown = true, PointerMoved = true });
            menu.Build(list, fonts, new UiText());
            Assert.DoesNotContain(list.Cmds, c => c.Image == "screens/ls_d");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ScrolledListCanKeyboardActivateOrbAndEscapeStillWorks(bool saving)
        {
            List<SaveEntry> entries = new List<SaveEntry>();
            for (int i = 5; i < 17; i++) entries.Add(new SaveEntry { Id = i, Name = "Save " + i });
            SaveLoadMenu menu = new SaveLoadMenu(saving, null, entries, 17);
            List<int> sounds = new List<int>();
            menu.Sound = sounds.Add;
            for (int i = 0; i < menu.Entries.Count; i++) menu.Handle(new UiInput { Down = true });
            Assert.True(menu.First > 0);
            Assert.Equal("back", menu.Items[menu.Focus].Id);
            MenuEvent result = menu.Handle(new UiInput { Enter = true });
            Assert.Equal(MenuEventKind.Activate, result.Kind);
            Assert.Equal("back", result.Item.Id);
            Assert.Equal(MenuEventKind.Back, menu.Handle(new UiInput { Escape = true }).Kind);
            Assert.Equal(new int[] { 0x1cd, 0x1cd }, sounds);
        }
    }
}
