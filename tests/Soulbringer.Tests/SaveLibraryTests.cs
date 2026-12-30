// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class SaveLibraryTests
    {
        static List<SaveEntry> Many(int count)
        {
            List<SaveEntry> entries = new List<SaveEntry>();
            for (int i = 0; i < count; i++) entries.Add(new SaveEntry { Id = i, Name = "Save " + i });
            return entries;
        }

        [Fact]
        public void ScrollWheelArrowsDragAndKeyboardReachManySaves()
        {
            SaveLoadMenu menu = new SaveLoadMenu(false, new SaveSlotIndex(), Many(120), 120);
            menu.Handle(new UiInput { Wheel = -10 });
            Assert.Equal(10, menu.First);
            menu.Handle(new UiInput { Click = true, PointerX = SaveLoadMenu.DownArrow.X0 + 1, PointerY = SaveLoadMenu.DownArrow.Y0 + 1 });
            Assert.Equal(11, menu.First);
            menu.Handle(new UiInput { Click = true, PointerDown = true, PointerX = SaveLoadMenu.Track.X0 + 1, PointerY = SaveLoadMenu.Track.Y1 - 1 });
            Assert.Equal(115, menu.First);
            menu.Handle(new UiInput());
            menu.Handle(new UiInput { Up = true });
            Assert.InRange(menu.Selected, menu.First, menu.First + 4);
            menu.Handle(new UiInput { PageUp = true });
            Assert.InRange(menu.Selected, menu.First, menu.First + 4);
            menu.Handle(new UiInput { Wheel = 1000 });
            Assert.Equal(0, menu.First);
        }

        [Fact]
        public void FlowActivatesFullSlotNumberAndOffersNewSave()
        {
            UiFlow flow = new UiFlow { SaveEntries = Many(125), NextSaveSlot = 125 };
            flow.Open(UiScreen.Load);
            SaveLoadMenu menu = (SaveLoadMenu)flow.Menu;
            menu.Handle(new UiInput { Wheel = -100 });
            Assert.Equal(UiAction.LoadGame, flow.Update(new UiInput { Enter = true }));
            Assert.Equal(100, flow.PendingSlot);
            flow.Open(UiScreen.Save);
            menu = (SaveLoadMenu)flow.Menu;
            menu.Handle(new UiInput { Wheel = -1000 });
            Assert.Equal("New save", menu.Items[4].Label);
        }

        [Fact]
        public void ImportedSourceIsSkippedBeforeReadingItsLibraryFiles()
        {
            string temp = Path.Combine(Path.GetTempPath(), "sb-idempotent-" + Guid.NewGuid());
            try
            {
                string saves = Path.Combine(temp, "saves"), library = Path.Combine(temp, "library", "example");
                string slot = Path.Combine(saves, "save7");
                Directory.CreateDirectory(slot);
                Directory.CreateDirectory(library);
                File.WriteAllText(Path.Combine(slot, SaveGameFiles.MainName), "existing save bytes");
                File.WriteAllText(Path.Combine(slot, "entry.json"), "{\"Source\":\"example\",\"Name\":\"Existing\"}");
                File.WriteAllText(Path.Combine(library, "meta.json"), "unchanged source need not be parsed again");
                SaveService service = new SaveService { SaveDir = saves };
                Assert.Empty(service.ImportLibrary(library));
                Assert.Empty(service.ImportLibrary(Path.GetDirectoryName(library)));
                Assert.Empty(service.ImportLibrary(library + Path.DirectorySeparatorChar));
                Assert.Single(Directory.GetDirectories(saves));
                Assert.Equal("existing save bytes", File.ReadAllText(Path.Combine(slot, SaveGameFiles.MainName)));
                Assert.Equal("Existing", service.ReadEntries()[5].Name);
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }

        [LibraryDataFact]
        public void RealLibraryCopiesAndLoadsThroughNormalPath()
        {
            string library = SampleSaves.Dir();
            if (!Directory.Exists(library)) return;
            string temp = Path.Combine(Path.GetTempPath(), "sb-savelib-" + Guid.NewGuid());
            try
            {
                Directory.CreateDirectory(temp);
                SaveSlotIndex original = new SaveSlotIndex();
                original.Slots[2].Slot = 2;
                original.Slots[2].Name = "Original slot";
                byte[] originalIndex = original.Write();
                File.WriteAllBytes(Path.Combine(temp, "save.dat"), originalIndex);
                SaveService service = new SaveService { SaveDir = temp };
                int count = 0;
                foreach (string dir in Directory.GetDirectories(library))
                {
                    if (!File.Exists(Path.Combine(dir, "meta.json"))) continue;
                    List<SaveEntry> imported = service.ImportLibrary(dir);
                    Assert.Single(imported);
                    Assert.Empty(service.ImportLibrary(dir));
                    SaveEntry entry = imported[0];
                    Assert.True(entry.Library);
                    Assert.Equal(SaveProvenance.FromLibraryDir(dir), entry.Provenance);
                    Assert.True(entry.Id >= 5);
                    GameFileSystem fs = GameFileSystem.FromEnvironment();
                    string error;
                    WorldState world = service.Load(fs, ItemCatalog.Load(fs), entry.Id, out error);
                    Assert.Null(error);
                    Assert.NotNull(world);
                    Assert.NotNull(world.Base);
                    string sourceSlot;
                    using (var meta = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "meta.json"))))
                        sourceSlot = meta.RootElement.GetProperty("slot").GetString();
                    string sourceDir = Path.Combine(dir, "save", sourceSlot);
                    foreach (string file in Directory.GetFiles(sourceDir))
                        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(temp, SaveSlotIndex.SlotDirectory(entry.Id), Path.GetFileName(file))));
                    if (count == 0)
                    {
                        PlaySession play = PlaySession.Start(fs, LevelLoader.Load(fs, world.Level), LevelObjects.Load(fs, world.Level, null));
                        play.LoadWorld(world);
                        UiFlow flow = new UiFlow { Slots = service.ReadIndex(), SaveEntries = service.ReadEntries(), NextSaveSlot = 105, DefaultSaveName = "Default" };
                        flow.Open(UiScreen.Save);
                        SaveLoadMenu edit = (SaveLoadMenu)flow.Menu;
                        edit.Handle(new UiInput { Wheel = -1000 });
                        edit.Focus = 4;
                        Assert.Equal(UiAction.None, flow.Update(new UiInput { Enter = true }));
                        while (edit.Caret > 0) flow.Update(new UiInput { Backspace = true });
                        flow.Update(new UiInput { Text = "Café before the cave" });
                        Assert.Equal(UiAction.SaveGame, flow.Update(new UiInput { Enter = true }));
                        Assert.Equal(105, flow.PendingSlot);
                        Assert.True(service.Save(play, flow.PendingSlot, flow.PendingSaveName, out error), error);
                        SaveService restarted = new SaveService { SaveDir = temp };
                        List<SaveEntry> entries = restarted.ReadEntries();
                        Assert.Equal("Café before the cave", entries[entries.Count - 1].Name);
                        Assert.Equal(SaveProvenance.Rebuild, entries[entries.Count - 1].Provenance);
                        SaveLoadMenu loadMenu = new SaveLoadMenu(false, restarted.ReadIndex(), entries, restarted.NextSlot());
                        loadMenu.Handle(new UiInput { Wheel = -1000 });
                        Assert.Equal("Café before the cave", loadMenu.Items[4].Label);
                        // The original slots receive exactly the same description in header and sidecar.
                        Assert.True(service.Save(play, 2, flow.PendingSaveName, out error), error);
                        Assert.Equal(flow.PendingSaveName, service.ReadIndex().Slots[2].Name);
                        using (var entryJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(temp, "save2", "entry.json"))))
                            Assert.Equal(flow.PendingSaveName, entryJson.RootElement.GetProperty("Name").GetString());
                        File.WriteAllBytes(Path.Combine(temp, "save.dat"), originalIndex);
                        WorldState reloaded = service.Load(fs, play.Items, 105, out error);
                        Assert.Null(error);
                        Assert.Equal(world.Level, reloaded.Level);
                        Assert.Equal(play.World.Player.Gold, reloaded.Player.Gold);
                        SaveGameFiles.ReadDirectory(Path.Combine(temp, "save105"));
                    }
                    string target = Path.Combine(temp, SaveSlotIndex.SlotDirectory(entry.Id));
                    Assert.True(File.Exists(Path.Combine(target, "entry.json")));
                    Assert.Equal(entry.Name, service.ReadEntries()[5 + count].Name);
                    count++;
                    if (count == 2) break;
                }
                Assert.Equal(2, count);
                Assert.Equal(originalIndex, File.ReadAllBytes(Path.Combine(temp, "save.dat")));
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }
    }
}
