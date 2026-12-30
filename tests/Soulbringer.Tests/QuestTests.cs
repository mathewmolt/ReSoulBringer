// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Headless quest runs against the shipped scripts (docs/mechanics/scripting-coverage.md "Quest harness"): a new
    // game in eriv, the steps a player takes, and the flags, journal, inventory and experience the original's
    // scripts produce.
    public class QuestTests
    {
        readonly ITestOutputHelper output;

        public QuestTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // A new game at the ferry: eriv SETUP (setup.s InitialSetup...), the intro vignette skipped through.
        public static PlaySession NewGameEriv(out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);
            scripts.EnterLevel();
            Run(s, scripts, 3000);
            return s;
        }

        // Ticks with every cutscene skipped and every choice menu answered with `choice` (when one is open).
        public static void Run(PlaySession s, ScriptWorld scripts, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (scripts.Engine.Busy())
                    scripts.Skip();
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
        }

        // Runs until no vignette is running (or the tick budget is spent).
        public static void RunUntilIdle(PlaySession s, ScriptWorld scripts, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (!scripts.Engine.Busy() && i > 2)
                    return;
                scripts.Skip();
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
        }

        static void Kill(PlaySession s, string person)
        {
            Fighter f = s.Combat.Find(person);
            Assert.NotNull(f);
            s.Combat.Damage(f, f.Hp + 100, null);
            Assert.True(f.Dead);
        }

        static void Talk(PlaySession s, ScriptWorld scripts, string person)
        {
            scripts.Engine.Messages.Post("i" + person);
            RunUntilIdle(s, scripts, 6000);
        }

        static bool Posted(PlaySession s, string prefix)
        {
            foreach (Soulbringer.Ui.MessageQueue.Entry e in s.Messages.Entries)
            {
                if (e.Text.StartsWith(prefix, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        void Dump(ScriptWorld scripts)
        {
            foreach (string l in scripts.Engine.Log)
                output.WriteLine(l);
        }

        // Title "New Game" after Quit to the title mid-game: a fresh world, not the running one.
        [GameDataFact]
        public void NewGameReplacesTheRunningGame()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            s.World.Flags.Set("gt_TEST_MARK", 1);
            s.World.Experience += 500;
            s.NewGame();
            Assert.Equal("eriv", s.PendingLevel);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            Run(s, scripts, 3000);
            Assert.False(s.World.Flags.Has("gt_TEST_MARK"));
            Assert.Equal(0u, s.World.Experience);
            Assert.Equal("eriv", s.Level.Directory);
            Assert.True(s.World.Player.Has("allis_key"));
        }

        // eriv.s: the ferry gives quest ql001 and Allis's key; killing ER_BRIG_2 (placed by SETUP) and talking to
        // Allis runs TalkToAllis: QLRemove ql001, AwardEP xp_ALLIS_BRIGAND (25, xp.s), AwardOb P knives_rune.
        [GameDataFact]
        public void AllisRewardsTheBrigandKill()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            Assert.True(s.World.Flags.Has("gd_PLACED_ER_BRIGAND_2"));
            Assert.NotNull(s.World.Quests.Find("ql001"));
            Assert.Equal(1, s.World.Quests.Find("ql001").Active);
            Assert.True(s.World.Player.Has("allis_key"));
            Assert.Equal(25, s.World.Flags.Get("xp_ALLIS_BRIGAND"));

            // Before the kill Allis refuses (ah005a) and gives nothing.
            Talk(s, scripts, "ALLIS");
            Assert.False(s.World.Flags.Has("gt_ALLIS_GIVEN_RUNE_OF_KNIVES"));
            Assert.False(s.World.Player.Has("knives_rune"));

            uint xp = s.World.Experience;
            Kill(s, "ER_BRIG_2");
            Run(s, scripts, 10);
            s.Messages.Entries.Clear();
            Talk(s, scripts, "ALLIS");
            Dump(scripts);
            Assert.True(s.World.Flags.Has("gt_ALLIS_GIVEN_RUNE_OF_KNIVES"));
            Assert.True(s.World.Player.Has("knives_rune"));
            Assert.Equal(0, s.World.Quests.Find("ql001").Active);
            Assert.Equal(xp + 25u, s.World.Experience);
            Assert.True(Posted(s, s.PanelString("pan204") ?? "Gained object: "));

            // Talking again: "Thank you for helping me out" (ah005d), no second rune.
            Talk(s, scripts, "ALLIS");
            int runes = 0;
            foreach (Soulbringer.Items.Item it in s.World.Player.Backpack)
                if (it != null && it.Def.Name == "knives_rune") runes += it.Quantity;
            Assert.Equal(1, runes);
        }

        // The brigand is no longer in the level (killed before a level change or a reload: persons are not kept in
        // the rebuild's level state yet). The original's ISDEAD- is true for a name with no living person
        // (objmgr_person_name_not_alive 0x5f6d64), so Allis still rewards the hero.
        [GameDataFact]
        public void IsDeadIsTrueForAPersonNotInTheLevel()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            s.Combat.Npcs.Remove(s.Combat.Find("ER_BRIG_2"));
            Talk(s, scripts, "ALLIS");
            Assert.True(s.World.Player.Has("knives_rune"));
        }

        static void Travel(PlaySession s, ScriptWorld scripts, string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
            scripts.EnterLevel();
            Run(s, scripts, 300);
        }

        // Seen in play: kill the brigand, go to Madrigal (faith) and back, then see Allis. The brigand stays
        // dead and Allis stays in his hut (the level keeps its persons), so TalkToAllis pays out.
        [GameDataFact]
        public void BrigandKillSurvivesALevelChange()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            float ax = s.Combat.Find("ALLIS").Mover.X, ay = s.Combat.Find("ALLIS").Mover.Y;
            Kill(s, "ER_BRIG_2");
            Travel(s, scripts, "faith");
            Travel(s, scripts, "eriv");
            Fighter f = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(f);
            Assert.True(f.Dead);
            Assert.NotNull(s.Combat.Find("ALLIS"));
            Assert.Equal(ax, s.Combat.Find("ALLIS").Mover.X);
            Assert.Equal(ay, s.Combat.Find("ALLIS").Mover.Y);
            Talk(s, scripts, "ALLIS");
            Assert.True(s.World.Player.Has("knives_rune"));
            Assert.Equal(0, s.World.Quests.Find("ql001").Active);
        }

        // A living brigand is still there after a level change (eriv.s places him only once: gd_PLACED_ER_BRIGAND_2),
        // and Allis still refuses.
        [GameDataFact]
        public void LivingBrigandIsKeptAcrossALevelChange()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            Travel(s, scripts, "faith");
            Travel(s, scripts, "eriv");
            Fighter f = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(f);
            Assert.True(f.Alive());
            Talk(s, scripts, "ALLIS");
            Assert.False(s.World.Player.Has("knives_rune"));
        }

        // The conversation loop of TalkToAllis after the Andrus night ends on the leave line: MENUEXIT is true when
        // CHOICE is 0 (0x6756c0), else WHILE !MenuExit would never end.
        [GameDataFact]
        public void MenuExitEndsTheChoiceLoop()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            bool known;
            scripts.Engine.Choice = 2;
            Assert.False(scripts.Query("MENUEXIT", out known));
            Assert.True(known);
            scripts.Engine.Choice = 0;
            Assert.True(scripts.Query("MENUEXIT", out known));
        }

        // Using Allis's locked door posts "od_dallis" (door_activate_by_name 0x48b784, prefix "od_" at 0x367dec4).
        // eriv ErivAllisDoor waits for MSG-c_o_dALLIS, a message the original never posts (the click's "c_o_dallis;"
        // only dispatches o_ -> p_), so "Go away, brigand..." never plays (gd_ALLIS_TALKED_1 stays unset).
        [GameDataFact]
        public void LockedDoorUsePostsTheDoorMessage()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            s.OriginalAllisDoorSilent = true;   // the original: od_ only, so ErivAllisDoor never runs
            Door d = s.Doors.Find("dallis");
            Assert.NotNull(d);
            Assert.Equal(DoorState.Locked, d.State);
            Assert.Equal(DoorResult.Locked, DoorSet.Activate(s, d, false));
            bool queued = false;
            foreach (string q in scripts.Engine.Messages.Queue)
            {
                if (string.Equals(q, "od_dallis", StringComparison.OrdinalIgnoreCase))
                    queued = true;
            }
            Assert.True(queued);
            RunUntilIdle(s, scripts, 3000);
            Assert.False(s.World.Flags.Has("gd_ALLIS_TALKED_1"));
        }

        [GameDataFact]
        public void OB020AllisLockedDoorPlaysHisLineOnce()
        {
            ScriptWorld scripts;
            PlaySession s = NewGameEriv(out scripts);
            Door d = s.Doors.Find("dallis");
            Assert.NotNull(d);
            Assert.Equal(DoorState.Locked, d.State);
            Assert.True(s.World.Flags.Has("gd_ALLIS_LOCKED_DOOR"));
            Assert.Equal(DoorResult.Locked, DoorSet.Activate(s, d, false));
            RunUntilIdle(s, scripts, 3000);
            Assert.True(s.World.Flags.Has("gd_ALLIS_TALKED_1"));   // ErivAllisDoor ran: Say ah0005
            Assert.Equal(DoorState.Locked, d.State);

            // A second try finds the line already said (IF !gd_ALLIS_TALKED_1) and no message left queued.
            Assert.Equal(DoorResult.Locked, DoorSet.Activate(s, d, false));
            RunUntilIdle(s, scripts, 3000);
            foreach (string q in scripts.Engine.Messages.Queue)
                Assert.False(string.Equals(q, "c_o_dallis", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void OB020OtherDoorsPostNoClickMessage()
        {
            Assert.Null(OriginalBugFixes.AllisDoorMessage(false, "eriv", "dother"));
            Assert.Null(OriginalBugFixes.AllisDoorMessage(false, "market", "dallis"));
            Assert.Null(OriginalBugFixes.AllisDoorMessage(true, "eriv", "dallis"));
            Assert.Equal("c_o_dallis", OriginalBugFixes.AllisDoorMessage(false, "ERIV", "dallis"));
        }
    }
}
