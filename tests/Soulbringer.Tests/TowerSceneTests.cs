// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Dialogue;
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
    // OB-028 (docs/original-bug-fixes.md): after Lightstealer's death blood.s EndOFTowerOfBlood tests the area outside the
    // tower door every five seconds, and a hero who runs on crosses it in less.
    public class TowerSceneTests
    {
        readonly ITestOutputHelper output;

        public TowerSceneTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static PlaySession AfterLightstealer(bool original, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "blood"), LevelObjects.Load(fs, "blood", null));
            s.OriginalTowerSceneCheck = original;
            foreach (string f in new[] { "mj_BLOODMASTER_BANE", "gt_BLOOD_INTRO", "gt_BLOOD_DEAD_01", "gt_BLOOD_DEAD_03",
                "gt_BLOOD_DEAD_05", "gt_BLOOD_DEAD_07", "gt_BLOOD_DEAD_A1", "gt_BLOOD_DEAD_A3", "gt_BLOOD_DONE", "mj_DEFEAT_LIGHTSTEALER" })
                s.World.Flags.Set(f, 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            PersonControlTests.Settle(s, scripts);
            return s;
        }

        // The hero waits `wait` ticks inside the tower, comes out of its door and runs off at `heading`. Whether the
        // scene starts within ten seconds; `inArea`: the ticks he spent in the area.
        bool RunsIntoTheScene(bool original, int wait, float heading, float speed, out int inArea)
        {
            ScriptWorld scripts;
            PlaySession s = AfterLightstealer(original, out scripts);
            AreaRecord area = s.ScriptAreas().Find(r => r.Name == "NEAR_TOWER");
            s.Teleport(20992, 8000, 0);
            PersonControlTests.Play(s, scripts, wait);
            s.UseTeleMessage("m_BD_TOWER_IN");
            DoorSet.Activate(s, s.Doors.Find("dBLOOD_TOWER"), false);   // DeathOfLightstealer leaves it closed, unlocked
            s.Hero.Params.SpeedMultiplier = speed;
            inArea = 0;
            for (int i = 0; i < 600; i++)
            {
                ScriptBlock b = scripts.Engine.RunningBlock();
                if (b != null && b.Name == OriginalBugFixes.TowerSceneVig)
                    return true;
                if (area.Contains((int)s.Hero.X, (int)s.Hero.Y))
                    inArea++;
                // PlayerMover.WishDirection solved for the map direction of `heading`
                double dx = Math.Sin(heading), dy = Math.Cos(heading), c = Math.Cos(s.Camera.Yaw), n = Math.Sin(s.Camera.Yaw);
                MoveInput run = new MoveInput();
                run.Forward = (float)-(dx * n + dy * c);
                run.Right = (float)(dx * c - dy * n);
                run.Run = true;
                s.Tick(run, new CameraInput());
            }
            Assert.False(area.Contains((int)s.Hero.X, (int)s.Hero.Y), "still in the area, at " + s.Hero.X + "," + s.Hero.Y);
            return false;
        }

        // Speed 4 is the console's `speed 4`, which speeds up the hero but not the timers. (Sharp turns at that speed can
        // still miss the scene.)
        [GameDataTheory]
        [InlineData(1f, new[] { 0f, 0.5f, 0.8f, -1f })]
        [InlineData(4f, new[] { 0f, -0.5f })]
        public void ARunningHeroAlwaysMeetsTheScene(float speed, float[] headings)
        {
            int missed = 0, runs = 0;
            foreach (float heading in headings)
                for (int wait = 0; wait < 300; wait += 43)
                {
                    int ticks, ignored;
                    runs++;
                    bool met = RunsIntoTheScene(true, wait, heading, speed, out ticks);
                    if (!met) missed++;
                    bool fixedMet = RunsIntoTheScene(false, wait, heading, speed, out ignored);
                    output.WriteLine("speed " + speed + " heading " + heading + " wait " + wait + ": original " + met +
                        (met ? "" : " (" + ticks + " ticks in the area)") + ", fixed " + fixedMet);
                    Assert.True(fixedMet);
                }
            output.WriteLine("runs " + runs + ", missed by the original check " + missed);
            Assert.True(missed > 0);
        }

        [GameDataFact]
        public void OnlyTheShippedConditionIsPatched()
        {
            byte[] data = GameFileSystem.FromEnvironment().ReadAllBytes("data/script/blood.s");
            Assert.False(OriginalBugFixes.TowerSceneEveryHalfSecond(true, ScriptFile.Parse(data, "blood.s")));   // switch off
            Assert.False(OriginalBugFixes.TowerSceneEveryHalfSecond(false, ScriptFile.Parse(data, "blands.s")));
            ScriptFile shipped = ScriptFile.Parse(data, "blood.s"), f = ScriptFile.Parse(data, "blood.s");
            Assert.True(OriginalBugFixes.TowerSceneEveryHalfSecond(false, f));
            for (int i = 0; i < f.Blocks.Count; i++)
            {
                List<string> a = shipped.Blocks[i].Condition, b = f.Blocks[i].Condition;
                string before = a == null ? "" : string.Join(" ", a), after = b == null ? "" : string.Join(" ", b);
                if (f.Blocks[i].Name == OriginalBugFixes.TowerSceneVig)
                    Assert.Equal(before.Replace("FIVESEC", "HALFSEC"), after);
                else
                    Assert.Equal(before, after);
            }
            Assert.False(OriginalBugFixes.TowerSceneEveryHalfSecond(false, f));   // not patched twice
        }
    }
}
