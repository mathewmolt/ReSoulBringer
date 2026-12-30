// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Using a door posts "od_<door>" for the scripts (door_activate_by_name 0x48b784 -> misc_strtab_add_unique
    // 0x48e6a4, prefix at 0x367dec4), locked doors included. wsoul JumpIntoTheWell (MSG-od_dWELL) is the game's
    // ending; manorint ConfrontCrux reads MSG-od_dMEETING.
    public class DoorMessageTests
    {
        static PlaySession Level(string level, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            QuestTests.Run(s, scripts, 300);
            return s;
        }

        // Ticks with cutscenes skipped; the names of the blocks seen running.
        static List<string> RunRecording(PlaySession s, ScriptWorld scripts, int ticks)
        {
            List<string> seen = new List<string>();
            for (int i = 0; i < ticks; i++)
            {
                if (scripts.Engine.Busy())
                    scripts.Skip();
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                ScriptBlock b = scripts.Engine.RunningBlock();
                if (b != null && !seen.Contains(b.Name))
                    seen.Add(b.Name);
            }
            return seen;
        }

        // doors.s SetUpDoors (run once by the new game's setup) locks the well: IDoorLocked dWELL.
        static void LockWell(ScriptWorld scripts)
        {
            string[] words = { "IDoorLocked", "dWELL" };
            ScriptCommand c = scripts.Engine.Commands.Find(words[0], words.Length);
            Assert.NotNull(c);
            c.Handler(words);
        }

        static bool Queued(ScriptWorld scripts, string m)
        {
            foreach (string q in scripts.Engine.Messages.Queue)
            {
                if (string.Equals(q, m, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // The well is locked (doors.s IDoorLocked dWELL): using it shows no "Locked." (the "dwell" exception at
        // 0x367dec8) but still posts od_dwell, and JumpIntoTheWell opens it and, after Skorn, sets f_WONGAME.
        [GameDataFact]
        public void UsingTheLockedWellAfterSkornWinsTheGame()
        {
            ScriptWorld scripts;
            PlaySession s = Level("wsoul", out scripts);
            Door well = s.Doors.Find("dwell");
            Assert.NotNull(well);
            LockWell(scripts);
            Assert.Equal(DoorState.Locked, well.State);
            s.World.Flags.Add("mj_DEFEAT_SKORN", 1);
            Assert.False(s.World.Flags.Has("f_WONGAME"));

            Assert.Equal(DoorResult.Nothing, DoorSet.Activate(s, well, false));
            Assert.True(Queued(scripts, "od_dwell"));
            Assert.Equal(DoorState.Locked, well.State);

            List<string> seen = RunRecording(s, scripts, 600);
            Assert.Contains("JumpIntoTheWell", seen);
            Assert.True(well.State == DoorState.Opening || well.State == DoorState.Open, "well " + well.State);
            Assert.True(s.World.Flags.Has("f_WONGAME"));
        }

        // Without mj_DEFEAT_SKORN the vignette takes the ELSE branch: elemental damage every 250 until the hero dies.
        [GameDataFact]
        public void UsingTheWellBeforeSkornKillsTheHero()
        {
            ScriptWorld scripts;
            PlaySession s = Level("wsoul", out scripts);
            Door well = s.Doors.Find("dwell");
            Assert.NotNull(well);
            LockWell(scripts);
            Assert.False(s.World.Flags.Has("mj_DEFEAT_SKORN"));
            Fighter hero = s.Combat.Hero;
            Assert.True(hero.Alive());
            int hp = hero.Hp;

            Assert.Equal(DoorResult.Nothing, DoorSet.Activate(s, well, false));
            List<string> seen = RunRecording(s, scripts, 6000);
            Assert.Contains("JumpIntoTheWell", seen);
            Assert.False(s.World.Flags.Has("f_WONGAME"));
            Assert.True(hero.Hp < hp, "hp " + hero.Hp + " of " + hp);
            Assert.False(hero.Alive());
        }

        // manorint: using Crux's meeting-room door after overhearing him starts ConfrontCrux.
        [GameDataFact]
        public void UsingTheMeetingDoorConfrontsCrux()
        {
            ScriptWorld scripts;
            PlaySession s = Level("manorint", out scripts);
            Door door = s.Doors.Find("dmeeting");
            Assert.NotNull(door);
            Assert.NotEqual(DoorState.Open, door.State);
            s.World.Flags.Add("gt_HEAR_CRUX_BART", 1);
            List<string> before = RunRecording(s, scripts, 60);
            Assert.DoesNotContain("ConfrontCrux", before);

            DoorSet.Activate(s, door, false);
            Assert.True(Queued(scripts, "od_dmeeting"));
            List<string> seen = RunRecording(s, scripts, 120);
            Assert.Contains("ConfrontCrux", seen);
        }
    }
}
