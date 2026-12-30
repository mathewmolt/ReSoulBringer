// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Original saves <-> WorldState (docs/formats/savegame.md 6, docs/mechanics/inventory.md).
    public class SaveGameTests
    {
        static ItemCatalog catalog;

        static ItemCatalog Catalog(GameFileSystem fs)
        {
            if (catalog == null)
                catalog = ItemCatalog.Load(fs);
            return catalog;
        }

        static SaveGameFiles ReadSample(string dir)
        {
            return SaveGameFiles.ReadDirectory(dir);
        }

        // Loading a save into the rebuild and writing it straight back changes no byte.
        [GameDataFact]
        public void LoadThenApplyIsByteIdentical()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> dirs = SaveFormatTests.SampleDirs();
            HashSet<string> seen = new HashSet<string>();
            foreach (string d in dirs)
            {
                byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
                byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
                if (!seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(main))))
                    continue;
                SaveGameFiles s = SaveGameFiles.Read(main, script, new byte[0]);
                WorldState w = WorldState.NewGame(fs);   // with nwobj.dat: world items and their flags round-trip too
                OriginalSave.Load(s, Catalog(fs), w);
                SaveGameFiles t = SaveGameFiles.Read(main, script, new byte[0]);
                OriginalSave.Apply(w, t, null);
                byte[] mw = t.Main.Write();
                Assert.True(main.AsSpan().SequenceEqual(mw), "s_main " + d + " first diff at 0x" + FirstDiff(main, mw).ToString("x"));
                Assert.True(script.AsSpan().SequenceEqual(t.Script.Write()), "s_script " + d);
            }
        }

        static int FirstDiff(byte[] a, byte[] b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                if (a[i] != b[i])
                    return i;
            }
            return n;
        }

        static string Lib(string name)
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, name);
            return Directory.Exists(d) ? d : null;
        }

        // The eriv ferry: before Allis's gift the hero has the cinfo.dat starting kit and 7 gold; after it 5 gold, the
        // key and two quests. Giving the gift in the rebuild to the "before" save gives the "after" inventory.
        [GameDataFact]
        public void FerryGiftMatchesTheOriginal()
        {
            string before = Lib("firstday/save/save-1"), after = Lib("cave/save/save0");
            if (before == null || after == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            WorldState w = new WorldState();
            OriginalSave.Load(ReadSample(before), Catalog(fs), w);
            Assert.Equal("eriv", w.Level);
            Assert.Equal(7, w.Player.Gold);
            Assert.Equal(2, w.Player.Count("apple"));
            Assert.Equal(1, w.Player.Count("cpass"));
            Assert.False(w.Player.Has("allis_key"));

            WorldState n = new WorldState();
            n.GiveStartingItems(fs, Catalog(fs));
            Assert.Equal(7, n.Player.Gold);
            for (int i = 0; i < 5; i++)
                Assert.Equal(w.Player.Backpack[i].Def, n.Player.Backpack[i].Def);

            // eriv.s ErivFerryVig: Gold- P 1 twice, AwardOb P allis_key, QLAdd x2
            w.Player.Gold -= 2;
            w.Player.Give(Item.Create(Catalog(fs).Find("allis_key"), "key-to-allis-hut", 1));
            w.Quests.Add("ql001", "qlt001", "qlb001");
            w.Quests.Add("ql002", "qlt002", "qlb002");

            WorldState a = new WorldState();
            OriginalSave.Load(ReadSample(after), Catalog(fs), a);
            Assert.Equal(a.Player.Gold, w.Player.Gold);
            Assert.Equal(a.Player.Backpack[5].Def, w.Player.Backpack[5].Def);
            Assert.Equal("key-to-allis-hut", a.Player.Backpack[5].Label);
            Assert.Equal(2, a.Quests.Entries.Count);
            Assert.Equal("ql002", a.Quests.Entries[1].Id);

            // Written over the "before" files, the edit reads back the same in the parser.
            SaveGameFiles s = ReadSample(before);
            OriginalSave.Apply(w, s, null);
            SaveGameFiles back = SaveGameFiles.Read(s.Main.Write(), s.Script.Write(), s.Ai);
            WorldState r = new WorldState();
            OriginalSave.Load(back, Catalog(fs), r);
            Assert.Equal(5, r.Player.Gold);
            Assert.True(r.Player.Has("allis_key"));
            Assert.Equal("key-to-allis-hut", r.Player.Backpack[5].Label);
            Assert.Equal(2, r.Quests.Entries.Count);
            Assert.Equal(w.Flags.Values.Count, r.Flags.Values.Count);
        }

        [GameDataFact]
        public void StackingAndRemoval()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Inventory inv = new Inventory();
            inv.Give(Item.Create(Catalog(fs).Find("apple"), "a", 2));
            inv.Give(Item.Create(Catalog(fs).Find("apple"), "b", 3));
            inv.Give(Item.Create(Catalog(fs).Find("gold"), "g", 40));
            inv.Give(Item.Create(Catalog(fs).Find("knife"), "k", 1));
            inv.Give(Item.Create(Catalog(fs).Find("knife"), "k", 1));
            Assert.Equal(40, inv.Gold);
            Assert.Equal(5, inv.Count("apple"));
            Assert.Equal(3, inv.UsedSlots());   // apples stack, knives do not
            Assert.Equal(4, inv.Remove("apple", 4));
            Assert.Equal(1, inv.Count("apple"));
            Assert.Equal(2, inv.Remove("knife", 0));
            Assert.False(inv.Has("knife"));
        }
    }
}
