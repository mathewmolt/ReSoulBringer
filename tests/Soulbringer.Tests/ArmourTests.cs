// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/inventory.md 4a: inv_player_recalc_equipment_armour and the shield disc number.
    public class ArmourTests
    {
        static Item Piece(string name, int type, int armour, int max, int cond)
        {
            ItemDef d = new ItemDef { Name = name, BodySlot = type, Armour = armour, MaxCondition = max };
            return new Item { Def = d, Condition = cond };
        }

        [Fact]
        public void NothingWornShowsSpeedRatingTimesFive()
        {
            Inventory inv = new Inventory();
            Assert.Equal(20, Armour.Compute(inv).Rating(9));   // table[9] = 4.5 -> 4
            Assert.Equal(4 * 5 + 0, Armour.Compute(inv).Rating(8));
            Assert.Equal(159 + 5 * 5, Armour.StatRating(74));  // linear past 69
        }

        [Fact]
        public void ConditionScalesHalfTheArmour()
        {
            Inventory inv = new Inventory();
            inv.Equip[3] = Piece("ar_ltr_bd", 8, 10, 100, 50);   // 5 + 0.5 * 5 = 7.5 -> 7 on +0x4c (counted twice)
            Armour a = Armour.Compute(inv);
            Assert.Equal(7, a.Part[1]);
            Assert.Equal(20 + 14, a.Rating(9));
            inv.Equip[3].Condition = 500;                          // ratio clamped to 1
            Assert.Equal(10, Armour.Compute(inv).Part[1]);
        }

        [Fact]
        public void FullSuitCoversAllPartsAndRingsAddSpeed()
        {
            Inventory inv = new Inventory();
            inv.Equip[0] = Piece("ar_full", 7, 4, 10, 10);
            inv.Equip[9] = Piece("ring_spd", 1, 0, 10, 10);
            Armour a = Armour.Compute(inv);
            Assert.Equal(new short[] { 4, 4, 4, 4 }, a.Part);
            Assert.Equal(5, a.AttrBonus[6]);
            Assert.Equal(7 * 5 + 4 + 4 + 4 + 8, a.Rating(9));   // speed 14 -> 7
        }
    }
}
