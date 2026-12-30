// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Fx;
using Soulbringer.Ui;
using Soulbringer.Items;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    public class UiWorldPolishTests
    {
        [Fact]
        public void HexDarkensThenHidesAndArrivalReversesTheRamp()
        {
            HexVanish fx = new HexVanish();
            fx.Start(false);
            Assert.False(fx.Hidden);
            Assert.Equal(0, fx.ShadeOffset);
            fx.Update(0.63f);
            Assert.Equal(-65, fx.ShadeOffset);
            Assert.False(fx.Hidden);
            fx.Update(0.64f);
            Assert.True(fx.Hidden);
            Assert.False(fx.Active);
            fx.Start(true);
            Assert.False(fx.Hidden);
            Assert.Equal(-127, fx.ShadeOffset);
            fx.Update(0.63f);
            Assert.Equal(-63, fx.ShadeOffset);
            fx.Update(0.64f);
            Assert.Equal(0, fx.ShadeOffset);
            Assert.False(fx.Hidden);
        }

        [Fact]
        public void DustHasFiftyParticlesAndEightFramesAtQuarterTickRate()
        {
            HexDust dust = new HexDust();
            dust.Burst(1000, 2000, 300);
            Assert.Equal(50, dust.Particles.Count);
            foreach (HexDustParticle p in dust.Particles)
            {
                Assert.InRange(p.X, 950, 1049);
                Assert.InRange(p.Y, 1950, 2049);
                Assert.InRange(p.Height, 300, 555);
                Assert.InRange(p.HalfSize, 10, 39);
            }
            dust.Update(0.12f, null);
            Assert.Equal(1, dust.Particles[0].Age);
            Assert.Equal(-1.6f, dust.Particles[0].Velocity);
            dust.Update(0.85f, null);
            Assert.Empty(dust.Particles);
        }

        [Theory]
        [InlineData(110, 450, false)]
        [InlineData(510, 450, false)]
        [InlineData(320, 450, false)]
        [InlineData(50, 440, false)]
        [InlineData(550, 20, true)]
        public void BottomButtonsDoNotHighlightAndSideButtonsStillDo(float x, float y, bool highlighted)
        {
            Hud hud = new Hud();
            UiDrawList normal = new UiDrawList(), hover = new UiDrawList();
            hud.Build(normal, HudMode.Classic, 0, new UiFonts(), new UiText());
            Assert.NotNull(hud.Pointer(x, y, true)); // still clickable
            hud.Build(hover, HudMode.Classic, 0, new UiFonts(), new UiText());
            Assert.Equal(normal.Cmds.Count + (highlighted ? 1 : 0), hover.Cmds.Count);
        }

        [Fact]
        public void HeldItemTooltipUsesBitmapFontAndPointerOffsetAndHonoursOption()
        {
            Hud hud = new Hud();
            hud.Inv = new Inventory();
            hud.Catalog = new ItemCatalog();
            Item item = new Item { Def = new ItemDef { Name = "key", Kind = 1 } };
            hud.Inv.Give(item);
            hud.Items.SwitchMode(5, hud.Inv, hud.Catalog, null);
            FontFile f = new FontFile { Name = "hbut", MaxExtent = 10 };
            foreach (char c in "key") f.Glyphs.Add(new FontGlyph { Code = c, Page = 78, Width = 5, Height = 10 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Button, new UiFont(f));
            hud.Pointer(HudLayout.HeldX, HudLayout.HeldY, false);
            UiDrawList list = new UiDrawList();
            hud.Build(list, HudMode.Classic, 0, fonts, new UiText());
            Assert.Equal("fonts/page78", list.Cmds[list.Cmds.Count - 1].Image);
            UiDrawCmd pad = list.Cmds[list.Cmds.Count - 4];
            Assert.Equal(UiDrawKind.Fill, pad.Kind);
            Assert.Equal((int)HudLayout.HeldY + 32 - 10 - 3, pad.Dst.Y0);
            int count = list.Cmds.Count;
            hud.ToolTips = false;
            list.Clear();
            hud.Build(list, HudMode.Classic, 0, fonts, new UiText());
            Assert.Equal(count - 4, list.Cmds.Count);
        }
    }
}
