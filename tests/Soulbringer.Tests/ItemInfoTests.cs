// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/inventory.md 4b/4c: the paper doll, the item info screen and its actions.
    public class ItemInfoTests
    {
        [Fact]
        public void FigDatGoesToEquipmentSlots()
        {
            string text = "102 105 140 135 68 184 204 190 163 129 71 71 102 250 138 120 102 102 138 138 106 108 130 130 " +
                "125 60 90 90 152 64 97 97 44 80 256 250 47 225 51 51 247 225 51 51  CHEST LEGS BELT FEET ARMS HANDS HEAD TALISMAN ROBE RING0 RING1";
            Assert.Equal(PaperDoll.Shipped, PaperDoll.Parse(text));
        }

        [Fact]
        public void ActionsDatLineParses()
        {
            ActionsDat a = ActionsDat.Parse("START 0 apple act035 ad0000 0 0 0 0 0 0 0 0 0 # 1 MOAL1 160 0 0 # 1 0 0 0  END\r\n" +
                "START 553 mace act012 ad0000 0 0 0 0 0 0 0 0 0 M1H 3 # 0 0 14 # 0 0 0 0  END\r\n");
            Assert.Equal(2, a.All.Count);
            Assert.Equal("act035", a.All[0].LabelKey);
            Assert.Equal("MOAL1", a.All[0].Anim);
            Assert.Equal(160, a.All[0].Word1C);
            Assert.Equal(0x100u, a.All[0].Flags);
            Assert.Equal(1, a.All[1].WeaponClass);
            Assert.Single(a.ForItem("apple"));
            Assert.Empty(a.ForItem("mace"));   // weapon moves are not item actions
        }

        [Fact]
        public void RepairStateBands()
        {
            Assert.Equal("pf0005", ItemInfoScreen.RepairKey(100, 100));
            Assert.Equal("pf0006", ItemInfoScreen.RepairKey(80, 100));
            Assert.Equal("pf0007", ItemInfoScreen.RepairKey(60, 100));
            Assert.Equal("pf0008", ItemInfoScreen.RepairKey(35, 100));
            Assert.Equal("pf0009", ItemInfoScreen.RepairKey(34, 100));
        }

        // Eating an apple from the info screen: +20 HP (capped), one apple fewer; the screens close.
        [GameDataFact]
        public void EatingAnAppleHealsAndConsumesOne()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            WorldState w = new WorldState();
            w.Player.Give(Item.Create(cat.Find("apple"), "a", 2));
            w.Hp = 50;
            w.HpMax = 100;
            InventoryScreen inv = new InventoryScreen(w.Player, cat);
            inv.UseAction = delegate(ActionDef a) { return ItemUse.Use(w, a); };
            int cell = -1;
            for (int i = 0; i < Inventory.BackpackSlots; i++)
            {
                if (w.Player.Backpack[i] != null)
                    cell = i;
            }
            UiRect r = InventoryScreen.Cell(cell);
            UiInput right = new UiInput();
            right.PointerX = (r.X0 + r.X1) / 2;
            right.PointerY = (r.Y0 + r.Y1) / 2;
            right.RightClick = true;
            inv.Handle(right);
            Assert.NotNull(inv.Info);
            Assert.Equal("Eat", cat.ActionName(inv.Info.Actions[0]));
            UiRect e = ItemInfoScreen.ActionRect(0);
            UiInput click = new UiInput();
            click.PointerX = (e.X0 + e.X1) / 2;
            click.PointerY = (e.Y0 + e.Y1) / 2;
            click.Click = true;
            MenuEvent ev = inv.Handle(click);
            Assert.Equal(MenuEventKind.Back, ev.Kind);
            Assert.Null(inv.Info);
            Assert.Equal(70, w.Hp);
            Assert.Equal(1, w.Player.Count("apple"));
            w.Hp = 95;
            Assert.True(ItemUse.Use(w, cat.Actions.ForItem("apple")[0]));
            Assert.Equal(100, w.Hp);
            Assert.Equal(0, w.Player.Count("apple"));
            Assert.False(ItemUse.Use(w, cat.Actions.ForItem("apple")[0]));   // none carried
        }

        // The bottom bar acts on the release: the click that closes the info screen must not reach the inventory's own
        // bar under it. Left and middle (NF-040) and Esc lead to the inventory, right to the character screen.
        [GameDataFact]
        public void ClosingTheInfoScreenLeavesTheInventoryOpen()
        {
            ItemCatalog cat = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            for (int b = 0; b < 4; b++)
            {
                InventoryScreen inv = new InventoryScreen(new Inventory(), cat);
                inv.Info = new ItemInfoScreen(Item.Create(cat.Find("apple"), "a", 1), cat);
                string seen = "";
                if (b == 3)
                    seen += Name(inv.Handle(new UiInput { Escape = true }));
                UiRect r = ItemInfoScreen.Buttons[b % 3];
                float x = (r.X0 + r.X1) / 2, y = (r.Y0 + r.Y1) / 2;
                if (b < 3)
                {
                    seen += Name(inv.Handle(new UiInput { PointerX = x, PointerY = y, Click = true, PointerDown = true }));
                    Assert.NotNull(inv.Info);
                    seen += Name(inv.Handle(new UiInput { PointerX = x, PointerY = y, PointerDown = true }));
                }
                for (int i = 0; i < 3; i++)
                    seen += Name(inv.Handle(new UiInput { PointerX = x, PointerY = y }));
                Assert.Null(inv.Info);
                Assert.Equal(b == 2 ? "character" : "", seen);
            }
        }

        static string Name(MenuEvent e)
        {
            return e.Kind == MenuEventKind.None ? "" : e.Item != null ? e.Item.Id : e.Kind.ToString();
        }

        // An identified weapon ends with the lowest and highest damage of its moves; an unidentified one does not show it.
        [GameDataTheory]
        [InlineData("waraxe", "Damage: 55 - 150")]
        [InlineData("longsword", "Damage: 25 - 85")]
        [InlineData("execblade", "Damage: 85 - 250")]
        [InlineData("apple", null)]
        public void WeaponInfoShowsTheDamage(string name, string line)
        {
            ItemCatalog cat = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            Item it = Item.Create(cat.Find(name), "a", 1);
            it.Flags |= Item.FlagIdentified;
            List<string> l = new ItemInfoScreen(it, cat).Lines(null);
            Assert.Equal(line, l.Find(x => x.StartsWith("Damage")));
            if (line != null)
                Assert.Equal(line, l[l.Count - 1]);
            it.Flags &= ~Item.FlagIdentified;
            if (!Item.IsIdentified(it))
                Assert.DoesNotContain(new ItemInfoScreen(it, cat).Lines(null), x => x.StartsWith("Damage"));
        }

        // Info text of an identified armour piece: name, description, weight, repair state.
        [GameDataFact]
        public void ArmourInfoLines()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            Item it = Item.Create(cat.Find("ar_ltr_ft_soft"), "b", 1);
            ItemInfoScreen s = new ItemInfoScreen(it, cat);
            List<string> l = s.Lines(null);
            Assert.Equal("Boots made from soft leather.", l[2]);
            Assert.StartsWith("Weight: ", l[4]);
            Assert.Equal("raw/lboots", PaperDoll.Image(it));
        }
    }
}
