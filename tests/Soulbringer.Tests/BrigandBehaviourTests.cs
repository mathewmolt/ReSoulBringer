// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Brigands of the Western Moors (emoors.s trade squads) and the Diamond Iron Mines (diamond.s DRBrig06/07/15).
    public class BrigandBehaviourTests
    {
        readonly ITestOutputHelper output;
        public BrigandBehaviourTests(ITestOutputHelper output) { this.output = output; }

        // The road from the trade route midpoint to the High Rock Pass exit (~31000 units) is beyond the grid
        // search's window; the pathfind vertex graph gives the route (ai_nav_plan_path_to_goal over pathfind.tyy).
        [GameDataFact]
        public void LongGoToUsesThePathfindGraph()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("emoors", out scripts, "mj_HEX_COMPASS");
            float r = CombatSystem.BodyRadius;
            Assert.Null(PathPlanner.Plan(s.Collision, 15044, 28585, 1261, 56335, r));
            List<float[]> route = PathPlanner.PlanOnGraph(s.Collision, scripts.Graph(), 15044, 28585, 1261, 56335, r);
            Assert.NotNull(route);
            output.WriteLine(string.Join(" ", route.ConvertAll(p => (int)p[0] + "," + (int)p[1])));
            float[] end = route[route.Count - 1];
            Assert.Equal(1261f, end[0]);
            Assert.Equal(56335f, end[1]);
            float px = 15044, py = 28585;
            foreach (float[] p in route)
            {
                Assert.True(PathPlanner.Clear(s.Collision, px, py, p[0], p[1], r), "leg to " + p[0] + "," + p[1] + " is clear");
                px = p[0];
                py = p[1];
            }
        }

        // A graph leg the grid cannot refine is rejected, never appended through the obstacle; a leg to a blocked
        // intermediate vertex that the grid stops short of is rejected too.
        [Fact]
        public void BlockedGraphLegIsRejected()
        {
            CollisionWorld world = new CollisionWorld();
            world.MinX = world.MinY = 0;
            world.MaxX = world.MaxY = 20000;
            // a wall right across the map: no way from x < 9000 to x > 11000
            world.AddPolygon(new float[] { 9000, -100, 11000, -100, 11000, 20100, 9000, 20100 });
            List<float[]> route = new List<float[]>();
            float px = 5000, py = 5000;
            Assert.False(PathPlanner.AppendLeg(world, route, ref px, ref py, new float[] { 15000, 5000 }, 40, false));
            Assert.Empty(route);
            Assert.Equal(5000f, px);
            // a vertex inside a pillar: the grid stops short, the vertex is not appended
            CollisionWorld pillar = new CollisionWorld();
            pillar.MinX = pillar.MinY = 0;
            pillar.MaxX = pillar.MaxY = 20000;
            pillar.AddCircle(8000, 5000, 100);
            route.Clear();
            px = 5000; py = 5000;
            Assert.False(PathPlanner.AppendLeg(pillar, route, ref px, ref py, new float[] { 8000, 5000 }, 40, false));
            Assert.Empty(route);
            // a clear leg is appended as is
            Assert.True(PathPlanner.AppendLeg(pillar, route, ref px, ref py, new float[] { 5000, 9000 }, 40, false));
            Assert.Single(route);
        }

        // emoors NewOrdersA_SQUAD / NewOrdersB_SQUAD: the trade squads walk the road to the mine pickup, back to the
        // High Rock Pass exit, leave the map (stage 16, RemoveC) and come back (stage 1). Before, the guards' walk
        // from the road midpoint to the pass had no route and stuck on a hill, so the grunts stood at the pass
        // entrance waiting for them forever (stage 15).
        [GameDataFact]
        public void TradeSquadsRoamTheRoad()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("emoors", out scripts, "mj_HEX_COMPASS");
            PersonControlTests.Settle(s, scripts);
            s.Teleport(30000, 30000, 0);
            bool aOff = false, bOff = false, aBack = false, bBack = false;
            for (int i = 0; i < 60 * 60 * 10 && !(aBack && bBack); i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                short a = s.World.Flags.Get("gt_A_SQUAD_STAGE"), b = s.World.Flags.Get("gt_B_SQUAD_STAGE");
                if (a == 16) aOff = true;
                if (b == 16) bOff = true;
                if (aOff && a == 1) aBack = true;
                if (bOff && b == 1) bBack = true;
            }
            foreach (Fighter f in s.Combat.Npcs)
                if (f.Name.Contains("SQUAD"))
                    output.WriteLine(f.Name + " at " + (int)f.Mover.X + "," + (int)f.Mover.Y + " " + (f.Actor == null || f.Actor.Control == null ? "-" : f.Actor.Control.Describe()));
            Assert.True(aOff && aBack, "A squad left by the pass and came back");
            Assert.True(bOff && bBack, "B squad left by the pass and came back");
        }

        // SetScriptFlagControl creates the flag with value 0 (flags_add via ai's tag node, 0x533ca0); an existing
        // flag keeps its value.
        [GameDataFact]
        public void ScriptFlagControlAddsTheFlagWithZero()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("diamond", out scripts, "mj_HEX_COMPASS");
            FlagControl.Raise(scripts, "gd_TEST_FLAG");
            Assert.True(s.World.Flags.Has("gd_TEST_FLAG"));
            Assert.Equal(0, s.World.Flags.Get("gd_TEST_FLAG"));
            s.World.Flags.Set("gd_TEST_FLAG", 1);
            FlagControl.Raise(scripts, "gd_TEST_FLAG");
            Assert.Equal(1, s.World.Flags.Get("gd_TEST_FLAG"));
        }

        // diamond.s: DI_BRIG_06 / 07 / 15 patrol and on sight SetScriptFlagControl gd_DI_BRIG_nn_ATTACK; the vignette
        // DRBrignn (`gd_DI_BRIG_nn_ATTACK=0`) then AttackDemo2s them. With the flag set to 1 they never attacked.
        [GameDataFact]
        public void DiamondPatrolBrigandsAttackOnSight()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("diamond", out scripts, "mj_HEX_COMPASS");
            PersonControlTests.Settle(s, scripts);
            foreach (string name in new[] { "DI_BRIG_06", "DI_BRIG_07", "DI_BRIG_15" })
            {
                Fighter f = s.Combat.Find(name);
                Assert.NotNull(f);
                Assert.False(f.Good);
                s.Teleport(f.Mover.X + 400, f.Mover.Y, 0);
                for (int i = 0; i < 180 && !(f.Actor.Control is AttackControl); i++)
                    PersonControlTests.Play(s, scripts, 1);
                output.WriteLine(name + " " + f.Actor.Control.Describe() + " flag=" + s.World.Flags.Get("gd_" + name + "_ATTACK"));
                Assert.IsType<AttackControl>(f.Actor.Control);
                Assert.Equal(1, s.World.Flags.Get("gd_" + name + "_ATTACK"));
                s.Teleport(100, 100, 0);
                PersonControlTests.Play(s, scripts, 2);
            }
        }
    }
}
