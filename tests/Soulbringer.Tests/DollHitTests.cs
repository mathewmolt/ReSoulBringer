// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The inventory figure's equipment hit regions (ui_build_inventory_screen 0x660990 cmd 8..19,
    // ui_get_player_stat 0x6347a4, last command wins: hud_hover_stat_tooltip 0x631da0) and OB-007.
    public class DollHitTests
    {
        static readonly int[] BodyOfSlot = { 7, 6, 0, 8, 2, 9, 10, 4, 5, 1, 1 };

        static Item Piece(int slot)
        {
            ItemDef d = new ItemDef { Name = "piece" + slot, BodySlot = BodyOfSlot[slot], MaxCondition = 100, Image2D = "x" };
            return Item.Create(d, "p" + slot, 1);
        }

        static float Cx(UiRect r) { return (r.X0 + r.X1) * 0.5f; }
        static float Cy(UiRect r) { return (r.Y0 + r.Y1) * 0.5f; }

        // The centre of the slot's last region (the one the hit test reaches first).
        static UiRect LastRegion(int slot)
        {
            UiRect r = default(UiRect);
            for (int k = 0; k < InventoryScreen.EquipSlotOfRect.Length; k++)
                if (InventoryScreen.EquipSlotOfRect[k] == slot)
                    r = InventoryScreen.EquipRect(k);
            return r;
        }

        // A point that picks slot s on a fully dressed figure: the cloak and the arms are only reachable in the
        // margins of their regions the later (smaller) regions leave free.
        static void Pick(int s, out float x, out float y)
        {
            UiRect r = s == 0 ? UiRect.FromArt(100, 300, 101, 301) : s == 6 ? UiRect.FromArt(125, 150, 126, 151) : LastRegion(s);
            x = s == 0 || s == 6 ? r.X0 : Cx(r);
            y = s == 0 || s == 6 ? r.Y0 : Cy(r);
        }

        [Fact]
        public void RegionsAreTheOriginalsInCommandOrder()
        {
            Assert.Equal(new[] { 0, 1, 6, 3, 4, 5, 8, 8, 7, 7, 9, 10 }, InventoryScreen.EquipSlotOfRect);
            Assert.Null(InventoryScreen.SlotRect(2));
            Assert.Equal(UiRect.FromArt(90, 100, 245, 350).X0, InventoryScreen.EquipRect(0).X0);
        }

        // Fully dressed: every slot's centre picks that slot, fixes on and off; the cloak region only wins
        // outside the others (art 100, 300).
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DressedFigurePicksEachSlot(bool original)
        {
            Inventory inv = new Inventory();
            for (int s = 0; s < 11; s++)
                if (s != 2)
                    inv.Equip[s] = Piece(s);
            InventoryScreen scr = new InventoryScreen(inv, null) { OriginalDollHits = original };
            foreach (int s in new[] { 0, 1, 3, 4, 5, 6, 7, 8, 9, 10 })
            {
                float x, y;
                Pick(s, out x, out y);
                Assert.Equal(100 + s, scr.HitAt(x, y));
            }
            // gloves and chest beat the cloak's whole-figure region
            UiRect g = InventoryScreen.EquipRect(8);
            Assert.Equal(107, scr.HitAt(Cx(g), Cy(g)));
        }

        // Only a cloak worn: the original stops at the empty chest region on top; OB-007 picks the cloak.
        [Fact]
        public void OB007EmptyRegionsDoNotHideCloakUnlessFixesOff()
        {
            Inventory inv = new Inventory();
            inv.Equip[0] = Piece(0);
            UiRect chest = LastRegion(3);
            InventoryScreen fixedScr = new InventoryScreen(inv, null);
            InventoryScreen orig = new InventoryScreen(inv, null) { OriginalDollHits = true };
            Assert.Equal(100, fixedScr.HitAt(Cx(chest), Cy(chest)));
            Assert.Equal(103, orig.HitAt(Cx(chest), Cy(chest)));
            // nowhere on the figure: no region
            Assert.Equal(-1, orig.HitAt(UiRect.FromArt(10, 400, 11, 401).X0, UiRect.FromArt(10, 400, 11, 401).Y0));
        }

        static string SaveDir()
        {
            foreach (string name in new[] { "stemple-mortan", "latest" })
            {
                string d = Path.GetFullPath("../../../../../build/saves/" + name, AppContext.BaseDirectory);
                if (Directory.Exists(d))
                    return d;
            }
            return null;
        }

        // A saved game in stemple after Mortan: each worn piece is picked at its region's centre
        // (the cloak in its own margin) and drags off into the backpack.
        [GameDataFact]
        public void StempleSaveEquipmentPicksAndUnequips()
        {
            string dir = SaveDir();
            if (dir == null) return;   // local fixture, not in git
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog catalog = ItemCatalog.Load(fs);
            WorldState world = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), catalog, world);
            Inventory inv = world.Player;
            Array.Clear(inv.Backpack, 0, inv.Backpack.Length);   // room for every piece
            int worn = 0;
            for (int s = 0; s < 11; s++)
            {
                if (inv.Equip[s] == null)
                    continue;
                worn++;
                InventoryScreen scr = new InventoryScreen(inv, catalog);
                float x, y;
                Pick(s, out x, out y);
                Assert.Equal(100 + s, scr.HitAt(x, y));
                int free = Array.IndexOf(inv.Backpack, null);
                Assert.True(free >= 0);
                Item it = inv.Equip[s];
                UiRect to = InventoryScreen.Cell(free);
                scr.Handle(new UiInput { PointerX = x, PointerY = y, Click = true, PointerDown = true });
                scr.Handle(new UiInput { PointerX = Cx(to), PointerY = Cy(to), PointerDown = true });
                scr.Handle(new UiInput { PointerX = Cx(to), PointerY = Cy(to) });
                Assert.Null(inv.Equip[s]);
                Assert.Same(it, inv.Backpack[free]);
            }
            Assert.True(worn >= 3, "the save wears several pieces");
        }
    }
}
