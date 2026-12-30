// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Dialogue;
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
    // Jake's farm, MeetJake (jake.s): `MoveC_1tel P JF_HOUSE_OUT P_GoInsideAndWait` then `while !INAREA-p-justinside`.
    // The original's MoveC_1tel walks to the teleport record, comes out at its `m_` destination (JF_HOUSE_IN) and
    // walks on to the point (ai.dll staged go-to, ai 0x10023e30 / 0x10023d40 / 0x10023ee0), crossing justinside on
    // the way. The rebuild used to put the hero straight onto P_GoInsideAndWait, outside justinside, and the
    // vignette looped forever with Jake left at the door (playtest save "jake 22:50").
    public class JakeHouseTests
    {
        readonly ITestOutputHelper output;

        public JakeHouseTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Runs MeetJake from the hero standing by the house until it ends; true when it completed.
        bool RunMeetJake(PlaySession s, ScriptWorld scripts)
        {
            PointRecord near = s.FindPoint("pP_JAKE");
            Assert.NotNull(near);
            s.Teleport(near.X + near.W * 0.5f, near.Y + near.H * 0.5f + 300, 0);
            bool started = false, inside = false;
            for (int i = 0; i < 60 * 150; i++)
            {
                PersonControlTests.Play(s, scripts, 1, 1);
                ScriptBlock b = scripts.Engine.RunningBlock();
                if (b != null && b.Name == "MeetJake")
                    started = true;
                if (s.Hero.X >= 3072 && s.Hero.X < 4096 && s.Hero.Y >= 4352 && s.Hero.Y < 5888)
                    inside = true;
                // MeetJake ends with `Add gt_TALK_TO_JAKE_NOW`, which starts TalkToJake (it clears the flag again)
                if (started && (b == null || b.Name != "MeetJake"))
                {
                    output.WriteLine("MeetJake done at tick " + i + ", hero " + s.Hero.X + "," + s.Hero.Y + ", crossed justinside " + inside);
                    Assert.True(inside, "the hero walked through justinside");
                    return true;
                }
            }
            ScriptBlock r = scripts.Engine.RunningBlock();
            output.WriteLine("stuck in " + (r == null ? "-" : r.Name) + " hero " + s.Hero.X + "," + s.Hero.Y);
            return false;
        }

        // The playtest save: SB_JAKE_STUCK_SAVE, else build/saves/jake-stuck-save71 of this checkout (gitignored).
        static string StuckSave()
        {
            string env = Environment.GetEnvironmentVariable("SB_JAKE_STUCK_SAVE");
            if (!string.IsNullOrEmpty(env) && System.IO.File.Exists(System.IO.Path.Combine(env, "s_main.sav")))
                return env;
            string d = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && d != null; i++)
            {
                string c = System.IO.Path.Combine(d, "build", "saves", "jake-stuck-save71");
                if (System.IO.File.Exists(System.IO.Path.Combine(c, "s_main.sav")))
                    return c;
                d = System.IO.Path.GetDirectoryName(d.TrimEnd('/', '\\'));
            }
            return null;
        }

        [GameDataFact]
        public void MeetJakeCompletesFromStuckSave()
        {
            string dir = StuckSave();
            if (dir == null)
                return;   // the playtest save (original game data) is not in the repo
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            Assert.Equal("jake", s.PendingLevel);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            Assert.Equal(0, w.Flags.Get("ce_JAKE"));
            Assert.True(RunMeetJake(s, scripts));
        }

        [GameDataFact]
        public void MeetJakeCompletesOnFirstVisit()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("jake", out scripts);
            PersonControlTests.Settle(s, scripts);
            Assert.True(RunMeetJake(s, scripts));
        }
    }
}
