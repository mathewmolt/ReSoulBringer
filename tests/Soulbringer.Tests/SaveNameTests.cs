// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Ui;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class SaveNameTests
    {
        static UiFlow Open(bool used = false)
        {
            SaveSlotIndex index = new SaveSlotIndex();
            if (used)
            {
                index.Slots[0].Slot = 0;
                index.Slots[0].Name = "Existing";
            }
            UiFlow flow = new UiFlow { Slots = index, DefaultSaveName = "Eastern River 12:34" };
            flow.Open(UiScreen.Save);
            Assert.Equal(UiAction.None, flow.Update(new UiInput { Enter = true }));
            Assert.True(flow.IsEditingSaveName());
            return flow;
        }

        [Fact]
        public void EditControlsConfirmAndReloadList()
        {
            UiFlow flow = Open();
            SaveLoadMenu menu = (SaveLoadMenu)flow.Menu;
            Assert.Equal("Eastern River 12:34", menu.EditName);
            flow.Update(new UiInput { Home = true, Delete = true, Text = "W" });
            Assert.Equal("Wastern River 12:34", menu.EditName);
            flow.Update(new UiInput { End = true, Backspace = true });
            flow.Update(new UiInput { Left = true, Text = "5" });
            flow.Update(new UiInput { Right = true, Text = "!" });
            Assert.Equal("Wastern River 12:53!", menu.EditName);
            Assert.Equal(UiAction.SaveGame, flow.Update(new UiInput { Enter = true }));
            Assert.Equal(0, flow.PendingSlot);
            Assert.Equal("Wastern River 12:53!", flow.PendingSaveName);
            string temp = Path.Combine(Path.GetTempPath(), "sb-names-" + Guid.NewGuid());
            try
            {
                Directory.CreateDirectory(temp);
                SaveSlotIndex index = new SaveSlotIndex();
                index.Slots[0].Slot = 0;
                index.Slots[0].Name = flow.PendingSaveName;
                File.WriteAllBytes(Path.Combine(temp, "save.dat"), index.Write());
                SaveService saves = new SaveService { SaveDir = temp };
                SaveLoadMenu load = new SaveLoadMenu(false, saves.ReadIndex(), saves.ReadEntries(), 5);
                Assert.Equal(flow.PendingSaveName, load.Items[0].Label);
            }
            finally { Directory.Delete(temp, true); }
        }

        [Fact]
        public void EscapeCancelsOverwriteAndKeepsExistingName()
        {
            UiFlow flow = Open(true);
            SaveLoadMenu menu = (SaveLoadMenu)flow.Menu;
            Assert.Equal("Existing", menu.EditName);
            flow.Update(new UiInput { Text = " changed" });
            Assert.Equal(UiAction.None, flow.Update(new UiInput { Escape = true }));
            Assert.False(flow.IsEditingSaveName());
            Assert.Equal(UiScreen.Save, flow.Screen);
            Assert.Equal(-1, flow.PendingSlot);
            Assert.Equal("Existing", flow.Slots.Slots[0].Name);
            flow.Update(new UiInput { Enter = true });
            Assert.Equal("Existing", menu.EditName);
        }

        [Fact]
        public void TextRejectsControlsAndUnrepresentableCharactersAndLimitsToOriginal32()
        {
            UiFlow flow = Open();
            SaveLoadMenu menu = (SaveLoadMenu)flow.Menu;
            menu.EditName = "";
            menu.Caret = 0;
            flow.Update(new UiInput { Text = " éå\n\t\0漢😀ICJwasd" });
            Assert.Equal("éåICJwasd", menu.EditName);
            flow.Update(new UiInput { Text = new string('x', 100) });
            Assert.Equal(32, menu.EditName.Length);
            Assert.Equal(UiScreen.Save, flow.Screen);
        }

        [Fact]
        public void WidthLimitAndCaretBlinkUseTheOriginalFontAndQuarterSecond()
        {
            FontFile file = new FontFile { Name = "magc", MaxExtent = 10 };
            for (int c = 32; c < 127; c++)
                file.Glyphs.Add(new FontGlyph { Code = c, Page = 78, U = c, Width = 20, Height = 10 });
            UiFonts fonts = new UiFonts();
            fonts.Add(UiFonts.Menu, new UiFont(file));
            UiFlow flow = new UiFlow { Fonts = fonts, DefaultSaveName = "" };
            flow.Open(UiScreen.Save);
            flow.Update(new UiInput { Enter = true });
            flow.Update(new UiInput { Text = new string('W', 32) });
            SaveLoadMenu menu = (SaveLoadMenu)flow.Menu;
            Assert.InRange(menu.EditName.Length, 1, 31);
            UiDrawList list = new UiDrawList();
            menu.Build(list, fonts, new UiText());
            Assert.True(HasCaret(list));
            flow.Update(new UiInput { Seconds = 0.25f });
            list.Clear();
            menu.Build(list, fonts, new UiText());
            Assert.False(HasCaret(list));
            flow.Update(new UiInput { Seconds = 0.25f });
            list.Clear();
            menu.Build(list, fonts, new UiText());
            Assert.True(HasCaret(list));
        }

        static bool HasCaret(UiDrawList list)
        {
            foreach (UiDrawCmd cmd in list.Cmds)
                if (cmd.Image == "fonts/page78" && cmd.U == '|') return true;
            return false;
        }

        [Fact]
        public void UnmodifiedHeaderPreservesTrailingBytesAndNamesTruncateOnUtf16Boundary()
        {
            SaveSlotIndex index = new SaveSlotIndex();
            index.Slots[1].Slot = 1;
            index.Slots[1].Name = "Café";
            byte[] bytes = index.Write();
            bytes[SaveSlotIndex.HeaderSize + 30] = 0xab;
            Assert.Equal(bytes, SaveSlotIndex.Read(bytes).Write());
            index.Slots[1].Name = new string('x', 62) + "😀";
            SaveSlotIndex read = SaveSlotIndex.Read(index.Write());
            Assert.Equal(new string('x', 62), read.Slots[1].Name);
            Assert.Equal(5 * 0x88, index.Write().Length);
        }
    }
}
