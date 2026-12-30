// SPDX-License-Identifier: GPL-3.0-or-later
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
    public class CasketPaperDollTests
    {
        internal static void AssertDoll(Inventory inventory, ItemCatalog catalog)
        {
            UiDrawList list = new UiDrawList();
            new InventoryScreen(inventory, catalog).Build(list, new UiFonts(), new UiText());
            foreach (UiDrawCmd command in list.Cmds)
                Assert.NotEqual("raw/jakecask", command.Image);
            foreach (int slot in PaperDoll.DrawOrder(inventory.Equip, null))
            {
                Assert.NotEqual("casket", inventory.Equip[slot].Def.Name);
                Assert.Contains(list.Cmds, c => c.Image == PaperDoll.Image(inventory.Equip[slot]));
            }
        }

        [Fact]
        public void RemovingItemClearsEquipmentAndHeldReference()
        {
            Inventory inventory = new Inventory();
            Item casket = Item.Create(new ItemDef { Name = "casket", Image2D = "JakeCask" }, "casket", 1);
            inventory.Equip[8] = casket;
            inventory.Equip[1] = Item.Create(new ItemDef { Name = "helm", Image2D = "helm", BodySlot = 6 }, "helm", 1);
            Item helm = inventory.Equip[1];
            inventory.Held = casket;
            Assert.Equal(1, inventory.Remove("casket", 0));
            Assert.Null(inventory.Equip[8]);
            Assert.Null(inventory.Held);
            Assert.Same(helm, inventory.Equip[1]);
            // DeleteObjectsInBackpackWithID does not remove legitimate worn armour.
            Assert.Equal(0, inventory.Remove("helm", 0));
            Assert.Same(helm, inventory.Equip[1]);
            AssertDoll(inventory, null);
        }

        [GameDataFact]
        public void DeletingCarriedCasketAlsoClearsScriptedHand()
        {
            Soulbringer.Scripting.ScriptWorld scripts;
            Soulbringer.Play.PlaySession play = PersonControlTests.Enter("jake", out scripts, "ce_JAKE");
            play.World.Player.Give(Item.Create(play.Items.Find("casket"), "casket", 1));
            scripts.Engine.Commands.Find("SetObjInLeftHand", 3).Handler(new string[] { "SetObjInLeftHand", "P", "casket" });
            Assert.NotNull(scripts.Hero.LeftHand);
            scripts.Engine.Commands.Find("DeleteObjectsInBackpackWithID", 3).Handler(
                new string[] { "DeleteObjectsInBackpackWithID", "P", "casket" });
            Assert.Null(scripts.Hero.LeftHand);
            Assert.False(play.World.Player.Has("casket"));
            AssertDoll(play.World.Player, play.Items);
        }

        [GameDataFact]
        public void SuppliedSaveHasNoCasketOnDollAndKeepsArmour()
        {
            string directory = Path.GetFullPath("build/saves/casket-doll");
            // This local reproduction save is deliberately not checked into the repository.
            if (!Directory.Exists(directory)) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog catalog = ItemCatalog.Load(fs);
            SaveGameFiles files = SaveGameFiles.ReadDirectory(directory);
            WorldState world = WorldState.NewGame(fs);
            OriginalSave.Load(files, catalog, world);
            Assert.Null(world.Player.Equip[8]);
            Assert.NotNull(world.Player.Equip[3]);
            Assert.NotNull(world.Player.Equip[5]);
            AssertDoll(world.Player, catalog);
            OriginalSave.Apply(world, files, null);
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), catalog, world);
            AssertDoll(world.Player, catalog);
            Assert.Null(world.Player.Equip[8]);
        }

        [SampleSaveFact("start/save/save2")]
        public void InvalidFeetReferenceIsNotRestoredAndRepairPersists()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog catalog = ItemCatalog.Load(fs);
            string sample = Path.Combine(SampleSaves.Dir(), "start", "save", "save2");
            SaveGameFiles files = SaveGameFiles.ReadDirectory(sample);
            WorldState world = WorldState.NewGame(fs);
            OriginalSave.Load(files, catalog, world);
            world.Player.Backpack[0] = Item.Create(catalog.Find("casket"), "casket", 1);
            OriginalSave.Apply(world, files, null);
            int index = -1;
            foreach (Item item in world.Player.Backpack)
                if (item != null && item.Def.Name == "casket") index = item.SaveIndex;
            Assert.True(index >= 0);
            // Reproduce save87: a misc casket record referenced by equipment's feet slot.
            files.Main.Player().SetEquip(8, index);
            SaveBytes.SetInt(files.Main.Player().Raw, 0x17c, index);
            OriginalSave.Load(files, catalog, world);
            Assert.Null(world.Player.Equip[8]);
            Assert.True(world.Player.Has("casket"));
            AssertDoll(world.Player, catalog);
            world.Player.Remove("casket", 0);
            OriginalSave.Apply(world, files, null);
            Assert.Equal(-1, files.Main.Player().Equip(8));
            Assert.Equal(-1, SaveBytes.GetInt(files.Main.Player().Raw, 0x17c));
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), catalog, world);
            Assert.False(world.Player.Has("casket"));
            AssertDoll(world.Player, catalog);
        }
    }
}
