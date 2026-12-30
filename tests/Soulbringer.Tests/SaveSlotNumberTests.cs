// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Text;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Ui;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-039: each filled save/load row shows its slot number (the save<N> folder, the play log's save/load key)
    // first on its second line, so a long name or note never cuts it off; empty rows show none.
    public class SaveSlotNumberTests
    {
        static string Shown(SaveLoadMenu menu)
        {
            FontFile file = new FontFile { MaxExtent = 9 };
            for (int ch = 32; ch < 127; ch++)
                file.Glyphs.Add(new FontGlyph { Code = ch, Page = 78, U = ch, Width = 4, Height = 9 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Hud, new UiFont(file));
            UiDrawList list = new UiDrawList();
            menu.Build(list, fonts, new UiText());
            StringBuilder b = new StringBuilder();
            foreach (UiDrawCmd c in list.Cmds)
                if (c.Image == "fonts/page78")
                    b.Append((char)c.U);
            return b.ToString();
        }

        [Fact]
        public void FilledRowsShowTheirSlotNumberFirst()
        {
            List<SaveEntry> entries = new List<SaveEntry>
            {
                new SaveEntry { Id = 74, Name = "the gap in the rail", PlayerLevel = 9, Time = 1765000000, Provenance = "rebuild",
                    Note = "a very long note that would not fit on the row next to everything else that is drawn there" },
                new SaveEntry { Id = 5, Name = "early", PlayerLevel = 1, Time = 1760000000, Provenance = "rebuild" },
            };
            string shown = Shown(new SaveLoadMenu(false, new SaveSlotIndex(), entries, 99));
            Assert.Contains("Slot 74   Rebuild", shown);
            Assert.Contains("Slot 5   Rebuild", shown);
        }

        [Fact]
        public void RowNamesAndEmptyRowsAreUnchanged()
        {
            List<SaveEntry> entries = new List<SaveEntry> { new SaveEntry { Id = 12, Name = "mine", PlayerLevel = 3, Time = 1760000000 } };
            SaveLoadMenu save = new SaveLoadMenu(true, new SaveSlotIndex(), entries, 13);
            Assert.Equal("mine", save.Items[0].Label);
            Assert.Equal("New save", save.Items[1].Label);
            string shown = Shown(save);
            Assert.Contains("Slot 12", shown);
            Assert.DoesNotContain("Slot 13", shown);   // the "New save" row has no time yet, so no second line
            Assert.Equal("Slot 74", SaveLoadMenu.SlotLabel(74));
        }
    }
}
