// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // Dragging a worn piece off the figure into the backpack grid unequips it (inv_screen_handle_item_drop
    // 0x62d638: drag start on an equipment widget, release on an empty cell = placed there; on an occupied cell the
    // item joins the shown container, and with no room it stays where it was). docs/mechanics/inventory.md 6.
    public class UnequipDragTests
    {
        // Equipment slot -> template body type (+0x53), the inverse of Inventory.EquipSlotFor.
        static readonly int[] BodyOfSlot = { 7, 6, 0, 8, 2, 9, 10, 4, 5, 1, 1 };

        static Item Piece(int slot)
        {
            ItemDef d = new ItemDef { Name = "piece" + slot, BodySlot = BodyOfSlot[slot], MaxCondition = 100, Image2D = "x" };
            return Item.Create(d, "p" + slot, 1);
        }

        static UiInput At(float x, float y, bool click, bool down)
        {
            return new UiInput { PointerX = x, PointerY = y, Click = click, PointerDown = down };
        }

        static void Drag(InventoryScreen s, float fx, float fy, UiRect to)
        {
            float tx = (to.X0 + to.X1) * 0.5f, ty = (to.Y0 + to.Y1) * 0.5f;
            s.Handle(At(fx, fy, true, true));
            s.Handle(At(tx, ty, false, true));
            s.Handle(At(tx, ty, false, false));
        }

        // The centre of the slot's first original hit region (cmd order, InventoryScreen.EquipRects).
        static void Centre(int slot, out float x, out float y)
        {
            UiRect r = InventoryScreen.SlotRect(slot).Value;
            x = (r.X0 + r.X1) * 0.5f;
            y = (r.Y0 + r.Y1) * 0.5f;
        }

        [Theory]
        [InlineData(0)] [InlineData(1)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
        [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)] [InlineData(10)]
        public void WornPieceDragsIntoEmptyCell(int slot)
        {
            Inventory inv = new Inventory();
            Item it = Piece(slot);
            inv.Equip[slot] = it;
            InventoryScreen s = new InventoryScreen(inv, null);
            float x, y;
            Centre(slot, out x, out y);
            Drag(s, x, y, InventoryScreen.Cell(4));
            Assert.Null(inv.Equip[slot]);
            Assert.Same(it, inv.Backpack[4]);
            Assert.Null(s.Dragging);
        }

        // Every body piece worn at once: each, picked up where the figure shows it on top, comes off in turn.
        [Fact]
        public void FullyDressedFigureUndresses()
        {
            Inventory inv = new Inventory();
            for (int slot = 0; slot < 11; slot++)
                if (slot != 2)
                    inv.Equip[slot] = Piece(slot);
            InventoryScreen s = new InventoryScreen(inv, null);
            for (int n = 0; n < 10; n++)
            {
                int slot = -1;
                float x = 0, y = 0;
                for (int k = 0; k < 11 && slot < 0; k++)
                {
                    if (inv.Equip[k] == null)
                        continue;
                    Centre(k, out x, out y);
                    int hit = s.HitAt(x, y) - 100;
                    if (hit == k)
                        slot = k;
                }
                Assert.True(slot >= 0, "some worn piece is reachable");
                Item it = inv.Equip[slot];
                Drag(s, x, y, InventoryScreen.Cell(n));
                Assert.Null(inv.Equip[slot]);
                Assert.Same(it, inv.Backpack[n]);
            }
        }

        // A full backpack: dropped on an occupied cell the piece finds no room and stays worn.
        [Fact]
        public void FullBackpackKeepsPieceWorn()
        {
            Inventory inv = new Inventory();
            for (int i = 0; i < Inventory.BackpackSlots; i++)
                inv.Backpack[i] = Item.Create(new ItemDef { Name = "junk" + i }, "j" + i, 1);
            Item chest = Piece(3);
            inv.Equip[3] = chest;
            InventoryScreen s = new InventoryScreen(inv, null);
            float x, y;
            Centre(3, out x, out y);
            Drag(s, x, y, InventoryScreen.Cell(0));
            Assert.Same(chest, inv.Equip[3]);
            Assert.Equal(Inventory.BackpackSlots, inv.UsedSlots());
            Assert.Null(s.Dragging);
        }

        // With room elsewhere, a drop on an occupied cell puts the piece in the first free one.
        [Fact]
        public void OccupiedCellSendsPieceToFreeCell()
        {
            Inventory inv = new Inventory();
            inv.Backpack[0] = Item.Create(new ItemDef { Name = "junk" }, "j", 1);
            Item helm = Piece(1);
            inv.Equip[1] = helm;
            InventoryScreen s = new InventoryScreen(inv, null);
            float x, y;
            Centre(1, out x, out y);
            Drag(s, x, y, InventoryScreen.Cell(0));
            Assert.Null(inv.Equip[1]);
            Assert.Same(helm, inv.Backpack[1]);
        }
    }
}
