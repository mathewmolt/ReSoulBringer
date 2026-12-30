// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // faith.s StartBartsAssault: `EngagePoint ALLIS pFS_DRAGON_1A 250`, `AddControl ALLIS EngagePoint pFS_DRAGON_4B 250`,
    // `AddControl ALLIS MoveC_1tel FS_ELRIC_1 pALLIS_IN_HALL`: Allis runs past two points and into Elric's house
    // (faith1). AddControl builds the sub-command on the empty slot (script_execute_sub_command 0x5cb610 ->
    // ai_assign_named_scene_record_to_person 0x5ca430) and appends it (0x5c4130, +0x1d4); in the exit rectangle the
    // person is stashed into the exit's level and destroyed here (misc_rect_records_run_triggers_for_objs_inside
    // 0x6804d0 -> obj_destroy_if_in_rect 0x54912c -> obj_send_to_limbo_at_rect 0x5491d8). Playtest 2026-12-06: the
    // rebuild had no MoveC_1tel controller, dropped the line and Allis stood outside after the siege; faith1's SETUP
    // (`PlaceC ALLIS pELRIC_AT_HOME`) then took a second, stale ALLIS of the save from eriv, so he was both in
    // the house and outside. The original holds a person once (obj_place_or_spawn_by_name 0x5c9640).
    public class PersonLeavesByExitTests
    {
        readonly ITestOutputHelper output;

        public PersonLeavesByExitTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Every level that holds `name`: live or parked persons, and World.Persons records not removed.
        static List<string> Holding(PlaySession s, string name)
        {
            List<string> r = s.LevelsHolding(name);
            s.SyncWorld();
            foreach (SavedPerson p in s.World.Persons.Persons)
                if (!p.Removed && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && !r.Contains(p.Level))
                    r.Add(p.Level + " (record)");
            return r;
        }

        static void Travel(PlaySession s, ScriptWorld scripts, string level)
        {
            s.RequestLevel(level, null);
            s.EnterPendingLevel((GameFileSystem)s.Files);
            QuestTests.Run(s, scripts, 60);
        }

        static void AssertOnlyOn(PlaySession s, string name, string level)
        {
            List<string> on = Holding(s, name);
            Assert.True(on.Count == 1 && on[0] == level, name + " is on: " + string.Join(", ", on));
        }

        void RunAssault(bool skip)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts, "mj_BEEN_TO_HEX", "mj_RECOVER_CROWN");
            float tx = 0, ty = 0;
            bool left = false;
            for (int t = 0; t < 60 * 120 && !left; t++)
            {
                s.Combat.Hero.Hp = s.Combat.Hero.HpMax;   // the rats come for the hero too
                if (skip)
                    QuestTests.Run(s, scripts, 1);
                else
                    PersonControlTests.Play(s, scripts, 1);
                Fighter allis = s.Combat.Find("ALLIS");
                if (allis != null && allis.Actor != null && allis.Actor.LeaveTo != null)
                {
                    tx = allis.Actor.TeleX;
                    ty = allis.Actor.TeleY;
                }
                left = s.World.Flags.Has("mj_BARTS_ASSAULT") && allis == null;
                if (left)
                    output.WriteLine("Allis left after " + t * PlaySession.TickSeconds + " s");
            }
            Assert.True(left, "Allis did not leave faith");
            AssertOnlyOn(s, "ALLIS", "faith1");
            SavedPerson rec = s.World.Persons.Find("faith1", "ALLIS");
            Assert.True(Math.Abs(rec.X - tx) < 1 && Math.Abs(rec.Y - ty) < 1, "at pALLIS_IN_HALL");

            // faith1's SETUP moves him to pELRIC_AT_HOME; he stays the only one, also back in faith
            Travel(s, scripts, "faith1");
            AssertOnlyOn(s, "ALLIS", "faith1");
            Assert.True(s.World.Flags.Has("gt_PLACED_FAITH1_FINAL"));
            Travel(s, scripts, "faith");
            Assert.Null(s.Combat.Find("ALLIS"));
            AssertOnlyOn(s, "ALLIS", "faith1");
        }

        [GameDataFact]
        public void AllisRunsIntoElricsHouseAfterHisTwoEngagePoints()
        {
            RunAssault(false);
        }

        [GameDataFact]
        public void AllisLeavesAlsoWhenTheIntroIsSkipped()
        {
            RunAssault(true);
        }

        // A save made by an older rebuild holds ALLIS twice (saves of chapter 4: eriv's record in the files and
        // constep's in s_rebuild.sav). PlaceC takes the first in level-slot order, as 0x5c9640; the other copy is
        // stale and goes too, so no name is on two levels after a PlaceC or a level change.
        [GameDataFact]
        public void PlaceCLeavesNoSecondCopyOnAnotherLevel()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            w.Level = "faith1";
            w.Flags.Set("mj_BARTS_ASSAULT", 1);
            string[] levels = { "eriv", "constep", "faith" };
            foreach (string level in levels)
            {
                SavedPerson p = new SavedPerson();
                p.Name = "ALLIS";
                p.Level = level;
                p.HasPosition = true;
                p.X = 9000;
                p.Y = 9000;
                p.Hp = p.HpMax = 40;
                w.Persons.Persons.Add(p);
            }
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            QuestTests.Run(s, scripts, 60);
            Assert.True(w.Flags.Has("gt_PLACED_FAITH1_FINAL"), "faith1 SETUP placed Allis");
            AssertOnlyOn(s, "ALLIS", "faith1");
            // the levels' own scripts may take him along (eriv's first-visit SETUP places him at pALLIS_START), but
            // never make a second one
            foreach (string level in new[] { "faith", "constep", "eriv", "faith1" })
            {
                Travel(s, scripts, level);
                List<string> on = Holding(s, "ALLIS");
                output.WriteLine(level + ": ALLIS on " + string.Join(", ", on));
                Assert.True(on.Count == 1, "ALLIS is on: " + string.Join(", ", on));
            }
        }

        // The files' record goes with a person who walks out through an exit (obj_send_to_limbo_at_rect 0x5491d8 puts
        // the GameObj copy in the exit level's slot): left in PSTART, a save and load had him on both levels.
        [GameDataFact]
        public void TheFilesRecordLeavesWithThePerson()
        {
            string lib = SampleSaves.Dir();
            string dir = Path.Combine(lib, "cave", "save");
            if (!Directory.Exists(dir))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-exit-test-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = dir;
            try
            {
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
                ScriptWorld scripts = new ScriptWorld(s);
                string err;
                WorldState w = svc.Load(fs, s.Items, -1, out err);
                Assert.Null(err);
                s.LoadWorld(w);
                s.EnterPendingLevel(fs);
                QuestTests.Run(s, scripts, 30);
                string here = s.Level.Directory;
                Fighter brig = s.Combat.Find("ER_BRIG_2");
                Assert.NotNull(brig);
                Assert.True(SaveLimbo.TableIndexOf(w.Base.Main, "ER_BRIG_2") >= 0);
                s.SendPersonToLevel(brig, "faith1", 17000, 11000, 0);
                int slot = w.LevelSlots.IndexOf("faith1");
                Assert.Equal(-1, SaveLimbo.TableIndexOf(w.Base.Main, "ER_BRIG_2"));
                Assert.Equal(slot, SaveLimbo.GroupOf(w.Base.Main, "ER_BRIG_2"));
                AssertOnlyOn(s, "ER_BRIG_2", "faith1");
                Assert.True(svc.Save(s, 1, "exit test", out err), err);

                SaveGameFiles back = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save1"));
                Assert.Equal(-1, SaveLimbo.TableIndexOf(back.Main, "ER_BRIG_2"));
                Assert.Equal(slot, SaveLimbo.GroupOf(back.Main, "ER_BRIG_2"));
                LimboPersonRecord r = back.Main.Limbo(slot, SaveLimbo.IndexInGroup(back.Main, slot, "ER_BRIG_2"));
                Assert.Equal(17000, r.MapX);
                Assert.Equal(11000, r.MapY);
                PlaySession s2 = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
                ScriptWorld scripts2 = new ScriptWorld(s2);
                WorldState w2 = svc.Load(fs, s2.Items, 1, out err);
                Assert.Null(err);
                s2.LoadWorld(w2);
                s2.EnterPendingLevel(fs);
                Assert.Equal(here, s2.Level.Directory);
                Assert.Null(s2.Combat.Find("ER_BRIG_2"));
                AssertOnlyOn(s2, "ER_BRIG_2", "faith1");
            }
            finally
            {
                if (Directory.Exists(svc.SaveDir))
                    Directory.Delete(svc.SaveDir, true);
            }
        }
    }
}
