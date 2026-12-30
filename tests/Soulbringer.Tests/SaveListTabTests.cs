// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-022: the load screen's Saves / Library tabs; the save screen never offers library slots.
    public class SaveListTabTests
    {
        static void Slot(string saves, int id, string entryJson)
        {
            string dir = Path.Combine(saves, "save" + id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, SaveGameFiles.MainName), "x");
            if (entryJson != null) File.WriteAllText(Path.Combine(dir, "entry.json"), entryJson);
        }

        static List<SaveEntry> Mixed(out string temp)
        {
            temp = Path.Combine(Path.GetTempPath(), "sb-loadtab-" + Guid.NewGuid().ToString("N"));
            Slot(temp, 5, "{\"Name\":\"mine\"}");
            Slot(temp, 6, "{\"Name\":\"quick\",\"Quick\":true}");
            Slot(temp, 7, "{\"Name\":\"lib dec\",\"Library\":true,\"Provenance\":\"decompile\"}");
            Slot(temp, 8, "{\"Name\":\"lib orig\",\"Library\":true,\"Provenance\":\"original\"}");
            Slot(temp, 9, null);   // an old slot without entry.json
            return new SaveService { SaveDir = temp }.ReadEntries();
        }

        static List<int> Ids(List<SaveEntry> list)
        {
            List<int> ids = new List<int>();
            foreach (SaveEntry e in list) ids.Add(e.Id);
            return ids;
        }

        [Fact]
        public void FilterSplitsOwnSavesFromLibraryImports()
        {
            string temp;
            List<SaveEntry> all = Mixed(out temp);
            try
            {
                List<int> own = Ids(SaveLoadMenu.FilterTab(all, SaveLoadMenu.TabSaves));
                List<int> lib = Ids(SaveLoadMenu.FilterTab(all, SaveLoadMenu.TabLibrary));
                Assert.Equal(6, own[0]);                       // the quicksave still sorts first
                Assert.Contains(5, own); Assert.Contains(9, own);
                Assert.Contains(0, own);                       // the original five header slots
                Assert.DoesNotContain(7, own); Assert.DoesNotContain(8, own);
                Assert.Equal(new List<int> { 7, 8 }, lib);
                Assert.Equal(all.Count, own.Count + lib.Count);
                Assert.Equal(SaveProvenance.Original, all.Find(e => e.Id == 8).Provenance);
            }
            finally { Directory.Delete(temp, true); }
        }

        [Fact]
        public void TabsSwitchByKeyAndClickAndKeepSelectionValid()
        {
            string temp;
            List<SaveEntry> all = Mixed(out temp);
            Directory.Delete(temp, true);
            SaveLoadMenu menu = new SaveLoadMenu(false, new SaveSlotIndex(), all, 10);
            Assert.True(menu.ShowTabs);
            Assert.Equal(SaveLoadMenu.TabSaves, menu.Tab);
            menu.Handle(new UiInput { PageDown = true });
            menu.Handle(new UiInput { PageDown = true });
            int changed = -1;
            menu.TabChanged = t => changed = t;
            menu.Handle(new UiInput { Right = true });
            Assert.Equal(SaveLoadMenu.TabLibrary, menu.Tab);
            Assert.Equal(SaveLoadMenu.TabLibrary, changed);
            Assert.Equal(2, menu.Entries.Count);
            Assert.InRange(menu.Selected, 0, menu.Entries.Count - 1);
            Assert.Equal(0, menu.First);
            Assert.Equal("slot7", menu.Items[menu.Focus].Id);
            Assert.False(menu.Items[2].Enabled);
            MenuEvent ev = menu.Handle(new UiInput { Enter = true });
            Assert.Equal(MenuEventKind.Activate, ev.Kind);
            Assert.Equal("slot7", ev.Item.Id);
            UiRect r = SaveLoadMenu.SavesTab;
            menu.Handle(new UiInput { Click = true, PointerX = r.X0 + 2, PointerY = r.Y0 + 2 });
            Assert.Equal(SaveLoadMenu.TabSaves, menu.Tab);
            Assert.DoesNotContain(menu.Entries, e => e.Library);
        }

        [Fact]
        public void TabIsRememberedForTheSessionByUiFlow()
        {
            string temp;
            List<SaveEntry> all = Mixed(out temp);
            Directory.Delete(temp, true);
            UiFlow flow = new UiFlow();
            flow.SaveEntries = all;
            flow.Open(UiScreen.Load);
            ((SaveLoadMenu)flow.Menu).SetTab(SaveLoadMenu.TabLibrary);
            flow.Open(UiScreen.Load);
            Assert.Equal(SaveLoadMenu.TabLibrary, ((SaveLoadMenu)flow.Menu).Tab);
            flow.Open(UiScreen.Save);
            Assert.Equal(SaveLoadMenu.TabSaves, ((SaveLoadMenu)flow.Menu).Tab);
        }

        [Fact]
        public void SaveScreenNeverTargetsLibrarySlots()
        {
            string temp;
            List<SaveEntry> all = Mixed(out temp);
            Directory.Delete(temp, true);
            SaveLoadMenu menu = new SaveLoadMenu(true, new SaveSlotIndex(), all, 10, SaveLoadMenu.TabLibrary);
            Assert.False(menu.ShowTabs);
            Assert.Equal(SaveLoadMenu.TabSaves, menu.Tab);
            Assert.DoesNotContain(menu.Entries, e => e.Library);
            Assert.Equal(10, menu.Entries[menu.Entries.Count - 1].Id);   // "New save"
            menu.Handle(new UiInput { Right = true });
            Assert.Equal(SaveLoadMenu.TabSaves, menu.Tab);
            for (int i = 0; i < 20; i++)
            {
                menu.Handle(new UiInput { Down = true });
                if (menu.Focus >= 0 && menu.Focus < 5) Assert.NotEqual("slot7", menu.Items[menu.Focus].Id);
            }
        }
    
        [Fact]
        public void NoLibrarySavesMeansNoTabs()
        {
            List<SaveEntry> own = new List<SaveEntry> { new SaveEntry { Id = 5, Name = "mine" } };
            SaveLoadMenu m = new SaveLoadMenu(false, new SaveSlotIndex(), own, 6, SaveLoadMenu.TabLibrary);
            Assert.False(m.ShowTabs);
            Assert.Equal(SaveLoadMenu.TabSaves, m.Tab);
        }

        [Fact]
        public void OriginalSavesAreListedOnlyWhenAskedFor()
        {
            string root = Path.Combine(Path.GetTempPath(), "sb-orig-" + Guid.NewGuid().ToString("N"));
            try
            {
                string own = Path.Combine(root, "own"), orig = Path.Combine(root, "orig");
                Directory.CreateDirectory(own);
                Directory.CreateDirectory(orig);
                File.WriteAllBytes(Path.Combine(orig, "save.dat"), new byte[0]);
                SaveService off = new SaveService { SaveDir = own, FallbackDir = orig, ShowOriginalSaves = false };
                Assert.Equal(own, off.ReadDir());
                SaveService on = new SaveService { SaveDir = own, FallbackDir = Path.Combine(root, "none"), OriginalListDir = orig };
                Assert.Equal(orig, on.ReadDir());
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
}
}
