// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Record +0x8 of a saved item is its model's place in data/iobjs.dat (docs/formats/savegame.md 3.2). Until 2026-12-29
    // the rebuild wrote 0 (VialR.ob, a red vial) for nearly every item: the original drew them all as that.
    public class ItemModelSaveTests : IDisposable
    {
        readonly string tmp = Path.Combine(Path.GetTempPath(), "sb-itemmodel-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }

        static string Library()
        {
            return SampleSaves.Dir();
        }

        static List<string> Wrong(SaveMainFile m, ObjDat defs, out int items)
        {
            List<string> wrong = new List<string>();
            items = 0;
            foreach (MapEntityRecord e in m.Entities)
            {
                ItemDef d = e.IsFree() ? null : defs.Get(e.Group, e.Record);
                if (d == null || d.Name == Inventory.GoldName) continue;   // gold: by the amount last drawn
                items++;
                if (e.Model != d.ModelIndex) wrong.Add(d.Name + " " + e.Model + " for " + d.ModelIndex);
            }
            return wrong;
        }

        [GameDataFact]
        public void TheOriginalsOwnSavesFollowTheList()
        {
            if (!Directory.Exists(Library())) return;
            ObjDat defs = ItemCatalog.Load(GameFileSystem.FromEnvironment()).Defs;
            foreach (string name in new[] { "start", "at-hammers-smithy", "mortan-next" })
                foreach (string f in Directory.EnumerateFiles(Path.Combine(Library(), name), SaveGameFiles.MainName, SearchOption.AllDirectories))
                {
                    int items;
                    Assert.Empty(Wrong(SaveMainFile.Read(File.ReadAllBytes(f)), defs, out items));
                    Assert.True(items > 0);
                }
        }

        [GameDataFact]
        public void ItemsAreSavedWithTheirOwnModel()
        {
            string lib = Path.Combine(Library(), "start", "save");
            if (!Directory.Exists(lib)) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.EnterLevel();
            string err;
            WorldState world = svc.Load(fs, s.Items, 2, out err);
            Assert.True(world != null, err);
            s.LoadWorld(world);
            s.EnterPendingLevel(fs);
            // things no record of the file has a model for, and one read with the wrong number
            Item[] pack = s.World.Player.Backpack;
            string[] names = s.Items.Defs.All.Where(d => d.ModelIndex > 0 && !d.IsContainer() && d.Name != Inventory.GoldName)
                .GroupBy(d => d.ModelIndex).Select(g => g.First().Name).Take(4).ToArray();
            for (int i = 0; i < names.Length; i++)
                pack[i] = Item.Create(s.Items.Find(names[i]), "new", 1);
            pack[0].Model = 0;
            s.RequestLevel("faith", null);
            s.EnterPendingLevel(fs);
            for (int i = 0; i < 60; i++) s.Tick(new MoveInput(), new CameraInput());
            Assert.True(svc.Save(s, 3, "models", out err), err);
            int items;
            Assert.Empty(Wrong(SaveMainFile.Read(File.ReadAllBytes(Path.Combine(tmp, "save3", SaveGameFiles.MainName))), s.Items.Defs, out items));
            Assert.True(items > 100);
        }

        [GameDataFact]
        public void AGoldPileKeepsTheModelOfItsAmount()
        {
            ItemCatalog c = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            Item gold = Item.Create(c.Find(Inventory.GoldName), "", 30);
            Assert.Equal(gold.Def.ModelIndex, OriginalSave.ModelOf(gold));
            gold.Model = 6;
            Assert.Equal(6, OriginalSave.ModelOf(gold));
        }
    }
}
