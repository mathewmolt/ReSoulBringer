// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Ui;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // docs/mechanics/identify.md: which items start unidentified, their names, and who identifies what.
    public class IdentifyTests
    {
        readonly ITestOutputHelper output;

        public IdentifyTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [GameDataFact]
        public void NewItemsAreIdentifiedOnlyWithTheTemplateFlag()
        {
            ItemCatalog cat = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            Item apple = Item.Create(cat.Find("apple"), "", 1);
            Item potion = Item.Create(cat.Find("ptn_heal_l"), "", 1);
            Item scroll = Item.Create(cat.Find("mscroll_fireball"), "", 1);
            Assert.True(Item.IsIdentified(apple));
            Assert.False(Item.IsIdentified(potion));
            Assert.True(Item.IsIdentified(scroll));      // 0x100000: always shown identified
            string unknown = cat.DisplayName(potion);
            potion.Flags |= Item.FlagIdentified;
            string known = cat.DisplayName(potion);
            output.WriteLine("ptn_heal_l: " + unknown + " -> " + known);
            Assert.NotEqual(unknown, known);
        }

        // Items placed by nwobj.dat keep the state of their template (0x4c7a3c only sets place, height and quantity): the
        // war axe at constep is known at once, the potions are not.
        [GameDataFact]
        public void PlacedItemsKeepTheTemplatesIdentifiedState()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            WorldObjectList list = WorldObjectList.Load(fs);
            foreach (WorldObject o in list.Objects)
                o.Enabled = 1;
            HashSet<string> levels = new HashSet<string>();
            List<Item> placed = new List<Item>();
            foreach (WorldObject o in list.Objects)
                if (levels.Add(o.Def.Level.ToLowerInvariant()))
                    list.SpawnForLevel(o.Def.Level, cat, null, placed);
            int known = 0, unknown = 0;
            foreach (Item it in placed)
            {
                bool starts = (it.Def.Flags & Item.TemplateStartsIdentified) != 0;
                Assert.Equal(starts, (it.Flags & Item.FlagIdentified) != 0);
                if (starts) known++; else unknown++;
            }
            output.WriteLine("placed: " + known + " identified, " + unknown + " not");
            Assert.True(known > 0 && unknown > 0);
            Item axe = placed.Find(i => i.Label == "csaxe-broke");
            Assert.True(Item.IsIdentified(axe));
            Assert.Equal(360, axe.Condition);
        }

        // The same in the original's own saves: every nwobj.dat item still lying on its level.
        [GameDataFact]
        public void SampleSavesPlacedItemsKeepTheTemplatesIdentifiedState()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            WorldObjectList list = WorldObjectList.Load(fs);
            int known = 0, saves = 0;
            List<string> wrong = new List<string>();
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName)));
                saves++;
                foreach (MapEntityRecord e in m.Entities)
                {
                    ItemDef def = e.IsFree() ? null : cat.Defs.Get(e.Group, e.Record);
                    if (def == null || (def.Flags & Item.TemplateStartsIdentified) == 0)
                        continue;
                    WorldObject o = list.Find(def.Name, e.Label);
                    if (o == null || !string.Equals(o.Def.Level, e.Level, System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    if ((e.Flags & Item.FlagIdentified) != 0)
                        known++;
                    else
                        wrong.Add(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(d))) + " " + def.Name + " " + e.Label);
                }
            }
            output.WriteLine(saves + " saves, " + known + " identified, " + wrong.Count + " not: " + string.Join("; ", wrong.GetRange(0, System.Math.Min(12, wrong.Count))));
            Assert.Empty(wrong);
        }

        // A shop lists for identification the unidentified items whose obj.dat identify mask (+0x7c) has its bit:
        // one that identifies healing potions but not a ring of strength, paying 5 % of the value.
        [GameDataFact]
        public void ShopIdentifiesOnlyItsCategories()
        {
            ItemCatalog cat = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            ItemDef potion = cat.Find("ptn_heal_l");
            ItemDef ring = cat.Find("ring_str");
            ShopTable t = ShopTable.Defaults();
            string shop = null;
            foreach (string name in ShopTable.DefaultNames)
            {
                uint m = (uint)ShopTable.Mask(name);
                output.WriteLine(name + ": potion " + ((potion.UseFlags[2] & m) != 0) + ", ring " + ((ring.UseFlags[2] & m) != 0));
                if (shop == null && (potion.UseFlags[2] & m) != 0 && (ring.UseFlags[2] & m) == 0)
                    shop = name;
            }
            Assert.NotNull(shop);
            Inventory inv = new Inventory();
            inv.Gold = 100;
            Item p = Item.Create(potion, "", 1);
            Item r = Item.Create(ring, "", 1);
            Assert.False(Item.IsIdentified(r));
            inv.Give(p);
            inv.Give(r);
            ShopScreen sc = new ShopScreen(t.Find(shop), inv, cat, "X", 3);
            sc.SetMode(11);
            Assert.Equal(new List<Item> { p }, sc.List);
            int cost = ShopPrices.Identify(p);
            sc.Act(p);
            Assert.True(Item.IsIdentified(p));
            Assert.False(Item.IsIdentified(r));
            Assert.Equal(100 - cost, inv.Gold);
            sc.Rebuild();
            Assert.Empty(sc.List);
        }
    }
}
