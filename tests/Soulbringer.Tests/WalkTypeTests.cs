// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // SetWalkType person run|walk. Measured in the original on 2026-12-30 (faith): after `run` an EngagePoint of the hero
    // and a Wander of another person cover 780..890 units a second, after `walk` and without the command 380..450.
    // Spec: docs/mechanics/person-control.md C.
    public class WalkTypeTests
    {
        readonly ITestOutputHelper output;

        public WalkTypeTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static PlaySession Faith(out ScriptWorld scripts)
        {
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            scripts.Engine.ExecuteNow("PlaceC RENYA pHAMMER_V_RATS");
            return s;
        }

        // Units per real second, from the second half second of the walk on.
        static float Speed(PlaySession s, ScriptWorld scripts, ScriptActor a)
        {
            PersonControlTests.Play(s, scripts, 30);
            float way = 0;
            for (int i = 0; i < 60; i++)
            {
                float x = a.Mover.X, y = a.Mover.Y;
                PersonControlTests.Play(s, scripts, 1);
                way += (float)Math.Sqrt((a.Mover.X - x) * (a.Mover.X - x) + (a.Mover.Y - y) * (a.Mover.Y - y));
            }
            return way / (60 * PlaySession.TickSeconds);
        }

        [GameDataFact]
        public void EngagePointEngageAndWanderGoByIt()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(out scripts);
            ScriptActor renya = scripts.Actor("RENYA");
            scripts.Engine.ExecuteNow("PlaceC BARTH pELRIC_FAITH_STONE");
            foreach (string order in new[] { "EngagePoint RENYA pELRIC_FAITH_STONE 200", "Engage RENYA BARTH 200", "Wander RENYA" })
            {
                float[] speed = new float[3];
                string[] types = { null, "run", "walk" };
                for (int i = 0; i < 3; i++)
                {
                    scripts.Engine.ExecuteNow("PlaceC RENYA pHAMMER_V_RATS");
                    if (types[i] != null)
                        scripts.Engine.ExecuteNow("SetWalkType RENYA " + types[i]);
                    scripts.Engine.ExecuteNow(order);
                    speed[i] = Speed(s, scripts, renya);
                }
                output.WriteLine(order + ": " + string.Join(" / ", speed));
                Assert.InRange(speed[0], 100, 600);
                Assert.True(speed[1] > speed[0] * 1.4f, order + " runs");
                Assert.True(speed[2] < speed[1] / 1.4f, order + " walks again");
            }
        }

        [GameDataFact]
        public void TheHeroRunsToThePersonAndHisOwnStepsEndIt()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(out scripts);
            ScriptActor renya = scripts.Actor("RENYA");
            s.Teleport(renya.Mover.X + 3000, renya.Mover.Y, 0);
            scripts.Engine.ExecuteNow("SetWalkType P run");
            scripts.Engine.ExecuteNow("Engage P RENYA 400");
            ScriptActor p = scripts.Hero;
            Assert.True(p.Run && p.Runs);
            s.Tick(new Soulbringer.Actors.MoveInput { Forward = 1 }, new Soulbringer.Camera.CameraInput());
            Assert.False(p.Runs);
        }

        // MoveC carries its own way of walking (none = walk) and leaves it behind. was: ai 0x10004730, 0x10020470
        [GameDataFact]
        public void MoveCBringsItsOwn()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(out scripts);
            ScriptActor renya = scripts.Actor("RENYA");
            scripts.Engine.ExecuteNow("SetWalkType RENYA run");
            scripts.Engine.ExecuteNow("MoveC RENYA pELRIC_FAITH_STONE");
            PersonControlTests.Play(s, scripts, 2);
            Assert.False(renya.Run);
            scripts.Engine.ExecuteNow("EngagePoint RENYA pELRIC_FAITH_STONE 200");
            PersonControlTests.Play(s, scripts, 2);
            Assert.False(renya.Run);
            scripts.Engine.ExecuteNow("MoveC RENYA pELRIC_FAITH_STONE run");
            PersonControlTests.Play(s, scripts, 2);
            Assert.True(renya.Run);
            scripts.Engine.ExecuteNow("AttackDemo2 RENYA");
            PersonControlTests.Play(s, scripts, 2);
            Assert.False(renya.Runs, "a fight sets it back");
        }

        // MoveC_1tel: the optional last word (diamond.s: the freed farmers run home); nothing left over from another walk.
        [GameDataFact]
        public void TheWalkThroughATeleportTakesItsLastWord()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(out scripts);
            ScriptActor renya = scripts.Actor("RENYA");
            foreach (bool run in new[] { true, false })
            {
                scripts.Engine.ExecuteNow("MoveC_1tel RENYA FS_ELRIC_1 pALLIS_IN_HALL" + (run ? " run" : ""));
                Assert.Equal(run, renya.Run);
                scripts.Engine.ExecuteNow("StopC RENYA");
                scripts.Engine.ExecuteNow("AddControl RENYA MoveC_1tel FS_ELRIC_1 pALLIS_IN_HALL" + (run ? " run" : ""));
                PersonControlTests.Play(s, scripts, 2);
                Assert.Equal(run, renya.Run);
                scripts.Engine.ExecuteNow("StopC RENYA");
            }
        }

        [GameDataFact]
        public void ASaveKeepsIt()
        {
            ScriptWorld scripts;
            Faith(out scripts);
            ScriptActor renya = scripts.Actor("RENYA");
            Assert.Equal(0, ScriptWorld.PersonFlags(renya.Fighter));
            scripts.Engine.ExecuteNow("SetWalkType RENYA run");
            int flags = ScriptWorld.PersonFlags(renya.Fighter);
            Assert.Equal(PersonPose.Runs, flags);
            scripts.Engine.ExecuteNow("SetWalkType RENYA walk");
            ScriptWorld.SetPersonFlags(renya.Fighter, flags);
            Assert.True(renya.Runs);
            ScriptWorld.SetPersonFlags(renya.Fighter, 0);
            Assert.False(renya.Runs);
        }
    }
}
