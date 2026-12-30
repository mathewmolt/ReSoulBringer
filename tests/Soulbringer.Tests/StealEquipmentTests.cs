// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // StealAllPlayersEquipmentAndPlaceAt (lilith SETUP, inv_scatter_player_items_in_rect_by_name 0x5815a4): the Ice Queen
    // takes the hero's whole backpack and all equipment and leaves them on the ground of pEQUIP; the Messenger (mess3)
    // is deleted just before and is not among them; the purse stays.
    public class StealEquipmentTests
    {
        static Item Wear(PlaySession s, string name)
        {
            Item it = Item.Create(s.Items.Find(name), "worn", 1);
            int slot = Inventory.EquipSlotFor(it.Def.BodySlot, -1, s.World.Player.Equip);
            Assert.True(slot >= 0, name + " has no equipment slot");
            s.World.Player.Equip[slot] = it;
            return it;
        }

        static Item Carry(PlaySession s, string name)
        {
            Item it = Item.Create(s.Items.Find(name), "carried", 1);
            Assert.True(s.World.Player.Give(it));
            return it;
        }

        // Every item lies within the rect widened by the drop jitter (-128..+127 per axis), on this level.
        static void AssertOnGroundIn(PlaySession s, PointRecord rect, Item it)
        {
            Assert.Contains(it, s.World.MapItems);
            Assert.Equal(s.Level.Directory, it.Level);
            Assert.InRange(it.X, rect.X - 128, rect.X + rect.W + 127);
            Assert.InRange(it.Y, rect.Y - 128, rect.Y + rect.H + 127);
        }

        static void AssertStripped(Inventory inv)
        {
            for (int i = 0; i < inv.Backpack.Length; i++)
                Assert.Null(inv.Backpack[i]);
            for (int i = 0; i < inv.Equip.Length; i++)
                Assert.Null(inv.Equip[i]);
            Assert.Null(inv.Held);
        }

        [GameDataFact]
        public void LilithSetupStripsTheHeroAndScattersEverythingOverPEquip()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "lilith"), LevelObjects.Load(fs, "lilith", null));
            PointRecord rect = s.FindPoint("pEQUIP");
            Assert.NotNull(rect);
            Assert.Equal(8533, rect.X);   // spos.dat: the numbers line comes before the name
            Assert.Equal(19715, rect.Y);
            Inventory inv = s.World.Player;
            Item messenger = Carry(s, "mess3");
            Item staff = Carry(s, "lore_staff");   // a quest item goes like any other
            Item sack = Item.Create(s.Items.Find("sack"), "bag", 1);
            Item inSack = Item.Create(s.Items.Find("apple"), "in-sack", 1);
            Assert.True(Inventory.AddInto(sack, inSack));
            Assert.True(inv.Give(sack));
            Item body = Wear(s, "ar_ltr_bd_jkn");
            Item hands = Wear(s, "ar_plt_hd_merc");
            Item ring = Wear(s, "ring_str");
            inv.Held = messenger;
            s.Combat.Hero.Weapon = messenger;
            int gold = inv.Gold;
            List<Item> expected = new List<Item>();
            foreach (Item it in inv.Backpack)
                if (it != null && it != messenger) expected.Add(it);
            foreach (Item it in inv.Equip)
                if (it != null) expected.Add(it);
            Assert.True(expected.Count >= 8);
            int mapBefore = s.World.MapItems.Count;

            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            PersonControlTests.Settle(s, scripts);
            PersonControlTests.Play(s, scripts, 2);

            AssertStripped(inv);
            Assert.Equal(gold, inv.Gold);
            Assert.False(inv.Has("mess3"));
            Assert.DoesNotContain(messenger, s.World.MapItems);   // deleted before the theft
            Assert.Null(s.Combat.Hero.Weapon);                      // the drawn Messenger left the hand
            // Nothing else lies at pEQUIP (SkeleDeath's ICE_SKEL_00 drops its mace by the arrival point, far away).
            for (int i = mapBefore; i < s.World.MapItems.Count; i++)
            {
                Item m = s.World.MapItems[i];
                if (!expected.Contains(m))
                    Assert.False(Math.Abs(m.X - rect.X) < 1000 && Math.Abs(m.Y - rect.Y) < 1000, m.Def.Name + " at pEQUIP");
            }
            foreach (Item it in expected)
                AssertOnGroundIn(s, rect, it);
            Assert.Same(inSack, sack.Contents[0]);   // a bag goes down whole
            Assert.Contains(staff, s.LevelItems());

            // Picking a piece up puts it in the backpack; the hero can put it on again.
            s.Messages.Clear();
            ItemActions.PickUp(s, body, false);
            Assert.DoesNotContain(body, s.World.MapItems);
            Assert.True(inv.Contains(body));
            Assert.StartsWith("Gained object: ", s.Messages.Entries[0].Text);
            int from = Array.IndexOf(inv.Backpack, body);
            int slot = Inventory.EquipSlotFor(body.Def.BodySlot, -1, inv.Equip);
            inv.EquipFromBackpack(from, slot);
            Assert.Same(body, inv.Equip[slot]);
            ItemActions.PickUp(s, sack, false);
            Assert.True(inv.Contains(sack));
            Assert.Equal(1, inv.Count("apple"));
            Assert.Contains(hands, s.World.MapItems);
            Assert.Contains(ring, s.World.MapItems);
        }

        // The stolen items are ordinary world items: written to the original save as map entities on their cells and
        // read back at the same places, the hero's slots empty. (eriv, the first-day autosave: the command is
        // level-independent; lilith has no original save to write into.)
        [GameDataFact]
        public void StolenItemsLieOnTheGroundAfterSaveAndReload()
        {
            string dir = Path.Combine(SampleSaves.Dir(), "firstday", "save", "save-1");
            if (!Directory.Exists(dir))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(files, s.Items, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null), s.PendingPoint);
            Wear(s, "ar_ltr_bd_jkn");
            Item sack = Item.Create(s.Items.Find("sack"), "bag", 1);
            Assert.True(Inventory.AddInto(sack, Item.Create(s.Items.Find("apple"), "in-sack", 1)));
            Assert.True(w.Player.Give(sack));
            List<Item> expected = new List<Item>();
            foreach (Item it in w.Player.Backpack)
                if (it != null) expected.Add(it);
            foreach (Item it in w.Player.Equip)
                if (it != null) expected.Add(it);
            Assert.True(expected.Count >= 3);
            int gold = w.Player.Gold;
            int mapBefore = w.MapItems.Count;
            PointRecord rect = s.Level.Points[0];

            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Engine.Commands.Commands["StealAllPlayersEquipmentAndPlaceAt"][0].Handler(
                new string[] { "StealAllPlayersEquipmentAndPlaceAt", rect.Name });
            AssertStripped(w.Player);
            foreach (Item it in expected)
                AssertOnGroundIn(s, rect, it);

            OriginalSave.Apply(w, files, null);
            SaveGameFiles back = SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai);
            WorldState r = WorldState.NewGame(fs);
            OriginalSave.Load(back, s.Items, r);
            AssertStripped(r.Player);
            Assert.Equal(gold, r.Player.Gold);
            Assert.Equal(mapBefore + expected.Count, r.MapItems.Count);
            foreach (Item it in expected)
            {
                Assert.Contains(r.MapItems, m => m.Def.Name == it.Def.Name && m.X == it.X && m.Y == it.Y &&
                    m.Quantity == it.Quantity && m.Level == "eriv");
            }
            Item sackBack = r.MapItems.Find(m => m.Def.Name == "sack");
            Assert.NotNull(sackBack);
            int apples = 0;
            foreach (Item c in sackBack.Contents)
                if (c != null && c.Def.Name == "apple") apples++;
            Assert.Equal(1, apples);
        }
    }
}
