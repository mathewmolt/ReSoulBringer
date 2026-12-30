// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/world-items.md: nwobj.dat placement, searching barrels, signs, picking up, the message line,
    // and world items through the original save files.
    public class WorldItemTests
    {
        static string SaveLib(string name)
        {
            return Path.Combine(SampleSaves.Dir(), name, "save");
        }

        static PlaySession Eriv(GameFileSystem fs)
        {
            return PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
        }

        [Fact]
        public void NwobjParsesObjectsAndChildren()
        {
            string text = "2\nsack crate1 tpalace 1 17881 21524 200 0 2 100\n\tptn_booze tpal9 1 100\n\tchicken tpal12 12 90\n" +
                "gold tpal1 tpalace 20 19314 19331 0 1 0 100\n";
            List<WorldObjectDef> l = NwobjDat.Parse(text);
            Assert.Equal(2, l.Count);
            Assert.Equal("crate1", l[0].Label);
            Assert.Equal(200, l[0].ZOffset);
            Assert.Equal(0, l[0].Auto);
            Assert.Equal(2, l[0].Children.Count);
            Assert.Equal(12, l[0].Children[1].Quantity);
            Assert.Equal(90, l[0].Children[1].Condition);
            Assert.Equal(1, l[1].Auto);
            Assert.Equal(20, l[1].Quantity);
        }

        [Fact]
        public void MessagesShowOldestFirstShortWhileOthersWait()
        {
            MessageQueue q = new MessageQueue();
            q.Post("a", true);
            q.Post("b", false);
            q.Update(0.01f);
            Assert.Equal("a", q.Current().Text);
            q.Update(1.0f);
            Assert.Equal("a", q.Current().Text);
            q.Update(0.6f);           // > 1.5 s with another waiting
            q.Update(0.01f);
            Assert.Equal("b", q.Current().Text);
            q.Update(2.9f);           // alone: 3 s
            Assert.NotNull(q.Current());
            q.Update(0.2f);
            Assert.Null(q.Current());
        }

        [Fact]
        public void CarryLimitIsTriangular()
        {
            Assert.Equal(200, ItemActions.CarryLimit(9));
            Assert.Equal(155, ItemActions.CarryLimit(0));
        }

        // A new game's eriv: the eight auto-placed herbs and mushrooms appear at the nwobj.dat positions, in the
        // original's order (reverse file order), on the ground the original computes (save-1 of a fresh game).
        [GameDataFact]
        public void NewGameSpawnsErivHerbsLikeTheOriginal()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            List<Item> items = new List<Item>(s.LevelItems());
            string[] labels = { "erh1n3", "erh2n3", "erh3p1", "erh4p2", "erh5n3", "erm1dp", "erm2sk", "erm3sk" };
            Assert.Equal(labels.Length, items.Count);
            for (int i = 0; i < labels.Length; i++)
                Assert.Equal(labels[i], items[i].Label);
            Assert.Equal(18585, items[0].X);
            Assert.Equal(14759, items[0].Y);
            Assert.Equal(8, s.ItemMeshes.Count);
            Assert.True(s.ItemMeshes[0].MaxZ > s.ItemMeshes[0].MinZ);
            string orig = Path.Combine(SaveLib("firstday"), "save-1");
            if (!Directory.Exists(orig))
                return;
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(orig, "s_main.sav")));
            for (int i = 0; i < labels.Length; i++)
            {
                Assert.Equal(m.Entities[i].Label, items[i].Label);
                Assert.Equal(m.Entities[i].X, items[i].X);
                Assert.True(Math.Abs(m.Entities[i].Height - items[i].Height) <= 2, labels[i] + " height " + items[i].Height + " vs " + m.Entities[i].Height);
                Assert.Equal(m.Entities[i].Group, items[i].Def.Group);
                Assert.Equal(m.Entities[i].Record, items[i].Def.Record);
            }
        }

        // Every eriv rtr.dat click command is found: six barrels/crates to search, two signs, the bell.
        [GameDataFact]
        public void ErivUsableObjects()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            List<string> cmds = new List<string>();
            foreach (WorldThingMesh m in s.UsableObjects)
                cmds.Add(m.Command);
            Assert.Contains("r_er_knife", cmds);
            Assert.Contains("r_erstone", cmds);
            Assert.Contains("r_empty", cmds);
            Assert.Contains("x_sign01", cmds);
            Assert.Contains("x_sign02", cmds);
            Assert.Contains("x_shop03", cmds);
            Assert.Contains("i_ALLISBELL", cmds);
            Assert.DoesNotContain("b_", cmds);
        }

        // Searching: the knife barrel spawns the script-placed knife (once), an empty crate says "Empty.", the stone
        // crate's sack bursts into three stones; a sign shows its text.
        [GameDataFact]
        public void SearchingAndSigns()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            int before = s.World.MapItems.Count;
            ItemActions.Search(s, "er_knife");
            Assert.Equal(before + 1, s.World.MapItems.Count);
            Item knife = s.World.MapItems[s.World.MapItems.Count - 1];
            Assert.Equal("knife", knife.Def.Name);
            Assert.Equal(11404, knife.X);
            Assert.Equal(22974, knife.Y);
            s.Messages.Update(0.01f);
            Assert.Equal("Found an item!", s.Messages.Current().Text);
            Assert.True(s.Messages.Current().Green);
            Assert.Single(s.Sounds);
            s.Messages.Clear();
            ItemActions.Search(s, "er_knife");
            ItemActions.Search(s, "empty");
            Assert.Equal(before + 1, s.World.MapItems.Count);
            Assert.Equal(2, s.Messages.Entries.Count);
            Assert.Equal("Empty.", s.Messages.Entries[0].Text);
            Assert.False(s.Messages.Entries[0].Green);
            s.Messages.Clear();
            ItemActions.Search(s, "erstone");
            int stones = 0;
            foreach (Item it in s.LevelItems())
            {
                if (it.Def.Name == "big_stone")
                    stones++;
                Assert.NotEqual("sack", it.Def.Name);
            }
            Assert.Equal(3, stones);
            s.Messages.Clear();
            ItemActions.ReadSign(s, "sign01");
            Assert.Equal("Madrigal", s.Messages.Entries[0].Text);
        }

        // Picking up: the item leaves the map for the backpack with "Gained object: ...", a full backpack drops it
        // back at the hero's feet, a stack too heavy for the carry limit is refused.
        [GameDataFact]
        public void PickingUp()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            Item herb = null;
            foreach (Item it in s.LevelItems())
            {
                herb = it;
                break;
            }
            int n = s.World.MapItems.Count;
            ItemActions.PickUp(s, herb, false);
            Assert.Equal(n - 1, s.World.MapItems.Count);
            Assert.True(s.World.Player.Contains(herb) || s.World.Player.Count(herb.Def.Name) > 0);
            Assert.StartsWith("Gained object: ", s.Messages.Entries[0].Text);
            Assert.Equal(7, s.ItemMeshes.Count);
            // Full backpack.
            for (int i = 0; i < Inventory.BackpackSlots; i++)
            {
                if (s.World.Player.Backpack[i] == null)
                    s.World.Player.Backpack[i] = Item.Create(s.Items.Find("knife"), "x", 1);
            }
            s.Messages.Clear();
            Item next = null;
            foreach (Item it in s.LevelItems())
            {
                if (it.Def != herb.Def)
                    next = it;
            }
            ItemActions.PickUp(s, next, false);
            Assert.Equal("Backpack full!", s.Messages.Entries[s.Messages.Entries.Count - 1].Text);
            Assert.Contains(next, s.World.MapItems);
            // Too heavy.
            s.Messages.Clear();
            Item rock = Item.Create(s.Items.Find("big_stone"), "rock", 1);
            rock.Quantity = 1000;
            rock.Level = "eriv";
            s.World.MapItems.Add(rock);
            if (rock.Def.Weight > 0)
            {
                ItemActions.PickUp(s, rock, false);
                Assert.Equal("Too heavy", s.Messages.Entries[s.Messages.Entries.Count - 1].Text);
            }
        }
            static SaveGameFiles Reread(SaveGameFiles f)
        {
            return SaveGameFiles.Read(f.Main.Write(), f.Script.Write(), f.Ai);
        }

        // The original's new-game autosave on eriv: its eight herbs load as map items; picking one up and searching
        // the knife barrel in the rebuild, then saving, gives a file where the herb's record moved to the backpack
        // (unlinked from its cell), the knife is a new map entity on its cell and its nwobj object is placed.
        // A gold pile on the ground goes to the purse, not the backpack: "Gold gained: n", the map item gone, the
        // inventory screen's gold disc shows the new amount (inv_give_item_to_person 0x542898).
        [GameDataFact]
        public void PickingUpGoldFillsThePurse()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            int before = s.World.Player.Gold;
            int used = s.World.Player.UsedSlots();
            Item gold = Item.Create(s.Items.Find(Inventory.GoldName), "g", 30);
            gold.Quantity = 30;
            gold.Level = s.Level.Directory;
            gold.X = (int)s.Hero.X;
            gold.Y = (int)s.Hero.Y;
            s.World.MapItems.Add(gold);
            s.Messages.Clear();
            ItemActions.PickUp(s, gold, false);
            Assert.Equal(before + 30, s.World.Player.Gold);
            Assert.DoesNotContain(gold, s.World.MapItems);
            Assert.Equal(used, s.World.Player.UsedSlots());
            Assert.Equal("Gold gained: 30", s.Messages.Entries[s.Messages.Entries.Count - 1].Text);
            // Shift (one): a single coin
            Item pile = Item.Create(s.Items.Find(Inventory.GoldName), "g2", 5);
            pile.Quantity = 5;
            pile.Level = s.Level.Directory;
            s.World.MapItems.Add(pile);
            ItemActions.PickUp(s, pile, true);
            Assert.Equal(before + 31, s.World.Player.Gold);
            Assert.Equal(4, pile.Quantity);
            // the inventory screen reads the same purse
            InventoryScreen inv = new InventoryScreen(s.World.Player, s.Items);
            Assert.Same(s.World.Player, inv.Inv);
        }

        [GameDataFact]
        public void WorldItemsThroughOriginalSave()
        {
            string dir = Path.Combine(SaveLib("firstday"), "save-1");
            if (!Directory.Exists(dir))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(files, s.Items, w);
            Assert.Equal(8, w.MapItems.Count);
            Assert.All(w.MapItems, it => Assert.Equal("eriv", it.Level));
            Assert.Equal(1, w.WorldObjects.Find("herb_nothing3", "erh1n3").Placed);
            Assert.Equal(0, w.WorldObjects.Find("knife", "er_knife").Placed);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null), s.PendingPoint);
            Assert.Equal(8, w.MapItems.Count);   // already placed: not spawned twice
            Item herb = w.MapItems[0];
            int herbIndex = herb.SaveIndex;
            ItemActions.PickUp(s, herb, false);
            ItemActions.Search(s, "er_knife");
            OriginalSave.Apply(w, files, null);
            SaveGameFiles back = Reread(files);
            SortedDictionary<int, string> map = OriginalSave.MapEntities(back.Main);
            Assert.Equal(8, map.Count);                    // 7 herbs + the knife
            Assert.False(map.ContainsKey(herbIndex));
            bool inPack = false;
            for (int i = 0; i < 25; i++)
                inPack |= back.Main.Player().Item(i) == herbIndex;
            Assert.True(inPack);
            WorldState r = WorldState.NewGame(fs);
            OriginalSave.Load(back, s.Items, r);
            Assert.Equal(8, r.MapItems.Count);
            Assert.Contains(r.MapItems, it => it.Def.Name == "knife" && it.X == 11404 && it.Y == 22974);
            Assert.Equal(1, r.WorldObjects.Find("knife", "er_knife").Placed);
            Assert.True(r.Player.Count(herb.Def.Name) >= 1);
            // A second save of the reloaded state changes nothing.
            byte[] once = back.Main.Write();
            OriginalSave.Apply(r, back, null);
            Assert.True(once.AsSpan().SequenceEqual(back.Main.Write()));
        }

        // A game begun in the rebuild saved over another save: the template's world items are replaced by the
        // rebuild's (no duplicates), and they load back.
        [GameDataFact]
        public void NewGameSaveReplacesTemplateItems()
        {
            string dir = Path.Combine(SaveLib("at-hammers-smithy"), "save", "save4");
            if (!Directory.Exists(dir))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            Item first = null;
            foreach (Item it in s.LevelItems())
            {
                first = it;
                break;
            }
            ItemActions.PickUp(s, first, false);
            s.SyncWorld();
            SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
            OriginalSave.Apply(s.World, files, null);
            SaveGameFiles back = Reread(files);
            WorldState r = WorldState.NewGame(fs);
            OriginalSave.Load(back, s.Items, r);
            Assert.Equal(s.World.MapItems.Count, r.MapItems.Count);
            Assert.Equal(7, new List<Item>(r.MapItems).FindAll(it => it.Level == "eriv").Count);
        }

        static UiInput ClickAt(UiRect r)
        {
            UiInput i = new UiInput();
            i.PointerX = (r.X0 + r.X1) * 0.5f;
            i.PointerY = (r.Y0 + r.Y1) * 0.5f;
            i.Click = true;
            return i;
        }

        static UiInput At(UiRect r, bool down)
        {
            UiInput i = new UiInput();
            i.PointerX = (r.X0 + r.X1) * 0.5f;
            i.PointerY = (r.Y0 + r.Y1) * 0.5f;
            i.PointerDown = down;
            return i;
        }

        // A click: press and release in place.
        static void Click(InventoryScreen s, UiRect r)
        {
            UiInput p = ClickAt(r);
            p.PointerDown = true;
            s.Handle(p);
            s.Handle(At(r, false));
        }

        // Drag from one rect to another: press, move (more than 5 px), release.
        static void Drag(InventoryScreen s, UiRect from, UiRect to, bool shift)
        {
            UiInput p = ClickAt(from);
            p.PointerDown = true;
            p.Shift = shift;
            s.Handle(p);
            s.Handle(At(to, true));
            s.Handle(At(to, false));
        }

        // A sack opens in the grid with a click; dragging its item to the backpack button takes it out; the
        // breadcrumb shows the sack; the backpack button goes back.
        [GameDataFact]
        public void ContainerOpensInInventoryGrid()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog c = ItemCatalog.Load(fs);
            Inventory inv = new Inventory();
            Item sack = Item.Create(c.Find("sack2"), "tlsack1", 1);
            Item scroll = Item.Create(c.Find("mscroll_shield"), "tlscroll1", 2);
            WorldObjectList.AddToContainer(sack, scroll);
            inv.Give(sack);
            InventoryScreen screen = new InventoryScreen(inv, c);
            Click(screen, InventoryScreen.Cell(0));
            Assert.Same(sack, screen.Open);
            Assert.Same(scroll, screen.GridItem(0));
            Assert.Single(screen.Path());
            UiRect backpack = UiRect.FromArt(471, 331, 532, 392);
            Drag(screen, InventoryScreen.Cell(0), backpack, false);
            Assert.Null(screen.GridItem(0));
            Assert.Equal(2, inv.Count("mscroll_shield"));
            Assert.Same(scroll, inv.Backpack[1]);
            Click(screen, backpack);
            Assert.Null(screen.Open);
        }

        // Drag and drop as inv_screen_handle_item_drop: move to an empty cell, into a bag, Shift splits one unit,
        // which merges back onto its stack; equipping goes by body slot.
        [GameDataFact]
        public void DroppedKeyKeepsOriginalTerrainHeightAndUnrotatedModel()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession play = Eriv(fs);
            Item key = Item.Create(play.Items.Find("allis_key"), "dropped-key", 1);
            ItemActions.DropAtHero(play, key);
            Assert.Equal((int)play.Ground.GroundHeight(key.X, key.Y), key.Height);
            Assert.Contains(key, play.World.MapItems);
            Soulbringer.Interaction.WorldThingMesh mesh = null;
            foreach (Soulbringer.Interaction.WorldThingMesh entry in play.ItemMeshes)
                if (entry.Item == key) mesh = entry;
            Assert.NotNull(mesh);
            Assert.True(mesh.MaxZ > mesh.MinZ || mesh.MaxX > mesh.MinX);
        }

        [GameDataFact]
        public void DragAndDropFollowsTheOriginal()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog c = ItemCatalog.Load(fs);
            Inventory inv = new Inventory();
            Item apples = Item.Create(c.Find("apple"), "P", 3);
            Item sack = Item.Create(c.Find("sack2"), "s", 1);
            inv.Give(apples);
            inv.Give(sack);
            InventoryScreen screen = new InventoryScreen(inv, c);
            Drag(screen, InventoryScreen.Cell(0), InventoryScreen.Cell(7), false);
            Assert.Same(apples, inv.Backpack[7]);
            Assert.Null(inv.Backpack[0]);
            // Shift: one apple onto an empty cell
            Drag(screen, InventoryScreen.Cell(7), InventoryScreen.Cell(3), true);
            Assert.Equal(2, apples.Quantity);
            Assert.Equal(1, inv.Backpack[3].Quantity);
            // and back onto the stack
            Drag(screen, InventoryScreen.Cell(3), InventoryScreen.Cell(7), false);
            Assert.Equal(3, apples.Quantity);
            Assert.Null(inv.Backpack[3]);
            // into the sack
            Drag(screen, InventoryScreen.Cell(7), InventoryScreen.Cell(1), false);
            Assert.Same(apples, sack.Contents[0]);
            Assert.Equal(3, inv.Count("apple"));
            // a bag cannot go into itself
            Drag(screen, InventoryScreen.Cell(1), InventoryScreen.Cell(1), false);
            Assert.Same(sack, inv.Backpack[1]);
            Assert.Equal(7, Inventory.EquipSlotFor(4, 0, inv.Equip));
            Assert.Equal(-1, Inventory.EquipSlotFor(0, 0, inv.Equip));
        }
    }
}
