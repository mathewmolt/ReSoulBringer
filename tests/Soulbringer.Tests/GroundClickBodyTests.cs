// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Click orders against characters' bodies and closed doors, the cases the headless autoplayer found
    public class GroundClickBodyTests
    {
        // Shadowguard docks: the hero at the spot where the autoplayer was stopped by SD_TOWNSFOLK_M3 (c1-sg-20),
        // ordered on to Delgar Dim's shop; the townsman stands on the straight line, 150 units ahead.
        const float HeroX = 10990, HeroY = 18085, GoalX = 11946, GoalY = 16761;

        static PlaySession StartShdock(bool secondPerson)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "shdock"), LevelObjects.Load(fs, "shdock", null));
            s.Hero.X = HeroX; s.Hero.Y = HeroY; s.Hero.Z = s.Ground.GroundHeight(HeroX, HeroY);
            float dx = GoalX - HeroX, dy = GoalY - HeroY, l = (float)Math.Sqrt(dx * dx + dy * dy);
            // chars.s: AddCharacter SD_TOWNSFOLK_M3 sbloodkin_citizenman3 / SD_TOWNSFOLK_F1 sbloodkin_citizenlady1
            Fighter m3 = s.Combat.Spawn("SD_TOWNSFOLK_M3", s.Combat.FindProfile("sbloodkin_citizenman3"),
                HeroX + dx / l * 150, HeroY + dy / l * 150, 0);
            m3.Ai = FighterAi.None;
            if (secondPerson)
            {
                // a person later in Combat.Npcs, far from the hero: its pair with the hero used to clear Hero.Blocked
                Fighter f1 = s.Combat.Spawn("SD_TOWNSFOLK_F1", s.Combat.FindProfile("sbloodkin_citizenlady1"),
                    HeroX - 1500, HeroY + 300, 0);
                f1.Ai = FighterAi.None;
            }
            Assert.True(PathPlanner.Clear(s.Collision, HeroX, HeroY, GoalX, GoalY, s.Hero.Params.Radius));
            Assert.True(s.GroundClick.Set(s, GoalX, GoalY, false));
            return s;
        }

        // Runs the session until the order ends or `seconds` pass; returns the ticks run.
        static int RunOrder(PlaySession s, float seconds)
        {
            int ticks = 0;
            while (s.GroundClick.Active && ticks < (int)(seconds / PlaySession.TickSeconds))
            {
                s.Tick(new MoveInput(), new CameraInput());
                ticks++;
            }
            return ticks;
        }

        // Remake REBUILD_ISSUES 3: the body rejected the hero's step, GroundClick replanned with the static planner
        // (which ignores bodies), got the same straight route and ended the order at the townsman.
        [GameDataFact]
        public void ClickOrderThroughAStandingPersonWalksRoundHim()
        {
            PlaySession s = StartShdock(false);
            RunOrder(s, 10);
            Assert.False(s.GroundClick.Active);
            Assert.True(s.GroundClick.Arrived, $"order ended at ({s.Hero.X:F0},{s.Hero.Y:F0}), not at the shop");
        }

        // Remake M3-B1: with a second person later in Combat.Npcs, its SeparateActors pair cleared Hero.Blocked
        // every tick, so GroundClick never saw the block: the hero stood in Walk at the townsman for ever.
        [GameDataFact]
        public void ClickOrderAgainstAnEarlierPersonInTheListDoesNotFreeze()
        {
            PlaySession s = StartShdock(true);
            RunOrder(s, 10);
            Assert.False(s.GroundClick.Active, $"frozen in {s.Hero.State} at ({s.Hero.X:F0},{s.Hero.Y:F0})");
            Assert.True(s.GroundClick.Arrived, $"order ended at ({s.Hero.X:F0},{s.Hero.Y:F0}), not at the shop");
        }

        // A person the hero cannot pass (the body closes the only way) still ends the order, as the original's path
        // builder gives up (ai_find_path_with_obstacle_list 0x1005f0f0): the hero never pushes against it for ever.
        [GameDataFact]
        public void ClickOrderIntoAPersonStandingOnTheGoalEnds()
        {
            PlaySession s = StartShdock(false);
            Fighter m3 = s.Combat.Find("SD_TOWNSFOLK_M3");
            s.GroundClick.Cancel();
            float gx = m3.Mover.X + 20, gy = m3.Mover.Y - 20;
            Assert.True(s.GroundClick.Set(s, gx, gy, false));
            int ticks = RunOrder(s, 10);
            Assert.False(s.GroundClick.Active);
            Assert.True(ticks < (int)(3 / PlaySession.TickSeconds), $"pushed for {ticks} ticks");
        }

        // c1-eriv-02 (autoplayer anomaly stuck dead_spot:eriv:55..57,17): the order to Allis at (15552,3456) ends at
        // once because the goal is inside her hut behind the closed door dallis (its footprint encloses the hut).
        // Original behaviour, not changed: a closed door is a body in ai.dll's grid (its footprint is cleared only
        // while open, ai 0x10003b70 / 0x10003b40 via game 0x48b424 / 0x48b0e4), so ai_task_plan_path_to_goal_cell
        // (ai 0x10020a40) finds no route and marks the task failed (+0x88 = 1) and the hero does not walk.
        [GameDataFact]
        public void ErivDockOrderIntoAllisHutBehindTheClosedDoorHasNoRoute()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            float r = s.Hero.Params.Radius;
            Door dallis = null;
            foreach (Door d in s.Doors.Doors)
                if (d.Name == "dallis") dallis = d;
            Assert.NotNull(dallis);
            Assert.True(dallis.BlocksMovement());
            foreach (float sx in new float[] { 14154, 14418, 14687 })
            {
                Assert.False(s.Collision.MovementOverlaps(sx, 4535, r));
                Assert.Null(PathPlanner.Plan(s.Collision, sx, 4535, 15552, 3456, r));
            }
            // without the doors' bodies the same order has a route: the closed door is the only obstacle
            CollisionWorld doors = s.Collision.Extra;
            s.Collision.Extra = null;
            Assert.NotNull(PathPlanner.Plan(s.Collision, 14154, 4535, 15552, 3456, r));
            s.Collision.Extra = doors;
        }
    }
}
