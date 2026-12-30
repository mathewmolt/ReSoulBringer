// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The inventory's middle button (the pentagram) sends an item to Malkuth's store in the Hex
    // (inv_screen_handle_item_drop 0x62d638, shop_hexk_add_item 0x634ab4).
    public class HexStoreTests
    {
        static readonly UiRect Pentagram = UiRect.FromArt(571, 331, 632, 392);

        static UiInput At(UiRect r, bool down)
        {
            UiInput p = new UiInput();
            p.PointerX = (r.X0 + r.X1) * 0.5f;
            p.PointerY = (r.Y0 + r.Y1) * 0.5f;
            p.PointerDown = down;
            return p;
        }

        static void Drag(InventoryScreen s, UiRect from, UiRect to, bool shift)
        {
            UiInput press = At(from, true);
            press.Click = true;
            press.Shift = shift;
            s.Handle(press);
            s.Handle(At(to, true));
            s.Handle(At(to, false));
        }

        static InventoryScreen Screen(PlaySession s, List<int> sounds)
        {
            InventoryScreen screen = new InventoryScreen(s.World.Player, s.Items);
            screen.Sound = sounds.Add;
            screen.HexOpen = () => ItemActions.HexStoreOpen(s);
            screen.SendToHex = it => ItemActions.SendToHexStore(s, it);
            return screen;
        }

        static Item Put(PlaySession s, int slot, string name, int count)
        {
            Item it = Item.Create(s.Items.Find(name), "", count);
            s.World.Player.Backpack[slot] = it;
            return it;
        }

        static PlaySession Session(params string[] flags)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("eriv", out scripts, flags);
            for (int i = 0; i < Inventory.BackpackSlots; i++)
                s.World.Player.Backpack[i] = null;
            return s;
        }

        [GameDataFact]
        public void PentagramSendsSwordsToTheHex()
        {
            PlaySession s = Session("mj_BEEN_TO_HEX");
            List<int> sounds = new List<int>();
            InventoryScreen screen = Screen(s, sounds);
            Shop store = s.World.Shops.Find(ShopTable.HexStore);
            int before = store.Items.Count;
            Item a = Put(s, 0, "longsword", 1), b = Put(s, 1, "longsword", 1);
            s.World.Player.Held = a;
            Drag(screen, InventoryScreen.Cell(0), Pentagram, false);
            Drag(screen, InventoryScreen.Cell(1), Pentagram, false);
            Assert.Null(s.World.Player.Backpack[0]);
            Assert.Null(s.World.Player.Backpack[1]);
            Assert.Null(s.World.Player.Held);
            Assert.Null(screen.Dragging);
            Assert.Equal(before + 2, store.Items.Count);
            Assert.Same(a, store.Items[before]);
            Assert.Same(b, store.Items[before + 1]);
            Assert.Equal(2, sounds.FindAll(x => x == InventoryScreen.SndHex).Count);
        }

        [GameDataFact]
        public void NothingIsSentBeforeTheHexOrForQuestItems()
        {
            PlaySession s = Session();
            List<int> sounds = new List<int>();
            InventoryScreen screen = Screen(s, sounds);
            Shop store = s.World.Shops.Find(ShopTable.HexStore);
            int before = store.Items.Count;
            Item sword = Put(s, 0, "longsword", 1);
            Drag(screen, InventoryScreen.Cell(0), Pentagram, false);
            Assert.Same(sword, s.World.Player.Backpack[0]);
            Assert.DoesNotContain(InventoryScreen.SndRefuse, sounds);

            s.World.Flags.Set("mj_BEEN_TO_HEX", 1);
            Item staff = Put(s, 1, "lore_staff", 1);
            Drag(screen, InventoryScreen.Cell(1), Pentagram, false);
            Assert.Same(staff, s.World.Player.Backpack[1]);
            Assert.Contains(InventoryScreen.SndRefuse, sounds);
            Assert.Equal(before, store.Items.Count);
        }

        [GameDataFact]
        public void StacksJoinAndShiftSendsOne()
        {
            PlaySession s = Session("mj_BEEN_TO_HEX");
            InventoryScreen screen = Screen(s, new List<int>());
            Shop store = s.World.Shops.Find(ShopTable.HexStore);
            int before = store.Items.Count;
            Item apples = Put(s, 0, "apple", 4);
            Drag(screen, InventoryScreen.Cell(0), Pentagram, true);
            Assert.Equal(3, apples.Quantity);
            Assert.Equal(before + 1, store.Items.Count);
            Drag(screen, InventoryScreen.Cell(0), Pentagram, false);
            Assert.Null(s.World.Player.Backpack[0]);
            Assert.Equal(before + 1, store.Items.Count);
            Assert.Equal(4, store.Items[before].Quantity);
        }

        // Swords picked up on a level keep their map position; the store's name as their level must not make the
        // loader take them for items lying on a map. A bag goes with its contents.
        [GameDataFact]
        public void SentItemsSurviveSaveAndLoadOnce()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog c = ItemCatalog.Load(fs);
            string d = SaveFormatTests.SampleDirs()[0];
            byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
            SaveGameFiles s = SaveGameFiles.Read(File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName)), script, new byte[0]);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(s, c, w);
            Shop store = w.Shops.Find(ShopTable.HexStore);
            int before = store.Items.Count, map = w.MapItems.Count;
            for (int i = 0; i < 2; i++)
                Assert.True(store.Store(Item.Create(c.Find("longsword"), "", 1)));
            Item sack = Item.Create(c.Find("sack2"), "", 1);
            WorldObjectList.AddToContainer(sack, Item.Create(c.Find("apple"), "", 3));
            Assert.True(store.Store(sack));
            OriginalSave.Apply(w, s, null);
            foreach (Item it in store.Items)
            {
                s.Main.Entities[it.SaveIndex].X = 16684;
                s.Main.Entities[it.SaveIndex].Y = 20170;
            }

            SaveGameFiles back = SaveGameFiles.Read(s.Main.Write(), script, new byte[0]);
            WorldState w2 = WorldState.NewGame(fs);
            OriginalSave.Load(back, c, w2);
            Shop store2 = w2.Shops.Find(ShopTable.HexStore);
            Assert.Equal(before + 3, store2.Items.Count);
            Assert.Equal("longsword", store2.Items[before].Def.Name);
            Assert.Equal("longsword", store2.Items[before + 1].Def.Name);
            Assert.Equal(ShopTable.HexStore, store2.Items[before].Level);
            Assert.Contains(store2.Items[before + 2].Contents, x => x != null && x.Def.Name == "apple" && x.Quantity == 3);
            Assert.Equal(map, w2.MapItems.Count);
        }
    }
}
