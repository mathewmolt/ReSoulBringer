// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-028: the hovered worn item's silhouette outline on the inventory figure.
    public class DollOutlineTests
    {
        static bool Covered(List<PaperDollOutline.Run> runs, int x, int y)
        {
            foreach (var r in runs)
                if (r.Y == y && x >= r.X0 && x <= r.X1)
                    return true;
            return false;
        }

        [Fact]
        public void EdgesAreTheBorderOfTheOpaqueRegionOnly()
        {
            // a 4x3 opaque block at (2,2) in an 8x7 mask
            bool[] m = new bool[8 * 7];
            for (int y = 2; y < 5; y++)
                for (int x = 2; x < 6; x++)
                    m[y * 8 + x] = true;
            var runs = PaperDollOutline.Edges(m, 8, 7);
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 8; x++)
                {
                    bool edge = m[y * 8 + x] && (x == 2 || x == 5 || y == 2 || y == 4);
                    Assert.Equal(edge, Covered(runs, x, y));
                }
            // rows merge into runs: top and bottom one run each, the middle row two single texels
            Assert.Equal(4, runs.Count);
        }

        [Fact]
        public void MaskFromB16UsesTheAlphaBit()
        {
            byte[] b = new byte[256 * 256 * 2];
            b[1] = 0x80;
            b[3] = 0x7f;
            bool[] m = PaperDollOutline.MaskFromB16(b);
            Assert.True(m[0]);
            Assert.False(m[1]);
        }

        static InventoryScreen Screen(out Item jerkin, out int loads)
        {
            Inventory inv = new Inventory();
            jerkin = Item.Create(new ItemDef { Name = "jerkin", BodySlot = 8, Image2D = "jerk" }, "j", 1);
            inv.Equip[3] = jerkin;
            inv.Equip[9] = Item.Create(new ItemDef { Name = "ring", BodySlot = 1 }, "r", 1);
            int n = 0;
            var outlines = new PaperDollOutline(img =>
            {
                n++;
                Assert.Equal("raw/jerk", img);
                bool[] m = new bool[256 * 256];
                m[100 * 256 + 100] = true;   // one opaque texel: one edge run
                return m;
            });
            InventoryScreen s = new InventoryScreen(inv, new ItemCatalog()) { Outlines = outlines };
            s.Build(new UiDrawList(), new UiFonts(), new UiText());
            loads = n;
            return s;
        }

        static List<UiDrawCmd> Fills(InventoryScreen s)
        {
            UiDrawList list = new UiDrawList();
            s.Build(list, new UiFonts(), new UiText());
            return list.Cmds.FindAll(c => c.Kind == UiDrawKind.Fill && c.Color.R == PaperDollOutline.Colour.R && c.Color.A == PaperDollOutline.Colour.A);
        }

        [Fact]
        public void HoveredSlotOutlinesItsPictureAndNoRect()
        {
            Item jerkin;
            int loads;
            InventoryScreen s = Screen(out jerkin, out loads);
            s.Hover = 103;
            List<UiDrawCmd> fills = Fills(s);
            Fills(s);
            Assert.Single(fills);
            UiRect pic = PaperDoll.Rect(s.Fig, 3);
            Assert.True(fills[0].Dst.X0 > pic.X0 && fills[0].Dst.X1 < pic.X1);
            Assert.Equal(pic.X0 + 100 * pic.Width / 256, fills[0].Dst.X0, 3);
            UiDrawList list = new UiDrawList();
            s.Build(list, new UiFonts(), new UiText());
            Assert.DoesNotContain(list.Cmds, c => c.Kind == UiDrawKind.Fill && c.Color.R == 255 && c.Color.G == 220 && c.Color.A == 40);
            Assert.Equal(0, loads);   // nothing loaded before a hover...
            // ...and the mask is loaded once (cached)
        }

        [Fact]
        public void MaskIsLoadedOnce()
        {
            int n = 0;
            var o = new PaperDollOutline(img => { n++; return new bool[256 * 256]; });
            o.Edges("raw/a");
            o.Edges("raw/a");
            Assert.Equal(1, n);
        }

        [Fact]
        public void RingsAndEmptySlotsGetABox()
        {
            Item jerkin;
            int loads;
            InventoryScreen s = Screen(out jerkin, out loads);
            s.Hover = 109;
            List<UiDrawCmd> fills = Fills(s);
            Assert.Equal(4, fills.Count);
            UiRect r = InventoryScreen.SlotRect(9).Value;
            Assert.Equal(r.X0, fills[0].Dst.X0);
            Assert.Equal(r.Y0, fills[0].Dst.Y0);
            Assert.Equal(r.X1, fills[0].Dst.X1);
        }

        [Fact]
        public void RectHighlightIsTheOffSwitch()
        {
            Item jerkin;
            int loads;
            InventoryScreen s = Screen(out jerkin, out loads);
            s.Hover = 103;
            s.RectHighlight = true;
            Assert.Empty(Fills(s));
            UiDrawList list = new UiDrawList();
            s.Build(list, new UiFonts(), new UiText());
            Assert.Contains(list.Cmds, c => c.Kind == UiDrawKind.Fill && c.Color.A == 40);
        }
    }
}
