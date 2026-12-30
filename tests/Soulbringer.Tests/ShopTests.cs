// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/shops.md: the shop table, Stock / Restock, prices, the trade screen, the save's SHOPSSTART.
    public class ShopTests
    {
        static ItemDef Def(int value, int maxCond, bool stack)
        {
            ItemDef d = new ItemDef();
            d.Name = "t" + value;
            d.Value = value;
            d.MaxCondition = maxCond;
            d.MaxStack = stack ? 99 : 1;
            return d;
        }

        [Fact]
        public void PricesFollowTheOriginal()
        {
            Item sword = Item.Create(Def(100, 50, false), "", 1);
            // single-precision multipliers as the original's: 0.9f * 100 = 89.99999 -> 89
            Assert.Equal(89, ShopPrices.Buy(sword, 0.9f));
            Assert.Equal(64, ShopPrices.Sell(sword, 0.65f));    // full condition: V * mult
            sword.Condition = 49;
            Assert.Equal(32, ShopPrices.Sell(sword, 0.65f));    // damaged: half (cond / max = 0)
            Assert.Equal(1, ShopPrices.Buy(Item.Create(Def(0, 0, false), "", 1), 1.0f));   // at least 1
            Assert.Equal(0, ShopPrices.Buy(sword, 0.0f));
            Assert.Equal(1, ShopPrices.Repair(sword, 1.0f));    // 100 * 0.5 * 1/50 = 1
            Assert.Equal(5, ShopPrices.Identify(sword));
        }

        [Fact]
        public void StockMergesAndRestockCountsEntries()
        {
            ShopTable t = ShopTable.Defaults();
            Assert.Equal(20, t.Shops.Count);
            Assert.Equal(0x13, t.Find("hamm_shop").Flags22);
            ItemDef arrow = Def(1, 0, true);
            t.Stock("HAMM_SHOP", arrow, 4);
            t.Stock("HAMM_SHOP", arrow, 6);
            Shop s = t.Find("HAMM_SHOP");
            Assert.Single(s.Items);
            Assert.Equal(10, s.Items[0].Quantity);
            // Restock counts entries, not units (and only the first max(1, n - 11)): one entry -> adds min - 1.
            t.Restock("HAMM_SHOP", arrow, 10);
            Assert.Equal(19, s.Items[0].Quantity);
            t.DelStock("HAMM_SHOP", arrow);
            Assert.Empty(s.Items);
            Assert.Equal(0x8, ShopTable.Mask("EMMA_SHOP"));
        }

        // Buying through the screen: gold goes, one unit to the backpack.
        [Fact]
        public void BuyAndSellOnTheScreen()
        {
            ShopTable t = ShopTable.Defaults();
            ItemDef ham = Def(10, 0, true);
            ham.UseFlags[0] = 0x8;   // EMMA buys it
            t.Stock("EMMA_SHOP", ham, 3);
            Inventory inv = new Inventory();
            inv.Gold = 20;
            ShopScreen sc = new ShopScreen(t.Find("EMMA_SHOP"), inv, null, "EMMA", 2);
            sc.Act(sc.List[0]);
            Assert.Equal(10, inv.Gold);
            Assert.Equal(1, inv.Count(ham.Name));
            Assert.Equal(2, t.Find("EMMA_SHOP").Items[0].Quantity);
            sc.SetMode(9);
            sc.Act(sc.List[0]);
            Assert.Equal(10 + 6, inv.Gold);   // 10 * 0.6667
            Assert.Equal(0, inv.Count(ham.Name));
            Assert.Equal(3, t.Find("EMMA_SHOP").Items[0].Quantity);
        }

        // southsq.s: ShopPanel MELI_SHOP 100 100 MEL BUYSELL. Cards are NOT stackable:
        // obj.dat card_facedn: value 25, MaxStack 1. Exercise mouse dispatch, not just AddTo.
        [GameDataFact]
        public void MelRepeatedPurchasesTerminateAndRefuseFullBackpack()
        {
            ItemCatalog catalog = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            ItemDef card = catalog.Find("card_facedn");
            Assert.Equal(25, card.Value);
            Assert.False(card.IsStackable());
            ShopTable table = ShopTable.Defaults();
            for (int i = 0; i < 60; i++)
                table.Stock("MELI_SHOP", card, 1);
            Inventory inv = new Inventory();
            inv.Gold = 10000;
            Shop shop = table.Find("MELI_SHOP");
            ShopScreen screen = new ShopScreen(shop, inv, catalog, "MEL", 2);
            List<string> messages = new List<string>();
            screen.Post = messages.Add;
            for (int i = 0; i < 60; i++)
                ClickFirst(screen);
            Assert.Equal(25, inv.Count("card_facedn"));
            Assert.Equal(25, inv.UsedSlots());
            Assert.Equal(10000 - 25 * 25, inv.Gold);
            Assert.Equal(35, shop.Items.Count);
            Assert.Equal(35, messages.Count);
            Assert.All(messages, m => Assert.Equal("You do not have enough space", m));
        }

        [GameDataFact]
        public void MelStackablesMergeEvenWithFullBackpackAndStopAtInsufficientGold()
        {
            ItemCatalog catalog = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            foreach (string name in new[] { "apple", "arrow", "ham" })
            {
                ItemDef def = catalog.Find(name);
                Assert.True(def.IsStackable());
                Inventory inv = new Inventory();
                for (int i = 0; i < inv.Backpack.Length; i++)
                    inv.Backpack[i] = Item.Create(catalog.Find("card_facedn"), "", 1);
                inv.Backpack[24] = Item.Create(def, "", 1);
                ShopTable table = ShopTable.Defaults();
                table.Stock("MELI_SHOP", def, 201);
                Shop shop = table.Find("MELI_SHOP");
                int cost = ShopPrices.Buy(shop.Items[0], shop.BuyMult);
                inv.Gold = 200 * cost;
                ShopScreen screen = new ShopScreen(shop, inv, catalog, "MEL", 2);
                List<string> messages = new List<string>();
                screen.Post = messages.Add;
                for (int i = 0; i < 201; i++)
                    ClickFirst(screen);
                Assert.Equal(201, inv.Count(name)); // IsMultiple is a boolean, not a stack cap (0x542458).
                Assert.Equal(0, inv.Gold);
                Assert.Single(shop.Items);
                Assert.Equal(1, shop.Items[0].Quantity);
                Assert.Equal(new[] { "You have insufficient funds" }, messages);
            }
        }

        [Fact]
        public void BuySearchesNestedFreeSlotThenRefusesWithoutCharging()
        {
            ItemDef card = Def(25, 0, false);
            ItemDef bagDef = new ItemDef { Name = "bag", Flags = ItemDef.FlagContainer, ContainerSlots = 25 };
            Inventory inv = new Inventory();
            for (int i = 0; i < inv.Backpack.Length; i++)
                inv.Backpack[i] = Item.Create(card, "", 1);
            Item outer = Item.Create(bagDef, "", 1), inner = Item.Create(bagDef, "", 1);
            Inventory.Pad(outer);
            Inventory.Pad(inner);
            for (int i = 0; i < 25; i++)
            {
                outer.Contents[i] = Item.Create(card, "", 1);
                inner.Contents[i] = Item.Create(card, "", 1);
            }
            inv.Backpack[0] = outer;
            outer.Contents[0] = inner;
            inner.Contents[24] = null;
            inv.Gold = 100;
            ShopTable table = ShopTable.Defaults();
            table.Stock("MELI_SHOP", card, 2);
            Shop shop = table.Find("MELI_SHOP");
            ShopScreen screen = new ShopScreen(shop, inv, null, "MEL", 2);
            List<string> messages = new List<string>();
            screen.Post = messages.Add;
            ClickFirst(screen);
            Assert.NotNull(inner.Contents[24]);
            Assert.Equal(75, inv.Gold);
            for (int i = 0; i < 100; i++)
                ClickFirst(screen);
            Assert.Equal(75, inv.Gold);
            Assert.Single(shop.Items);
            Assert.Equal(1, shop.Items[0].Quantity);
            Assert.Equal(100, messages.Count);
        }

        [Fact]
        public void BoughtStackPrefersDirectSlotAndPreservesIdentification()
        {
            ItemDef def = Def(10, 0, true);
            Item bag = Item.Create(new ItemDef { Name = "bag", Flags = ItemDef.FlagContainer, ContainerSlots = 25 }, "", 1);
            Item nested = Item.Create(def, "", 2);
            Item direct = Item.Create(def, "", 3);
            bag.Contents.Add(nested);
            Inventory inv = new Inventory();
            inv.Backpack[0] = bag;
            inv.Backpack[1] = direct;
            inv.Gold = 10;
            ShopTable table = ShopTable.Defaults();
            table.Stock("MELI_SHOP", def, 1); // Stock identifies the incoming item.
            ShopScreen screen = new ShopScreen(table.Find("MELI_SHOP"), inv, null, "MEL", 2);
            ClickFirst(screen);
            Assert.Equal(2, nested.Quantity);
            Assert.Equal(4, direct.Quantity);
            Assert.True(Item.IsIdentified(direct)); // inv_try_merge_or_add_item 0x542458 propagates bit 1.
            Assert.Empty(table.Find("MELI_SHOP").Items);
        }

        // Use Mel's actual seeing code unchanged: includes the shop wait, counted deletion, random
        // unique-card selection and repeat WHILE. Before the fix the four-word delete was never dispatched.
        [GameDataFact]
        public void MelSeeingConsumesEveryPurchasedCardAndFinishes()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string source = fs.ReadAllText("data/script/southsq.s");
            int start = source.LastIndexOf("MessagesOff", source.IndexOf("ShopPanel"));
            int end = source.IndexOf("MessagesOn", start) + "MessagesOn".Length;
            ScriptFile file = ScriptFile.Parse("VIG Seeing TRUE\r\n" + source.Substring(start, end - start) + "\r\nEND\r\n", "mel-seeing.s");
            Assert.Empty(file.Errors);
            PlaySession play = new PlaySession();
            play.Items = ItemCatalog.Load(fs);
            play.World.Shops = ShopTable.Defaults();
            play.HasShopUi = true;
            play.World.Player.Gold = 1000;
            ScriptWorld scripts = new ScriptWorld(play);
            // Sixteen cards are stocked by shops.s; buy them over two visits to preserve the unique flags.
            for (int visit = 0; visit < 2; visit++)
            {
                for (int i = 0; i < 8; i++)
                    play.World.Shops.Stock("MELI_SHOP", play.Items.Find("card_facedn"), 1);
                scripts.Engine.RunBlock(file.Blocks[0]);
                Assert.IsType<ShopWait>(scripts.Engine.CurrentWait());
                ShopScreen screen = new ShopScreen(play.PendingShop, play.World.Player, play.Items, "MEL", 2);
                play.PendingShop = null;
                play.ShopOpen = true;
                for (int i = 0; i < 8; i++)
                    ClickFirst(screen);
                Assert.Equal(8, play.World.Player.Count("card_facedn"));
                play.ShopOpen = false;
                for (int tick = 0; tick < 20 && scripts.Engine.Busy(); tick++)
                    scripts.Engine.Tick(1.0 / 30, 0.05);
                Assert.False(scripts.Engine.Busy());
                Assert.Equal(0, play.World.Player.Count("card_facedn"));
                Assert.Equal((visit + 1) * 8, play.World.Player.UsedSlots());
            }
            Assert.Equal(600, play.World.Player.Gold);
            for (int i = 0; i < 16; i++)
                Assert.True(play.World.Flags.Has("gg_CARD" + i));
            Assert.False(play.Messages.Muted);
        }

        [GameDataFact]
        public void CountedDeleteRemovesOnlyRequestedUnitsAndUncountedDeletesAll()
        {
            PlaySession play = new PlaySession();
            play.Items = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            ScriptWorld scripts = new ScriptWorld(play);
            play.World.Player.Give(Item.Create(play.Items.Find("apple"), "", 20));
            scripts.Engine.ExecuteNow("DeleteObjectsInBackpackWithID P apple 3");
            Assert.Equal(17, play.World.Player.Count("apple"));
            scripts.Engine.ExecuteNow("DeleteObjectsInBackpackWithID P apple 0");
            Assert.Equal(17, play.World.Player.Count("apple"));
            scripts.Engine.ExecuteNow("DeleteObjectsInBackpackWithID P apple");
            Assert.Equal(0, play.World.Player.Count("apple"));
        }

        static void ClickFirst(ShopScreen screen)
        {
            UiRect cell = ShopScreen.Cell(0);
            UiInput input = new UiInput();
            input.Click = true;
            input.PointerDown = true;
            input.PointerX = (cell.X0 + cell.X1) / 2;
            input.PointerY = (cell.Y0 + cell.Y1) / 2;
            input.Seconds = 1f / 30;
            screen.Handle(input);
        }

        // The trade screen's layout at 640x480 as the original computes it (shop_ui_create_screen,
        // shop_ui_build_item_list, shop_ui_create_gold_and_weight_text): whole pixels, truncated.
        [Fact]
        public void TradeScreenLayoutIsTheOriginals()
        {
            UiRect c0 = ShopScreen.Cell(0), c24 = ShopScreen.Cell(24);
            Assert.Equal(new UiRect(372, 64, 415, 108), c0);        // centre (472, 92) art -> (393, 86), 43 x 44
            Assert.Equal(new UiRect(572, 270, 615, 314), c24);      // (712, 312) art
            Assert.Equal(375, ShopScreen.PriceX(0));                // (472 - 26 + 5) * 640/768
            Assert.Equal(69, ShopScreen.PriceY(0));                 // (92 - 15.667) * 480/512 - 2
            Assert.Equal(102, ShopScreen.CountY(0, true));          // (92 + 15.667) * 480/512 + 2
            Assert.Equal(150, ShopScreen.GoldX);
            Assert.Equal(270, ShopScreen.GoldY);
            Assert.Equal(519, ShopScreen.WeightX);
            Assert.Equal(450, ShopScreen.CaptionX);
            Assert.Equal(386, ShopScreen.WeightY);
            Assert.Equal(new UiRect(91, 312, 205, 330), ShopScreen.Tab(0));
            Assert.Equal(new UiRect(91, 374, 205, 392), ShopScreen.Tab(3));
            Assert.Equal(new UiRect(79, 79, 223, 223), ShopScreen.PortraitRect);
            Assert.Equal(new UiRect(300, 241, 337, 282), ShopScreen.Crumb(0));
        }

        // Tabs: Buy / Sell / -- / Exit; a switch plays 0x1cd; selling plays 0x1c9; Exit closes.
        [Fact]
        public void TradeScreenTabsAndSounds()
        {
            ShopTable t = ShopTable.Defaults();
            ItemDef ham = Def(10, 0, true);
            ham.UseFlags[0] = 0x8;
            t.Stock("EMMA_SHOP", ham, 3);
            Inventory inv = new Inventory();
            inv.Gold = 5;
            ShopScreen sc = new ShopScreen(t.Find("EMMA_SHOP"), inv, null, "EMMA", 2);
            List<int> sounds = new List<int>();
            sc.Sound = sounds.Add;
            sc.Act(sc.List[0]);                                     // 10 gold > 5: refused
            Assert.Equal(ShopScreen.SndRefuse, sounds[0]);
            Assert.Equal(3, t.Find("EMMA_SHOP").Items[0].Quantity);
            UiRect sell = ShopScreen.Tab(1);
            UiInput click = new UiInput();
            click.Click = true;
            click.PointerDown = true;
            click.PointerX = (sell.X0 + sell.X1) / 2;
            click.PointerY = (sell.Y0 + sell.Y1) / 2;
            sc.Handle(click);
            Assert.Equal(9, sc.Mode);
            Assert.Equal(ShopScreen.SndTab, sounds[1]);
            inv.Backpack[0] = Item.Create(ham, "", 2);
            sc.Rebuild();
            sc.Act(sc.List[0]);
            Assert.Equal(ShopScreen.SndBuy, sounds[2]);
            Assert.Equal(5 + 6, inv.Gold);
            UiRect exit = ShopScreen.Tab(3);
            click.PointerX = (exit.X0 + exit.X1) / 2;
            click.PointerY = (exit.Y0 + exit.Y1) / 2;
            Assert.Equal(MenuEventKind.Back, sc.Handle(click).Kind);
        }

        // Shops round-trip: a changed shop's stock is written into the save and read back.
        [GameDataFact]
        public void ShopStockSavesAndLoads()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog c = ItemCatalog.Load(fs);
            List<string> dirs = SaveFormatTests.SampleDirs();
            string d = dirs[0];
            byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
            byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
            SaveGameFiles s = SaveGameFiles.Read(main, script, new byte[0]);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(s, c, w);
            Assert.Equal(20, w.Shops.Shops.Count);
            int before = w.Shops.Find("WILL_SHOP").Items.Count;
            w.Shops.Stock("WILL_SHOP", c.Find("knife"), 2);
            w.Shops.Stock("WILL_SHOP", c.Find("apple"), 3);
            OriginalSave.Apply(w, s, null);
            byte[] mw = s.Main.Write();
            SaveGameFiles back = SaveGameFiles.Read(mw, script, new byte[0]);
            WorldState w2 = WorldState.NewGame(fs);
            OriginalSave.Load(back, c, w2);
            Shop will = w2.Shops.Find("WILL_SHOP");
            Assert.True(will.Items.Count >= before + 1);
            int apples = 0;
            foreach (Item it in will.Items)
            {
                if (it.Def.Name == "apple")
                    apples += it.Quantity;
            }
            Assert.True(apples >= 3);
        }
    }
}
