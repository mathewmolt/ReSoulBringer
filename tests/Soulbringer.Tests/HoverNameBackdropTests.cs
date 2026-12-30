// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Ui;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    public class HoverNameBackdropTests
    {
        class VectorMeasure : IUiVectorFont
        {
            public float Measure(string text, float size) { return text.Length * size; }
        }

        static UiFonts Fonts()
        {
            FontFile file = new FontFile { Name = "5pxy", MaxExtent = 10 };
            foreach (char c in "key?")
                file.Glyphs.Add(new FontGlyph { Code = c, Page = 78, Width = 5, Height = 10 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Hud, new UiFont(file));
            return fonts;
        }

        static bool IsBackdrop(UiDrawCmd cmd)
        {
            return cmd.Kind == UiDrawKind.Fill && cmd.Color.R == 0 && cmd.Color.G == 0 &&
                cmd.Color.B == 0 && cmd.Color.A == 160;
        }

        [Theory]
        [InlineData(0)] // backpack
        [InlineData(109)] // equipment
        [InlineData(200)] // container breadcrumb
        [InlineData(2)] // item inside an open container
        [InlineData(1)] // empty slot
        [InlineData(-1)] // off the inventory
        [InlineData(300)] // navigation
        public void InventoryPadsOnlyHoveredNamesAndRemovesPadOnPointerExit(int hover)
        {
            Inventory inv = new Inventory();
            Item item = new Item { Def = new ItemDef { Name = "key", Kind = 1 } };
            inv.Give(item);
            inv.Equip[9] = item;
            InventoryScreen screen = new InventoryScreen(inv, new ItemCatalog());
            if (hover == 200 || hover == 2)
            {
                item.Contents = new System.Collections.Generic.List<Item>();
                if (hover == 2)
                {
                    item.Contents.Add(null);
                    item.Contents.Add(null);
                    item.Contents.Add(new Item { Def = item.Def });
                }
                screen.OpenContainer(item);
            }
            UiFonts fonts = Fonts();
            UiDrawList list = new UiDrawList();
            screen.Hover = hover;
            screen.Build(list, fonts, new UiText());
            bool expected = hover == 0 || hover == 109 || hover == 200 || hover == 2;
            int pads = 0;
            foreach (UiDrawCmd cmd in list.Cmds) if (IsBackdrop(cmd)) pads++;
            Assert.Equal(expected ? 1 : 0, pads);
            if (expected)
            {
                // The last commands are backdrop then three name glyphs. Original text pen is unchanged.
                UiDrawCmd pad = list.Cmds[list.Cmds.Count - 4];
                Assert.True(IsBackdrop(pad));
                UiRect slot = UiRect.FromArt(456, 300, 756, 322);
                float x = (float)System.Math.Floor(slot.X0 + (slot.Width - 17) / 2);
                float y = (float)System.Math.Floor(slot.Y0 + (slot.Height - 10) / 2);
                Assert.Equal(x - 3, pad.Dst.X0);
                Assert.Equal(y - 3, pad.Dst.Y0);
                Assert.Equal(x + 17 + 3, pad.Dst.X1);
                Assert.Equal(y + 10 + 3, pad.Dst.Y1);
                Assert.Equal(x, list.Cmds[list.Cmds.Count - 3].Dst.X0);
                Assert.Equal(y, list.Cmds[list.Cmds.Count - 3].Dst.Y0);
                Assert.False(pad.FullScreen);
            }
            screen.Handle(new UiInput { PointerX = 639, PointerY = 1 });
            list.Clear();
            screen.Build(list, fonts, new UiText());
            foreach (UiDrawCmd cmd in list.Cmds) Assert.False(IsBackdrop(cmd));
        }

        [Fact]
        public void VectorNameKeepsTextSlotAndPadsItsMeasuredExtent()
        {
            UiFonts fonts = new UiFonts { Vector = new VectorMeasure() };
            UiDrawList list = new UiDrawList();
            UiRect slot = new UiRect(100, 200, 200, 230);
            InvText.DrawTooltip(list, fonts, "key", 13, slot, new Color32(255, 255, 255, 255));
            Assert.Equal(2, list.Cmds.Count);
            Assert.True(IsBackdrop(list.Cmds[0]));
            Assert.Equal(127.5f, list.Cmds[0].Dst.X0);
            Assert.Equal(205.5f, list.Cmds[0].Dst.Y0);
            Assert.Equal(172.5f, list.Cmds[0].Dst.X1);
            Assert.Equal(224.5f, list.Cmds[0].Dst.Y1);
            Assert.Equal(UiDrawKind.Text, list.Cmds[1].Kind);
            Assert.Equal(slot, list.Cmds[1].Dst);
            Assert.Equal(UiAlign.Centre, list.Cmds[1].Align);
            list.Clear();
            InvText.DrawTooltip(list, fonts, "", 13, slot, new Color32());
            Assert.Empty(list.Cmds);
        }
    }
}
