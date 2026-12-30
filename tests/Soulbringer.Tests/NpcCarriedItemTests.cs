// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // An item a script gives a person (AwardOb person template label: game_obj_checked_template_action 0x53b3dc ->
    // inv_give_item_to_person) lives in the person's backpack (GameObj +0x100). It goes with the person to limbo
    // (RemoveC: obj_send_to_limbo_by_name_current_level 0x4d92d4 copies the GameObj into the 0x278 record of the slot
    // past the levels), back out of it on any level (PlaceC: obj_place_or_spawn_by_name 0x5c9640), through saves
    // (the record's backpack), and drops when the person dies (obj_on_death_drop_items_and_play_anim 0x455f4c).
    // Playtest 2026-12-06: Barthelago's scroll (msewer AwardOb, RemoveC in green fire, PlaceC at Madrigal's hex
    // stone, killed) was not on his body, which blocks the main quest (faith.s TeleportToMiresPit); chapter 3:
    // Kaldarath's flute (extras.s AwardOb) was gone after a save and load.
    public class NpcCarriedItemTests
    {
        readonly ITestOutputHelper output;

        public NpcCarriedItemTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static bool Carries(Fighter f, string template)
        {
            return f.Carried.Exists(it => string.Equals(it.Def.Name, template, StringComparison.OrdinalIgnoreCase));
        }

        static bool OnGround(PlaySession s, string template, string level)
        {
            return s.World.MapItems.Exists(it => string.Equals(it.Def.Name, template, StringComparison.OrdinalIgnoreCase)
                && string.Equals(it.Level, level, StringComparison.OrdinalIgnoreCase));
        }

        static string Lib(string name)
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, name);
            return Directory.Exists(d) ? d : null;
        }

        static SaveService NewService(string fallback)
        {
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-carried-test-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = fallback;
            return svc;
        }

        static void Cleanup(SaveService svc)
        {
            if (Directory.Exists(svc.SaveDir))
                Directory.Delete(svc.SaveDir, true);
        }

        // A save slot loaded into a new session on its own level.
        static PlaySession Load(GameFileSystem fs, SaveService svc, int slot, out ScriptWorld scripts)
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

        // msewer SETUP gives Barthelago the scroll; ConfrontBartInSecretRoom removes him (RemoveC, to limbo); Madrigal's
        // SETUP places him at the hex stone (PlaceC from limbo); killed there, the scroll lies at his body.
        [GameDataFact]
        public void BarthelagosScrollGoesFromTheSewersToHisDeathAtTheHexStone()
        {
            ScriptWorld scripts;
            // f_PLAYED_BART: Madrigal's first meeting with him (MeetBartIntro, PlaceC BARTH again) is long past
            PlaySession s = PersonControlTests.Enter("msewer", out scripts, "mj_BARTS_ASSAULT", "mj_RECOVER_CROWN", "f_PLAYED_BART");
            PersonControlTests.Settle(s, scripts);
            Fighter bart = s.Combat.Find("BARTH");
            Assert.NotNull(bart);
            Assert.True(Carries(bart, "bart_scroll"), "msewer SETUP: AwardOb BARTH bart_scroll");

            scripts.Engine.RunBlock(scripts.Engine.FindVig("ConfrontBartInSecretRoom"));
            PersonControlTests.Settle(s, scripts);
            Assert.True(s.World.Flags.Has("gt_P_V_BART"));
            Assert.Null(s.Combat.Find("BARTH"));

            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null), null);
            PersonControlTests.Settle(s, scripts);
            s.EnterLevel(LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null), null);
            PersonControlTests.Settle(s, scripts);
            output.WriteLine("faith persons: " + string.Join(" ", s.Combat.Npcs.ConvertAll(f => f.Name)));
            Assert.NotNull(s.Combat.Find("RENYA"));   // placed with him by the SETUP branch for the fight
            Fighter was = bart;
            bart = s.Combat.Find("BARTH");
            Assert.Same(was, bart);
            Assert.True(Carries(bart, "bart_scroll"), "the scroll came with him from limbo");

            s.Combat.Damage(bart, bart.Hp + 100, null);
            Assert.True(bart.Dead);
            Assert.True(OnGround(s, "bart_scroll", "faith"), "the scroll lies at his body");
            Assert.False(Carries(bart, "bart_scroll"));
        }

        // RemoveC parks the person in the limbo slot past the levels (as in the original's saves: Barthelago's record in
        // LSTART group 58 of 58 levels), PlaceC on the same level takes it back, KillC deletes it for good.
        [GameDataFact]
        public void RemoveCKeepsThePersonInLimboAndKillCDeletesIt()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts, "mj_BARTS_ASSAULT");
            PersonControlTests.Settle(s, scripts);
            Fighter bart = s.Combat.Find("BARTH");
            Assert.NotNull(bart);
            scripts.Engine.ExecuteNow("RemoveC BARTH");
            Assert.Null(s.Combat.Find("BARTH"));
            SavedPerson limbo = s.World.Persons.Find(s.World.LimboLevel(), "BARTH");
            Assert.NotNull(limbo);
            Assert.False(limbo.Removed);
            Assert.Contains(limbo.Carried, it => it.Def.Name == "bart_scroll");
            Assert.Equal("#" + s.World.LevelSlots.Count, s.World.LimboLevel());

            scripts.Engine.ExecuteNow("PlaceC BARTH pBART_IN_ROOM");
            Assert.Same(bart, s.Combat.Find("BARTH"));
            Assert.True(Carries(bart, "bart_scroll"));

            scripts.Engine.ExecuteNow("KillC BARTH");
            Assert.Null(s.Combat.Find("BARTH"));
            scripts.Engine.ExecuteNow("PlaceC BARTH pBART_IN_ROOM");
            Fighter again = s.Combat.Find("BARTH");
            Assert.NotNull(again);
            Assert.NotSame(bart, again);   // a new one from his profile
            Assert.False(Carries(again, "bart_scroll"));
        }

        // An AwardOb item of a person the files hold (eriv autosave: ER_BRIG_2's record, with the comoro letter the
        // original's AwardOb put in its backpack) is written into the record's backpack (a new entity, label kept, +0x48
        // its slot), comes back from the files and drops when the person dies. The original's own item stays where it is.
        [GameDataFact]
        public void AwardObItemOfAFilePersonSurvivesSaveAndLoad()
        {
            string lib = Lib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = NewService(lib);
            ScriptWorld scripts;
            PlaySession s = Load(fs, svc, -1, out scripts);
            Fighter brig = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(brig);
            Assert.True(Carries(brig, "comoro-letter") || brig.Carried.Exists(it => it.Label == "comoro-letter"),
                "the original's AwardOb item is in the record's backpack");
            scripts.Engine.ExecuteNow("AwardOb ER_BRIG_2 dummyflute \"flute\"");
            Assert.True(Carries(brig, "dummyflute"));
            string err;
            Assert.True(svc.Save(s, 1, "carried test", out err), err);

            SaveGameFiles back = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save1"));
            PersonRecord r = back.Main.Persons.Find(p => p.Name == "ER_BRIG_2");
            Assert.NotNull(r);
            List<string> labels = new List<string>();
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
            {
                int idx = r.Item(i);
                if (idx < 0)
                    continue;
                MapEntityRecord e = back.Main.Entities[idx];
                Assert.False(e.IsFree());
                labels.Add(e.Label);
                if (e.Label == "flute")
                    Assert.Equal(i, e.SlotIndex);
            }
            output.WriteLine("ER_BRIG_2 backpack labels: " + string.Join(", ", labels));
            Assert.Contains("flute", labels);
            Assert.Contains("comoro-letter", labels);

            ScriptWorld scripts2;
            PlaySession s2 = Load(fs, svc, 1, out scripts2);
            Fighter again = s2.Combat.Find("ER_BRIG_2");
            Assert.NotNull(again);
            Assert.True(Carries(again, "dummyflute"), "the flute came back from the files");
            Item flute = again.Carried.Find(it => it.Def.Name == "dummyflute");
            Assert.Equal("flute", flute.Label);

            // a second save over the same files changes nothing in the record
            Assert.True(svc.Save(s2, 2, "carried test 2", out err), err);
            SaveGameFiles back2 = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save2"));
            PersonRecord r2 = back2.Main.Persons.Find(p => p.Name == "ER_BRIG_2");
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
                Assert.Equal(r.Item(i), r2.Item(i));

            s2.Combat.Damage(again, again.Hp + 100, null);
            Assert.True(OnGround(s2, "dummyflute", "eriv"));
            // the dead person's record no longer holds what it dropped (inv_drop_all_items_at_person)
            Assert.True(svc.Save(s2, 3, "carried test 3", out err), err);
            SaveGameFiles back3 = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save3"));
            PersonRecord r3 = back3.Main.Persons.Find(p => p.Name == "ER_BRIG_2");
            Assert.Equal(0, r3.Hp);
            Assert.Equal(-1, r3.HeldItem);
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
                Assert.Equal(-1, r3.Item(i));
            Cleanup(svc);
        }

        // RemoveC on a loaded game moves the files' record as the original does: out of PSTART into the LSTART group past
        // the levels, with its backpack (AwardOb item included); a load and PlaceC bring the person back with it.
        [GameDataFact]
        public void RemoveCMovesTheFilesRecordToLimboWithItsBackpack()
        {
            string lib = Lib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = NewService(lib);
            ScriptWorld scripts;
            PlaySession s = Load(fs, svc, -1, out scripts);
            Assert.NotNull(s.Combat.Find("ER_BRIG_2"));
            scripts.Engine.ExecuteNow("AwardOb ER_BRIG_2 dummyflute \"flute\"");
            scripts.Engine.ExecuteNow("RemoveC ER_BRIG_2");
            Assert.Null(s.Combat.Find("ER_BRIG_2"));
            int limbo = s.World.LevelSlots.Count;
            Assert.Equal(-1, SaveLimbo.TableIndexOf(s.World.Base.Main, "ER_BRIG_2"));
            Assert.Equal(limbo, SaveLimbo.GroupOf(s.World.Base.Main, "ER_BRIG_2"));
            string err;
            Assert.True(svc.Save(s, 1, "limbo test", out err), err);

            SaveGameFiles back = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save1"));
            Assert.Equal(-1, SaveLimbo.TableIndexOf(back.Main, "ER_BRIG_2"));
            Assert.Equal(limbo, SaveLimbo.GroupOf(back.Main, "ER_BRIG_2"));
            LimboPersonRecord r = back.Main.Limbo(limbo, SaveLimbo.IndexInGroup(back.Main, limbo, "ER_BRIG_2"));
            Assert.Equal(limbo, SaveBytes.GetInt(r.Raw, 0x260));
            Assert.Equal(0, r.MapX);
            Assert.Equal(0, r.MapY);
            List<string> labels = new List<string>();
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
            {
                int idx = SaveBytes.GetInt(r.Raw, 0x100 + i * 4);
                if (idx >= 0)
                    labels.Add(back.Main.Entities[idx].Label);
            }
            output.WriteLine("limbo ER_BRIG_2: " + string.Join(", ", labels));
            Assert.Contains("flute", labels);
            Assert.Contains("comoro-letter", labels);

            ScriptWorld scripts2;
            PlaySession s2 = Load(fs, svc, 1, out scripts2);
            Assert.Null(s2.Combat.Find("ER_BRIG_2"));
            scripts2.Engine.ExecuteNow("PlaceC ER_BRIG_2 pER_BRIG_2");
            Fighter brig = s2.Combat.Find("ER_BRIG_2");
            Assert.NotNull(brig);
            Assert.True(Carries(brig, "dummyflute"));
            Assert.True(brig.Carried.Exists(it => it.Label == "comoro-letter"));
            Assert.True(SaveLimbo.TableIndexOf(s2.World.Base.Main, "ER_BRIG_2") >= 0);
            Cleanup(svc);
        }

        // A person the files had no record for (a game whose template save predates it: extras SETUP's Kaldarath with
        // the flute) gets one of the original's (savegame.md 5.9), and the flute is in its backpack there.
        [GameDataFact]
        public void KaldarathsFluteIsInTheFilesOfAGameThatHadNoRecordOfHim()
        {
            string lib = Lib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("extras", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter k = s.Combat.Find("HS_KALDARATH");
            Assert.NotNull(k);
            Assert.True(Carries(k, "dummyflute"), "extras SETUP: AwardOb HS_KALDARATH dummyflute");
            SaveService svc = NewService(lib);
            string err;
            Assert.True(svc.Save(s, 1, "flute test", out err), err);
            string side = Path.Combine(svc.SaveDir, "save1", ControlSaveFile.Name);
            Assert.True(!File.Exists(side) || !File.ReadAllText(side).Contains("carry\t"));
            SaveMainFile main = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save1")).Main;
            PersonRecord r = main.Persons.Find(x => x.Name == "HS_KALDARATH");
            Assert.NotNull(r);
            Assert.True(Enumerable.Range(0, 24).Any(i => r.Item(i) >= 0 && main.Entities[r.Item(i)].Label == "flute"), "the flute is not in the files");

            ScriptWorld scripts2;
            PlaySession s2 = Load(fs, svc, 1, out scripts2);
            Assert.Equal("extras", s2.Level.Directory);
            Fighter k2 = s2.Combat.Find("HS_KALDARATH");
            Assert.NotNull(k2);
            Assert.True(Carries(k2, "dummyflute"), "the flute came back");
            Assert.Equal("flute", k2.Carried.Find(it => it.Def.Name == "dummyflute").Label);
            s2.Combat.Damage(k2, k2.Hp + 100, null);
            Assert.True(OnGround(s2, "dummyflute", "extras"));
            Cleanup(svc);
        }
    }
}
