// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Every item of a save has an entity record of its own (OriginalSave.WriteItem). Before 2026-12-29 a dropped item's
    // record was given to the next new item and then written over again by the dropped one: the new item was lost.
    public class ItemRecordSaveTests : IDisposable
    {
        readonly string tmp = Path.Combine(Path.GetTempPath(), "sb-itemrecord-" + Guid.NewGuid().ToString("N"));
        readonly GameFileSystem fs = GameFileSystem.FromEnvironment();
        SaveService svc;

        public void Dispose()
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }

        PlaySession Load(int slot)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            new ScriptWorld(s).Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            s.Script.EnterLevel();
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.True(w != null, err);
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            return s;
        }

        // An original save with a full pack; null without the save library.
        PlaySession Start()
        {
            string lib = Path.Combine(SampleSaves.Dir(), "start", "save");
            if (!Directory.Exists(Path.Combine(lib, "save2"))) return null;
            svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
            return Load(2);
        }

        PlaySession Reload(PlaySession s)
        {
            string err;
            Assert.True(svc.Save(s, 3, "records", out err), err);
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(tmp, "save3", SaveGameFiles.MainName)));
            HashSet<int> seen = new HashSet<int>();
            PersonRecord p = m.Player();
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
                Assert.True(p.Item(i) < 0 || seen.Add(p.Item(i)), "one record, two items: " + p.Item(i));
            foreach (int idx in OriginalSave.MapEntities(m).Keys)
                Assert.True(seen.Add(idx), "one record, two items: " + idx);
            return Load(3);
        }

        static int Slot(PlaySession s, string name)
        {
            int i = Array.FindIndex(s.World.Player.Backpack, x => x != null && x.Def.Name == name);
            Assert.True(i >= 0, name);
            return i;
        }

        static Item Drop(PlaySession s, string name, float dx)
        {
            int i = Slot(s, name);
            Item it = s.World.Player.Backpack[i];
            s.World.Player.Backpack[i] = null;
            s.Combat.DropAt(it, s.Hero.X + dx, s.Hero.Y);
            return it;
        }

        [GameDataFact]
        public void ANewItemIsNotOverwrittenByADroppedOne()
        {
            PlaySession s = Start();
            if (s == null) return;
            Drop(s, "spear", 200);
            Drop(s, "fish", 100);
            for (int k = 0; k < 2; k++)
                s.World.Player.Backpack[Array.IndexOf(s.World.Player.Backpack, null)] = Item.Create(s.Items.Find(k == 0 ? "katana" : "knife"), "new", 1);
            int spears = s.World.MapItems.Count(i => i.Def.Name == "spear"), fish = s.World.MapItems.Count(i => i.Def.Name == "fish");
            PlaySession r = Reload(s);
            Assert.Equal("new", r.World.Player.Backpack[Slot(r, "katana")].Label);
            Assert.Contains(r.World.Player.Backpack, i => i != null && i.Def.Name == "knife" && i.Label == "new");
            Assert.Equal(spears, r.World.MapItems.Count(i => i.Def.Name == "spear"));
            Assert.Equal(fish, r.World.MapItems.Count(i => i.Def.Name == "fish"));
        }

        [GameDataFact]
        public void AnItemPutDownElsewhereLiesThereAfterALoad()
        {
            PlaySession s = Start();
            if (s == null) return;
            Drop(s, "spear", 200);
            s = Reload(s);
            Item spear = s.World.MapItems.First(i => i.Def.Name == "spear" && i.Level == s.Level.Directory);
            s.World.MapItems.Remove(spear);   // picked up, carried and put down again
            s.Combat.DropAt(spear, s.Hero.X - 600, s.Hero.Y - 300);
            int x = spear.X, y = spear.Y, n = s.World.MapItems.Count;
            PlaySession r = Reload(s);
            Assert.Contains(r.World.MapItems, i => i.Def.Name == "spear" && i.X == x && i.Y == y);
            Assert.Equal(n, r.World.MapItems.Count);
        }

        // Items in one map cell hang on each other's records (+0x14): using one up must not cut the others off.
        [GameDataFact]
        public void TheOthersInAPileStayWhenOneIsUsedUp()
        {
            PlaySession s = Start();
            if (s == null) return;
            foreach (string name in new[] { "spear", "fish", "chicken", "bow" })
                Drop(s, name, 0);
            foreach (Item i in s.World.MapItems.Skip(s.World.MapItems.Count - 4))
            {
                i.X = (int)s.Hero.X / 256 * 256 + 100;
                i.Y = (int)s.Hero.Y / 256 * 256 + 100;
            }
            s = Reload(s);
            foreach (string gone in new[] { "chicken", "fish" })
            {
                Item it = s.World.MapItems.First(i => i.Def.Name == gone && i.Level == s.Level.Directory);
                s.World.MapItems.Remove(it);
                s.World.Player.Backpack[Array.IndexOf(s.World.Player.Backpack, null)] = Item.Create(s.Items.Find("knife"), "new", 1);
            }
            int n = s.World.MapItems.Count;
            PlaySession r = Reload(s);
            Assert.Equal(n, r.World.MapItems.Count);
            Assert.Contains(r.World.MapItems, i => i.Def.Name == "spear" && i.Level == r.Level.Directory);
            Assert.Contains(r.World.MapItems, i => i.Def.Name == "bow" && i.Level == r.Level.Directory);
        }

        // Saves written before the fix: two items with one record get one each, both kept.
        [GameDataFact]
        public void TwoItemsWithOneRecordAreParted()
        {
            PlaySession s = Start();
            if (s == null) return;
            int a = Slot(s, "spear"), b = Slot(s, "fish");
            s.World.Player.Backpack[b].SaveIndex = s.World.Player.Backpack[a].SaveIndex;
            PlaySession r = Reload(s);
            Assert.Equal("spear", r.World.Player.Backpack[a].Def.Name);
            Assert.Equal("fish", r.World.Player.Backpack[b].Def.Name);
        }
    }
}
