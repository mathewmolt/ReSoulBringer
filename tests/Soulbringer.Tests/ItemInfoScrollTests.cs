// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;
using Soulbringer.Formats.Ui;
using Soulbringer.Items;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    public class ItemInfoScrollTests
    {
        static ItemInfoScreen Book(bool longText)
        {
            ItemCatalog catalog = new ItemCatalog();
            catalog.Names = new LangText();
            catalog.Names.Table["name01"] = "Book";
            StringBuilder description = new StringBuilder();
            for (int i = 0; i < (longText ? 100 : 1); i++)
                description.Append("Line " + i + " of the book.\n");
            catalog.Names.Table["desc01"] = description.ToString();
            Item item = new Item();
            item.Def = new ItemDef { Name = "book", TextId = "name01", UnidTextId = "desc01" };
            return new ItemInfoScreen(item, catalog);
        }

        static UiInput Click(UiRect rect, bool held = false)
        {
            return new UiInput { PointerX = (rect.X0 + rect.X1) / 2,
                PointerY = (rect.Y0 + rect.Y1) / 2, Click = true, PointerDown = held };
        }

        static UiDrawList Draw(ItemInfoScreen screen, UiFonts fonts)
        {
            UiDrawList list = new UiDrawList();
            screen.Build(list, fonts, new UiText());
            return list;
        }

        [Fact]
        public void LongBookArrowsTrackAndHeldArrowScrollByRowsAndClamp()
        {
            ItemInfoScreen screen = Book(true);
            Draw(screen, new UiFonts());
            Assert.True(screen.MaxScroll > 0);
            screen.Handle(Click(ItemInfoScreen.ScrollDown));
            Assert.Equal(1, screen.ScrollTop);
            UiInput track = Click(ItemInfoScreen.ScrollBar);
            screen.Handle(track);
            Assert.Equal(2, screen.ScrollTop); // track steps one row, rather than paging
            UiInput held = Click(ItemInfoScreen.ScrollDown, true);
            screen.Handle(held);
            held.Click = false;
            held.Seconds = 0.24f;
            screen.Handle(held);
            Assert.Equal(3, screen.ScrollTop);
            held.Seconds = 0.26f;
            screen.Handle(held);
            Assert.Equal(4, screen.ScrollTop);
            for (int i = 0; i < 200; i++)
                screen.Handle(Click(ItemInfoScreen.ScrollDown));
            Assert.Equal(screen.MaxScroll, screen.ScrollTop);
            for (int i = 0; i < 200; i++)
                screen.Handle(Click(ItemInfoScreen.ScrollUp));
            Assert.Equal(0, screen.ScrollTop);
        }

        [Fact]
        public void WheelOverTheTextScrollsOneRowPerNotchAndClamps()
        {
            ItemInfoScreen screen = Book(true);
            Draw(screen, new UiFonts());
            UiRect box = ItemInfoScreen.TextBox;
            UiInput wheel = new UiInput { PointerX = (box.X0 + box.X1) / 2, PointerY = (box.Y0 + box.Y1) / 2, Wheel = -1 };
            screen.Handle(wheel);
            Assert.Equal(1, screen.ScrollTop);
            wheel.Wheel = -2;
            screen.Handle(wheel);
            Assert.Equal(3, screen.ScrollTop);
            wheel.Wheel = 1;
            screen.Handle(wheel);
            Assert.Equal(2, screen.ScrollTop);
            UiRect bar = ItemInfoScreen.ScrollBar;
            UiInput onBar = new UiInput { PointerX = (bar.X0 + bar.X1) / 2, PointerY = (bar.Y0 + bar.Y1) / 2, Wheel = -1000 };
            screen.Handle(onBar);
            Assert.Equal(screen.MaxScroll, screen.ScrollTop);
            wheel.Wheel = 1000;
            screen.Handle(wheel);
            Assert.Equal(0, screen.ScrollTop);
            screen.Handle(new UiInput { PointerX = 1, PointerY = 1, Wheel = -1 }); // outside the panel
            Assert.Equal(0, screen.ScrollTop);
        }

        [Fact]
        public void ThumbDragCapturesPointerClampsAndStopsOnRelease()
        {
            ItemInfoScreen screen = Book(true);
            Draw(screen, new UiFonts());
            UiRect initial = screen.ScrollThumb;
            UiInput drag = Click(initial, true);
            screen.Handle(drag);
            drag.Click = false;
            drag.PointerY = 1000;
            drag.PointerX = 0; // capture survives leaving the bar
            screen.Handle(drag);
            Assert.Equal(screen.MaxScroll, screen.ScrollTop);
            Assert.Equal(initial.Height, screen.ScrollThumb.Height, 4);
            drag.PointerDown = false;
            screen.Handle(drag);
            drag.PointerDown = true;
            drag.PointerY = -100;
            screen.Handle(drag);
            Assert.Equal(screen.MaxScroll, screen.ScrollTop);
            screen.Handle(Click(screen.ScrollThumb, true));
            screen.Handle(drag);
            Assert.Equal(0, screen.ScrollTop);
        }

        [Fact]
        public void TextCommandsAreClippedAndLastBookLinesBecomeVisible()
        {
            ItemInfoScreen screen = Book(true);
            UiFonts fonts = new UiFonts();
            UiDrawList first = Draw(screen, fonts);
            Assert.Contains(first.Cmds, c => c.HasClip && c.Text == "Line 0 of the book.");
            Assert.DoesNotContain(first.Cmds, c => c.HasClip && c.Text == "Line 99 of the book.");
            screen.Handle(Click(screen.ScrollThumb, true));
            screen.Handle(new UiInput { PointerDown = true, PointerY = 1000 });
            UiDrawList last = Draw(screen, fonts);
            Assert.Contains(last.Cmds, c => c.HasClip && c.Text == "Line 99 of the book.");
            foreach (UiDrawCmd cmd in last.Cmds)
            {
                if (!cmd.HasClip) continue;
                Assert.Equal(ItemInfoScreen.TextBox, cmd.Clip);
                Assert.InRange(cmd.Dst.Y0, cmd.Clip.Y0, cmd.Clip.Y1);
            }
            Assert.DoesNotContain(last.Cmds, c => c.HasClip && c.Text == "Line 0 of the book.");
        }

        [Fact]
        public void SingleParagraphWrapsCompletelyAndThumbTracksMiddleRow()
        {
            ItemInfoScreen screen = Book(true);
            StringBuilder paragraph = new StringBuilder();
            for (int i = 0; i < 200; i++) paragraph.Append("word ");
            screen.Catalog.Names.Table["desc01"] = paragraph + "FINAL";
            UiFonts fonts = new UiFonts();
            Draw(screen, fonts);
            Assert.True(screen.MaxScroll > 0);
            UiInput drag = Click(screen.ScrollThumb, true);
            screen.Handle(drag);
            float travel = ItemInfoScreen.ScrollDown.Y0 - ItemInfoScreen.ScrollUp.Y1 - screen.ScrollThumb.Height;
            drag.Click = false;
            drag.PointerY += travel / 2;
            screen.Handle(drag);
            Assert.InRange(screen.ScrollTop, screen.MaxScroll / 2, screen.MaxScroll / 2 + 1);
            drag.PointerY = 1000;
            screen.Handle(drag);
            UiDrawList last = Draw(screen, fonts);
            Assert.Contains(last.Cmds, c => c.HasClip && c.Text != null && c.Text.Contains("FINAL"));
            Assert.Equal(ItemInfoScreen.ScrollDown.Y0, screen.ScrollThumb.Y1, 3);
        }

        [Fact]
        public void BitmapGlyphsHaveTheSameClipEvenWhenGlyphOffsetsOverflow()
        {
            FontFile file = new FontFile { MaxExtent = 8 };
            for (int i = 32; i < 127; i++)
                file.Glyphs.Add(new FontGlyph { Code = i, Width = 5, Height = 20, YOffset = -2, Page = 78 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Hud, new UiFont(file));
            UiDrawList list = Draw(Book(true), fonts);
            int glyphs = 0;
            foreach (UiDrawCmd cmd in list.Cmds)
            {
                if (!cmd.HasClip) continue;
                glyphs++;
                Assert.Equal(UiDrawKind.Image, cmd.Kind);
                Assert.Equal(ItemInfoScreen.TextBox, cmd.Clip);
            }
            Assert.True(glyphs > 0);
        }

        [Fact]
        public void ShortBookIsInactiveNewItemStartsAtTopAndUnsupportedInputsDoNothing()
        {
            UiFonts fonts = new UiFonts();
            ItemInfoScreen screen = Book(false);
            Draw(screen, fonts);
            Assert.Equal(0, screen.MaxScroll);
            screen.Handle(Click(ItemInfoScreen.ScrollDown));
            screen.Handle(Click(screen.ScrollThumb, true));
            screen.Handle(new UiInput { PointerDown = true, PointerY = 1000 });
            Assert.Equal(0, screen.ScrollTop);
            ItemInfoScreen longBook = Book(true);
            Draw(longBook, fonts);
            longBook.Handle(new UiInput { Wheel = -1, Down = true, PageDown = true, End = true });
            Assert.Equal(0, longBook.ScrollTop);
            longBook.Handle(Click(ItemInfoScreen.ScrollDown));
            Assert.Equal(1, longBook.ScrollTop);
            ItemInfoScreen nextBook = new ItemInfoScreen(longBook.Item, longBook.Catalog);
            Draw(nextBook, fonts);
            Assert.Equal(0, nextBook.ScrollTop);
        }
    }
}
