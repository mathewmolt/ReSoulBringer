// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // What a person takes from its cinfo archetype when it is first spawned. was: obj_spawn_npc_from_info (0x613ff0)
    public class NpcSpawnDataTests
    {
        readonly ITestOutputHelper output;
        public NpcSpawnDataTests(ITestOutputHelper output) { this.output = output; }

        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            return PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
        }

        static Item CarriedItem(Fighter f, string template)
        {
            foreach (Item it in f.Carried)
            {
                if (string.Equals(it.Def.Name, template, StringComparison.OrdinalIgnoreCase))
                    return it;
            }
            return null;
        }

        // 0x613ff0 copies cinfo +0xa0 (strength) and +0xa8 (speed) into the GameObj for every archetype, not only the
        // spiders (13f980e gated it on cinfo type 2); 9 is only the GameObj default.
        [GameDataFact]
        public void EveryArchetypeTakesItsStrengthAndSpeed()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            string[] names = { "Mbrigand_Wuss", "Esoldier_SpearSoldier", "Rundead_zombieGrunt", "Hmines_Asmodeus", "Sspider_death" };
            int[] strength = { 10, 40, 10, 75, 10 };
            int[] speed = { 10, 30, 8, 25, 25 };
            for (int i = 0; i < names.Length; i++)
            {
                Fighter f = c.Spawn("STAT_" + i, c.FindProfile(names[i]), s.Hero.X + 2000, s.Hero.Y, 0);
                Assert.Equal(strength[i], f.Strength);
                Assert.Equal(speed[i], f.Speed);
                Assert.Equal(speed[i], f.Anim.SpeedStat);   // the clip rate: speed 10 -> 1.0, not 9's 0.925
            }
        }

        // Persons entering a level from a save (PlaySession.RestoreFighter) get the same attributes: the save's GameObj
        // kept the first spawn's copy.
        [LocalSaveFact("ravenscar-xp")]
        public void RestoredPersonsTakeTheirArchetypeStrengthAndSpeed()
        {
            string dir = Path.GetFullPath("../../../../../build/saves/ravenscar-xp", AppContext.BaseDirectory);
            Assert.True(Directory.Exists(dir), "Provide the build/saves/ravenscar-xp fixture");
            SaveGameFiles save = SaveGameFiles.ReadDirectory(dir);
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            WorldState w = WorldState.NewGame(GameFileSystem.FromEnvironment());
            OriginalSave.Load(save, s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterPendingLevel(GameFileSystem.FromEnvironment());
            int restored = 0, humanoid = 0;
            foreach (Fighter f in s.Combat.Npcs)
            {
                if (f.Profile == null)
                    continue;
                output.WriteLine(f.Name + " " + f.Profile.Name + " str " + f.Strength + " spd " + f.Speed + " saved " + (f.SavedControl != null));
                Assert.Equal(f.Profile.Skills[0], f.Strength);
                Assert.Equal(f.Profile.Skills[2], f.Speed);
                Assert.Equal(f.Speed, f.Anim.SpeedStat);
                restored++;
                if (f.Profile.Ints[0] != 2)
                    humanoid++;
            }
            Assert.True(restored > 0);
            Assert.True(humanoid > 0);
        }

        // cinfo +0x70 is read; kit entries keep their record slot, so a "#" first list is still slot 0.
        [GameDataFact]
        public void ProfilesKeepTheKitPercentAndListSlots()
        {
            PlaySession s = StartEriv();
            CharacterProfile assassin = s.Combat.FindProfile("Sassassin_Man");
            Assert.Equal(70, assassin.KitPercent);
            Assert.Equal("rapier", assassin.Items[0].Name);
            Assert.Equal(0, assassin.Items[0].Slot);
            Assert.Equal(7, assassin.Items[assassin.Items.Count - 1].Slot);   // guild_ring: the third of +0x8c..
            CharacterProfile miner = s.Combat.FindProfile("Mbrigand_miner");
            Assert.Equal(10, miner.KitPercent);
            Assert.Equal("gold", miner.Items[0].Name);
            Assert.Equal(1, miner.Items[0].Slot);   // slot 0 is "#"
            Assert.Equal(100, s.Combat.FindProfile("Mbrigand_Wuss").KitPercent);
            Assert.Equal(95, s.Combat.FindProfile("Hmines_Asmodeus").KitPercent);
            Assert.Equal(0, s.Combat.FindProfile("Erev_Lilith").KitPercent);
        }

        // The slot-0 item's condition is scaled by +0x70 percent * 0.01 (0x369e218), truncated.
        [GameDataFact]
        public void FirstKitItemConditionIsScaledByTheKitPercent()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            string[] profiles = { "Sassassin_Man", "Sassassin_Lady", "Sassassin_drunk", "Hmines_Asmodeus", "Sbloodkin_monster",
                "Mbrigand_Hunter", "Mbrigand_Leader", "Bundead_zombie_bow", "Mcitizen_Will" };
            string[] items = { "rapier", "rapier", "rapier", "ar_plt_bd_dmnd", "club", "bow", "ar_ltr_bd_cure", "bow", "club" };
            int[] max = { 3200, 3200, 3200, 20000, 11000, 2800, 4800, 2800, 11000 };
            int[] want = { 2240, 2240, 2240, 19000, 8800, 1120, 1920, 560, 11000 };   // 70, 70, 70, 95, 80, 40, 40, 20, 100 %
            for (int i = 0; i < profiles.Length; i++)
            {
                Fighter f = c.Spawn("KIT_" + i, c.FindProfile(profiles[i]), s.Hero.X + 2000, s.Hero.Y, 0);
                Item it = CarriedItem(f, items[i]);
                Assert.NotNull(it);
                Assert.Equal(max[i], it.Def.MaxCondition);
                Assert.Equal(want[i], it.Condition);
            }
            // Only slot 0 is scaled: the hunter's arrows and jerkin keep their condition.
            Fighter hunter = c.Find("KIT_5");
            foreach (Item it in hunter.Carried)
            {
                if (!string.Equals(it.Def.Name, "bow", StringComparison.OrdinalIgnoreCase))
                    Assert.Equal(it.Def.MaxCondition, it.Condition);
            }
            // The miners' 10 % has no first list to scale (slot 0 "#"): their gold and boots stay whole.
            Fighter miner = c.Spawn("KIT_MINER", c.FindProfile("Mbrigand_miner"), s.Hero.X + 2000, s.Hero.Y, 0);
            foreach (Item it in miner.Carried)
                Assert.Equal(it.Def.MaxCondition, it.Condition);
        }

        // The original's FILD * double, stored as a double, then truncated: 29 % of 100 is 28 (0.29 * 100 =
        // 28.999999999999996), not the integer 29.
        [Fact]
        public void ConditionScalingFollowsTheDoubleArithmetic()
        {
            Assert.Equal(28, CombatSystem.ScaleCondition(100, 29));
            Assert.Equal(2240, CombatSystem.ScaleCondition(3200, 70));
            Assert.Equal(0, CombatSystem.ScaleCondition(5000, 0));
            Assert.Equal(330, CombatSystem.ScaleCondition(1100, 30));
        }

        // The shipped held-weapon percents (+0x68) give the same conditions through the shared double arithmetic as
        // the integer formula used before: no held weapon changes.
        [GameDataFact]
        public void HeldConditionsAreUnchangedByTheDoubleArithmetic()
        {
            PlaySession s = StartEriv();
            int checkedCount = 0;
            foreach (CharacterProfile p in s.Combat.Profiles)
            {
                if (p.HeldItem == null)
                    continue;
                ItemDef d = s.Items.Find(p.HeldItem);
                if (d == null || p.HeldChance == 100)
                    continue;
                Assert.Equal(d.MaxCondition * p.HeldChance / 100, CombatSystem.ScaleCondition(d.MaxCondition, p.HeldChance));
                checkedCount++;
            }
            Assert.True(checkedCount > 50);
        }

        // The original's kit roll for one profile, straight from 0x613ff0 (no container at +0x88 in the shipped
        // cinfo): per list slot, per unit a rarity roll only when the template has one, the gold roll below 40 units,
        // slot 0 always whole, then slot 0's condition scaled by +0x70.
        static List<Item> ReferenceKit(PlaySession s, CharacterProfile p, string person, CrtRandom rng)
        {
            List<Item> kit = new List<Item>();
            foreach (CharacterItem ci in p.Items)
            {
                ItemDef d = s.Items.Find(ci.Name);
                int n = 0;
                for (int u = 0; u < ci.Count && d != null; u++)
                {
                    if (d.IntE4 == 0)
                        n++;
                    else if ((int)((long)rng.Next() * 10 / 32768) + 1 <= d.IntE4)
                        n++;
                }
                if (string.Equals(ci.Name, "gold", StringComparison.OrdinalIgnoreCase) && n < 40)
                {
                    int r = (int)((long)rng.Next() * 5 / 32768);
                    if (r == 0) n *= 4;
                    else if (r != 1) n = 0;
                }
                if (ci.Slot == 0)
                    n = ci.Count;
                if (n == 0 || d == null)
                    continue;
                Item it = Item.Create(d, person, n);
                if (ci.Slot == 0 && p.KitPercent != 100)
                    it.Condition = (int)(ushort)(int)((ushort)it.Condition * (p.KitPercent * 0.01));
                kit.Add(it);
            }
            return kit;
        }

        // Every archetype's kit, over several rand() seeds, as the original rolls it: the same items, counts and
        // conditions, and the same number of rand() draws.
        [GameDataFact]
        public void KitRollsMatchTheOriginalForEveryArchetype()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            bool partialGold = false;
            for (uint seed = 1; seed <= 12; seed++)
            {
                foreach (CharacterProfile p in c.Profiles)
                {
                    if (p.Name == "P")
                        continue;
                    CrtRandom reference = new CrtRandom(seed * 7919);
                    List<Item> want = ReferenceKit(s, p, "ROLL", reference);
                    s.Rand = new CrtRandom(seed * 7919);
                    Fighter f = c.Spawn("ROLL", p, s.Hero.X + 2000, s.Hero.Y, 0);
                    Assert.Equal(want.Count, f.Carried.Count);
                    for (int i = 0; i < want.Count; i++)
                    {
                        Assert.Equal(want[i].Def.Name, f.Carried[i].Def.Name);
                        Assert.Equal(want[i].Quantity, f.Carried[i].Quantity);
                        Assert.Equal(want[i].Condition, f.Carried[i].Condition);
                    }
                    Assert.Equal(reference.Next(), s.Rand.Next());   // the same number of draws
                    if (p.Name == "Mbrigand_Wuss")
                    {
                        Item gold = CarriedItem(f, "gold");
                        if (gold != null && gold.Quantity != 4 && gold.Quantity != 16)
                            partialGold = true;   // a gold unit lost its rarity roll: the "#" slot 0 guarantees nothing
                    }
                }
            }
            Assert.True(partialGold);
        }

        // The brigand wuss's first list is "#": its gold (slot 1) is rolled like any other list, and Skorn's acrimon
        // (slot 0, no rarity) draws no rand() at all.
        [GameDataFact]
        public void SlotZeroIsTheRecordSlotNotTheFirstListed()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            s.Rand = new CrtRandom(5);
            c.Spawn("SKORN_T", c.FindProfile("Erev_Skorn"), s.Hero.X + 2000, s.Hero.Y, 0);
            Assert.Equal(new CrtRandom(5).Next(), s.Rand.Next());
            Fighter skorn = c.Find("SKORN_T");
            Assert.NotNull(CarriedItem(skorn, "acrimon"));
        }
    }
}
