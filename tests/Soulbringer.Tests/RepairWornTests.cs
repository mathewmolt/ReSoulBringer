// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Linq;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-042 (docs/new-features.md): a smith repairs what the hero wears and wields, not only the backpack.
    public class RepairWornTests
    {
        const int Body = 5;

        static ItemDef Def(string name, int value, uint smiths)
        {
            ItemDef d = new ItemDef();
            d.Name = name;
            d.Value = value;
            d.MaxCondition = 100;
            d.MaxStack = 1;
            d.Armour = 20;
            d.UseFlags[3] = smiths;
            return d;
        }

        static Item Damaged(ItemDef d, int condition)
        {
            Item it = Item.Create(d, "", 1);
            it.Condition = condition;
            return it;
        }

        static ShopScreen Smith(string shop, Inventory inv)
        {
            return new ShopScreen(ShopTable.Defaults().Find(shop), inv, null, "SMITH", 4);
        }

        static uint Mask(string shop) { return (uint)ShopTable.Mask(shop); }

        [Theory]
        [InlineData("HAMM_SHOP")]
        [InlineData("POWD_SHOP")]
        [InlineData("CRUC_SHOP")]
        public void WornArmourIsListedFirstAndRepairedInPlace(string shop)
        {
            Inventory inv = new Inventory();
            inv.Gold = 1000;
            ItemDef plate = Def("plate", 200, Mask(shop));
            Item worn = Damaged(plate, 40), packed = Damaged(plate, 60);
            inv.Equip[Body] = worn;
            inv.Equip[Body + 1] = Item.Create(plate, "", 1);   // whole: not listed
            inv.Backpack[0] = packed;
            ShopScreen sc = Smith(shop, inv);
            Assert.Equal(new[] { worn, packed }, sc.List);
            int price = sc.Price(worn);
            sc.Act(worn);
            Assert.Equal(100, worn.Condition);
            Assert.Equal(1000 - price, inv.Gold);
            Assert.Same(worn, inv.Equip[Body]);
            sc.Rebuild();
            Assert.Equal(new[] { packed }, sc.List);
        }

        [Fact]
        public void WithoutTheGoldItStaysDamaged()
        {
            Inventory inv = new Inventory();
            Item worn = Damaged(Def("plate", 200, Mask("HAMM_SHOP")), 40);
            inv.Equip[Body] = worn;
            Smith("HAMM_SHOP", inv).Act(worn);
            Assert.Equal(40, worn.Condition);
        }

        [Fact]
        public void ASmithStillRefusesWhatHeDoesNotRepair()
        {
            Inventory inv = new Inventory();
            inv.Equip[Body] = Damaged(Def("robe", 200, 0), 40);
            Assert.Empty(Smith("HAMM_SHOP", inv).List);
        }

        [Fact]
        public void WithTheSwitchOffOnlyTheBackpackIsListed()
        {
            Inventory inv = new Inventory();
            inv.OriginalRepairList = true;
            ItemDef plate = Def("plate", 200, Mask("HAMM_SHOP"));
            inv.Equip[Body] = Damaged(plate, 40);
            inv.Backpack[0] = Damaged(plate, 60);
            Assert.Equal(new[] { inv.Backpack[0] }, Smith("HAMM_SHOP", inv).List);
        }

        // Selling is as before: nothing worn can be sold by a slip of the hand.
        [Fact]
        public void WornThingsAreNotForSale()
        {
            Inventory inv = new Inventory();
            inv.Equip[Body] = Damaged(Def("plate", 200, Mask("HAMM_SHOP")), 40);
            ShopScreen sc = new ShopScreen(ShopTable.Defaults().Find("HAMM_SHOP"), inv, null, "SMITH", 9);
            Assert.DoesNotContain(inv.Equip[Body], sc.List);
        }
    }
}
