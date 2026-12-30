// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // AwardObjToContainerInBackpack template label count person container-template container-label: a new item merged
    // into / added to a container in the person's backpack. was: script_handler_world_fx_sound_commands (0x5beb90) ->
    // inv_person_add_new_item_to_container (0x539d0c). emoors.s stage 8 puts three diingot into each brigand trade
    // squad grunt's "trade-sack"; demo.s fills the hero's "freebag".
    public class ContainerAwardTests
    {
        static PlaySession Session(out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);
            return s;
        }

        static Item Sack(System.Collections.Generic.IList<Item> slots, string label)
        {
            foreach (Item it in slots)
                if (it != null && it.Def.Name == "sack" && it.Label == label)
                    return it;
            return null;
        }

        static int Units(Item container, string template, out Item first)
        {
            first = null;
            int n = 0;
            foreach (Item it in container.Contents)
            {
                if (it == null || it.Def.Name != template)
                    continue;
                if (first == null)
                    first = it;
                n += it.Quantity;
            }
            return n;
        }

        [GameDataFact]
        public void EmoorsTradeSquadGruntGetsThreeIngotsInItsSack()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Fighter grunt = s.Combat.Spawn("A_SQUAD_GRUNT_1", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 800, s.Hero.Y, 0);
            scripts.Engine.ExecuteNow("AwardOb A_SQUAD_GRUNT_1 sack \"trade-sack\"");          // emoors.s:219
            Item sack = Sack(grunt.Carried, "trade-sack");
            Assert.NotNull(sack);
            Assert.Equal(0, s.World.Player.Count("diingot"));

            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack diingot myingots 3 A_SQUAD_GRUNT_1 sack trade-sack");   // emoors.s:1064
            Item ingot;
            Assert.Equal(3, Units(sack, "diingot", out ingot));
            Assert.Equal("myingots", ingot.Label);
            Assert.Equal(ingot.Def.MaxCondition, ingot.Condition);   // map_entity_create_from_template(.., 100)
            Assert.Equal(0, s.World.Player.Count("diingot"));         // the hero gets nothing

            // the sack (with the ingots) drops when the grunt dies
            s.Combat.Damage(grunt, grunt.Hp + 100, null);
            Assert.True(grunt.Dead);
            Item dropped = s.World.MapItems.Find(it => it.Def.Name == "sack" && it.Label == "trade-sack");
            Assert.NotNull(dropped);
            Assert.Equal(3, Units(dropped, "diingot", out ingot));
        }

        [GameDataFact]
        public void HeroFreebagStacksAndBothWordCountsWork()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            scripts.Engine.ExecuteNow("AwardOb P sack \"freebag\"");
            Item bag = Sack(s.World.Player.Backpack, "freebag");
            Assert.NotNull(bag);
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack ptn_mana_m \"freebie\" 4 P sack \"freebag\"");   // demo.s:1809
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack ptn_mana_m \"freebie\" 4 P sack \"freebag\"");
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack ptn_heal_l \"freebie\" P sack \"freebag\"");      // 6 words: one
            Item mana, heal;
            Assert.Equal(8, Units(bag, "ptn_mana_m", out mana));
            Assert.Equal(8, mana.Quantity);                      // merged into one stack (inv_try_merge_or_add_item)
            Assert.Equal(1, Units(bag, "ptn_heal_l", out heal));
            Assert.Equal(8, s.World.Player.Count("ptn_mana_m"));  // POS- / Count look inside the bag
        }

        [GameDataFact]
        public void TopLevelNeedsTheLabelNestedContainersMatchByTemplateOnly()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Item outer = Item.Create(s.Items.Find("sack"), "other", 1);
            s.World.Player.Backpack[3] = outer;
            // top level: a sack with another label is not the container; nothing else holds a sack yet
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack diingot myingots 3 P sack trade-sack");
            Assert.Equal(0, s.World.Player.Count("diingot"));

            // inside a container slot the first sack is taken whatever its label (0x53a69c's second pass)
            Item inner = Item.Create(s.Items.Find("sack"), "whatever", 1);
            Assert.True(Inventory.AddInto(outer, inner));
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack diingot myingots 3 P sack trade-sack");
            Item ingot;
            Assert.Equal(3, Units(inner, "diingot", out ingot));
            Assert.Equal(0, Units(outer, "diingot", out ingot));

            // unknown person or template: nothing
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack diingot myingots 3 NOBODY sack trade-sack");
            scripts.Engine.ExecuteNow("AwardObjToContainerInBackpack no_such_item x 3 P sack whatever");
            Assert.Equal(3, s.World.Player.Count("diingot"));
        }

        [GameDataFact]
        public void TheCommandIsBoundAndNoLongerDeferred()
        {
            Assert.False(ScriptCoverage.Deferred.ContainsKey("AwardObjToContainerInBackpack"));
            ScriptWorld scripts;
            Session(out scripts);
            Assert.NotNull(scripts.Engine.Commands.Find("AwardObjToContainerInBackpack", 7));
            Assert.NotNull(scripts.Engine.Commands.Find("AwardObjToContainerInBackpack", 6));
        }

        // A sack a file person already had: the ingots put into it later are written into the record's sack (the same
        // container record, a new child record) and come back from the files.
        [GameDataFact]
        public void IngotsPutIntoASackFromTheFilesSurviveSaveAndLoad()
        {
            string lib = NpcCarriedItemTestsLib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-container-award-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = lib;
            try
            {
                ScriptWorld scripts;
                PlaySession s = LoadFaith(fs, svc, -1, out scripts);
                Assert.NotNull(s.Combat.Find("ER_BRIG_2"));
                scripts.Engine.ExecuteNow("AwardOb ER_BRIG_2 sack \"trade-sack\"");
                string err;
                Assert.True(svc.Save(s, 1, "sack", out err), err);

                ScriptWorld scripts2;
                PlaySession s2 = LoadFaith(fs, svc, 1, out scripts2);
                Fighter brig = s2.Combat.Find("ER_BRIG_2");
                Item sack = Sack(brig.Carried, "trade-sack");
                Assert.NotNull(sack);
                Assert.True(sack.SaveIndex >= 0);
                scripts2.Engine.ExecuteNow("AwardObjToContainerInBackpack diingot myingots 3 ER_BRIG_2 sack trade-sack");
                Assert.True(svc.Save(s2, 2, "ingots", out err), err);

                SaveGameFiles back = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save2"));
                MapEntityRecord rec = back.Main.Entities[sack.SaveIndex];
                Assert.Equal("trade-sack", rec.Label);
                int ingots = 0;
                for (int i = 0; i < rec.ChildCount; i++)
                {
                    int c = rec.Child(i);
                    if (c < 0)
                        continue;
                    MapEntityRecord e = back.Main.Entities[c];
                    Assert.False(e.IsFree());
                    if (e.Label == "myingots")
                        ingots += e.Quantity;
                }
                Assert.Equal(3, ingots);

                ScriptWorld scripts3;
                PlaySession s3 = LoadFaith(fs, svc, 2, out scripts3);
                Item again = Sack(s3.Combat.Find("ER_BRIG_2").Carried, "trade-sack");
                Item ingot;
                Assert.Equal(3, Units(again, "diingot", out ingot));
            }
            finally
            {
                if (Directory.Exists(svc.SaveDir))
                    Directory.Delete(svc.SaveDir, true);
            }
        }

        static string NpcCarriedItemTestsLib(string name)
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, name);
            return Directory.Exists(d) ? d : null;
        }

        static PlaySession LoadFaith(GameFileSystem fs, SaveService svc, int slot, out ScriptWorld scripts)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
            scripts = new ScriptWorld(s);
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.Null(err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            QuestTests.Run(s, scripts, 30);
            return s;
        }
    }
}
