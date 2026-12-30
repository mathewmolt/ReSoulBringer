// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class BagPickupTests
    {
        static Item New(ItemDef def)
        {
            return Item.Create(def, "sb-bagfill", 1);
        }

        static Inventory Full()
        {
            Inventory inv = new Inventory();
            ItemDef filler = new ItemDef { Name = "filler", MaxStack = 1 };
            for (int i = 0; i < inv.Backpack.Length; i++)
                inv.Backpack[i] = New(filler);
            return inv;
        }

        [Fact]
        public void FreeSlotsUseMainThenDepthFirstBagsInSlotOrder()
        {
            Inventory inv = Full();
            ItemDef bagDef = new ItemDef { Name = "bag", Flags = ItemDef.FlagContainer, ContainerSlots = 2 };
            Item first = New(bagDef), nested = New(bagDef), second = New(bagDef);
            inv.Backpack[3] = first;
            inv.Backpack[9] = second;
            Inventory.Pad(first);
            first.Contents[0] = nested;
            ItemDef thing = new ItemDef { Name = "thing" };
            inv.Backpack[24] = null;
            Item main = New(thing), direct = New(thing), deep = New(thing);
            Assert.True(inv.Give(main));
            Assert.Same(main, inv.Backpack[24]);
            Assert.True(inv.Give(direct));
            Assert.Same(direct, first.Contents[1]);
            Assert.True(inv.Give(deep));
            Assert.Same(deep, nested.Contents[0]);
            Assert.True(inv.Give(New(thing)));
            Item later = New(thing);
            Assert.True(inv.Give(later));
            Assert.Same(later, second.Contents[0]);
            Assert.True(inv.Give(New(thing)));
            Assert.False(inv.Give(New(thing)));
        }

        [Fact]
        public void StacksInBagsPrecedeEmptyMainSlotsAndIgnoreMaxStackCapacity()
        {
            Inventory inv = new Inventory();
            Item bag = New(new ItemDef { Name = "bag", Flags = ItemDef.FlagContainer, ContainerSlots = 1 });
            inv.Backpack[0] = bag;
            ItemDef stackDef = new ItemDef { Name = "stack", MaxStack = 2 };
            Item stack = New(stackDef);
            stack.Quantity = 2;
            bag.Contents.Add(stack);
            Item incoming = New(stackDef);
            incoming.Flags |= Item.FlagIdentified;
            Assert.True(inv.Give(incoming));
            Assert.Equal(3, stack.Quantity);
            Assert.True(Item.IsIdentified(stack));
            Assert.Null(inv.Backpack[1]);
            Item direct = New(stackDef);
            inv.Backpack[2] = direct;
            Assert.True(inv.Give(New(stackDef)));
            Assert.Equal(2, direct.Quantity);
            Assert.Equal(3, stack.Quantity);
        }

        [SampleSaveFact("firstday/save")]
        public void PickupBagsFullResponseWeightAndOriginalSaveRoundTrip()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.World.Player.Backpack = Full().Backpack;
            s.World.Player.Stats.Base[Soulbringer.Progress.HeroStats.Strength] = 30;
            // Use shipped templates for all serialized records.
            for (int i = 0; i < Inventory.BackpackSlots; i++)
                s.World.Player.Backpack[i] = New(s.Items.Find("knife"));
            Item bag = New(s.Items.Find("sack"));
            Assert.True(bag.Def.ContainerSlots > 0);
            s.World.Player.Backpack[4] = bag;
            Item herb = New(s.Items.Find("herb_heal"));
            herb.Level = "eriv";
            s.World.MapItems.Add(herb);
            s.Messages.Clear();
            ItemActions.PickUp(s, herb, false);
            Assert.Same(herb, bag.Contents[0]);
            Assert.DoesNotContain(herb, s.World.MapItems);
            Assert.StartsWith("Gained object: ", s.Messages.Entries[0].Text);
            Assert.Empty(s.Sounds);

            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sb-bagfill-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService saves = new SaveService
                {
                    SaveDir = dir,
                    FallbackDir = System.IO.Path.Combine(SampleSaves.Dir(), "firstday", "save")
                };
                string error;
                Assert.True(saves.Save(s, 0, "Bag pickup", out error), error);
                WorldState loaded = saves.Load(fs, s.Items, 0, out error);
                Assert.Null(error);
                Item restored = loaded.Player.Backpack[4].Contents[0];
                Assert.Equal(herb.Def.Name, restored.Def.Name);
                Assert.Equal(herb.Quantity, restored.Quantity);
                Assert.Equal(herb.Flags, restored.Flags);
                Assert.Equal(herb.Label, restored.Label);
                SaveGameFiles files = SaveGameFiles.ReadDirectory(System.IO.Path.Combine(dir, "save0"));
                byte[] main = files.Main.Write();
                OriginalSave.Apply(loaded, files, null);
                Assert.Equal(main, files.Main.Write());
            }
            finally
            {
                if (System.IO.Directory.Exists(dir))
                    System.IO.Directory.Delete(dir, true);
            }

            Inventory.Pad(bag);
            for (int i = 0; i < bag.Contents.Count; i++)
                bag.Contents[i] = New(s.Items.Find("knife"));
            Item rejected = New(s.Items.Find("herb_hex"));
            rejected.Level = "eriv";
            s.World.MapItems.Add(rejected);
            s.Messages.Clear();
            ItemActions.PickUp(s, rejected, false);
            Assert.Contains(rejected, s.World.MapItems);
            Assert.Equal("Backpack full!", s.Messages.Entries[0].Text);
            Assert.False(s.Messages.Entries[0].Green);
            Assert.Empty(s.Sounds);

            bag.Contents[0] = null;
            Item heavy = New(s.Items.Find("big_stone"));
            heavy.Quantity = 1000;
            heavy.Level = "eriv";
            s.World.MapItems.Add(heavy);
            // Leave less than one stone's weight, so partial pickup cannot succeed either.
            s.World.Player.Backpack[0].Quantity = ItemActions.CarryLimit(s.World.EffectiveStrength());
            s.Messages.Clear();
            ItemActions.PickUp(s, heavy, false);
            Assert.Contains(heavy, s.World.MapItems);
            Assert.Equal(1000, heavy.Quantity);
            Assert.Null(bag.Contents[0]);
            Assert.Equal("Too heavy", s.Messages.Entries[0].Text);
        }
    }
}
