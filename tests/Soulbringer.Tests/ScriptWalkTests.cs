// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Scripted walks (MoveC, MoveCDir, EngagePoint, Engage) end on arrival. The original's go-to task has no time limit
    // (ai 0x10020890 / 0x10020d30 / 0x10020470: a blocked path is replanned every 3 s + rand(1) for as long as the
    // task runs; it fails only when ai 0x10020a40 cannot plan at all). The rebuild gives up only on a walk that has
    // not moved ScriptActor.StuckProgress units in ScriptActor.StuckSeconds. Playtest 2026-12-06: every walk ended
    // after 20 s however well it went, so Madrigal's rats stopped beside MG_PATA (the guard captain then turned on
    // the hero) and Laen stopped short of the Mire Pits' third fight.
    public class ScriptWalkTests
    {
        readonly ITestOutputHelper output;

        public ScriptWalkTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        const float Dt = 1.0f / 40;

        // Drives a bare actor's walk; the mover goes `speed` units per second along the walk's input.
        static float Walk(ScriptActor a, float speed, float maxSeconds)
        {
            float t = 0;
            while (a.Task == ScriptTask.Move && t < maxSeconds)
            {
                MoveInput m = a.Drive(Dt);
                a.Mover.X += m.Right * speed * Dt;
                a.Mover.Y -= m.Forward * speed * Dt;
                t += Dt;
            }
            return t;
        }

        [Fact]
        public void ALongWalkThatKeepsMovingIsNeverCutShort()
        {
            ScriptActor a = new ScriptActor { Mover = new PlayerMover() };
            a.MoveTo(20000, 0, false, 0);
            float t = Walk(a, 150, 300);
            Assert.Equal(ScriptTask.None, a.Task);
            Assert.True(t > 3 * ScriptActor.StuckSeconds, "a 133 s walk");
            Assert.InRange(a.Mover.X, 20000 - ScriptActor.ArriveDistance - 5, 20000 + 5);
        }

        [Fact]
        public void AWalkThatCannotMoveGivesUpAfterStuckSeconds()
        {
            ScriptActor a = new ScriptActor { Mover = new PlayerMover() };
            a.MoveTo(20000, 0, false, 0);
            float t = Walk(a, 0, 300);
            Assert.Equal(ScriptTask.None, a.Task);
            Assert.InRange(t, ScriptActor.StuckSeconds, ScriptActor.StuckSeconds + 0.1f);
        }

        // Pressed against something, jittering back and forth: no headway, so it gives up all the same.
        [Fact]
        public void AWalkThatJittersInPlaceGivesUp()
        {
            ScriptActor a = new ScriptActor { Mover = new PlayerMover() };
            a.MoveTo(20000, 0, false, 0);
            float t = 0;
            int tick = 0;
            while (a.Task == ScriptTask.Move && t < 300)
            {
                a.Drive(Dt);
                a.Mover.X = (tick++ / 20) % 2 == 0 ? 0 : ScriptActor.StuckProgress * 0.5f;
                t += Dt;
            }
            Assert.Equal(ScriptTask.None, a.Task);
            Assert.InRange(t, ScriptActor.StuckSeconds, ScriptActor.StuckSeconds + 0.1f);
        }

        // Two walks taking turns without headway (a DontGoFar walk home and a wander path pulling the other way, each
        // re-aiming the walk every step): the re-aimed walk keeps its headway clock, so it still gives up.
        [Fact]
        public void WalksReAimedInPlaceStillGiveUp()
        {
            ScriptActor a = new ScriptActor { Mover = new PlayerMover() };
            float t = 0;
            int tick = 0;
            a.MoveTo(20000, 0, false, 0);
            while (a.Task == ScriptTask.Move && t < 300)
            {
                if (tick % 16 == 0)
                    a.MoveTo((tick / 16) % 2 == 0 ? -20000 : 20000, 0, false, 0);
                MoveInput m = a.Drive(Dt);
                a.Mover.X += m.Right * 150 * Dt;
                t += Dt;
                tick++;
            }
            Assert.Equal(ScriptTask.None, a.Task);
            Assert.InRange(t, ScriptActor.StuckSeconds, ScriptActor.StuckSeconds + 0.1f);
            // a walk started from standing gets a fresh clock
            a.MoveTo(20000, 0, false, 0);
            a.Drive(Dt);
            Assert.Equal(ScriptTask.Move, a.Task);
        }

        // Madrigal's rat siege (faith.s StartBartsAssault / MoreRats): a rat from pRAT_4 walks about 9000 units to
        // within 1000 of pELRIC_BY_HALL, some 30 s of game time, and only then fights (AddControl MeleeAttackBLands).
        [GameDataFact]
        public void SiegeRatsWalkAllTheWayToTheTownHall()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            scripts.Engine.ExecuteNow("PlaceC RAT_4 pRAT_4");
            scripts.Engine.ExecuteNow("EngagePoint RAT_4 pELRIC_BY_HALL 1000");
            ScriptActor rat = scripts.Actor("RAT_4");
            Assert.NotNull(rat);
            float hx, hy, hh;
            Assert.True(scripts.WhereIs("pELRIC_BY_HALL", out hx, out hy, out hh));
            int ticks = 0;
            while (ticks < 60 * 90 && rat.Task == ScriptTask.Move)
            {
                PersonControlTests.Play(s, scripts, 1);
                ticks++;
            }
            float d = (float)Math.Sqrt((rat.Mover.X - hx) * (rat.Mover.X - hx) + (rat.Mover.Y - hy) * (rat.Mover.Y - hy));
            output.WriteLine("RAT_4 stopped after " + ticks + " ticks at " + (int)rat.Mover.X + "," + (int)rat.Mover.Y + ", " + (int)d + " from the hall point");
            Assert.True(ticks * PlaySession.TickSeconds * PlaySession.GameTimeScale > ScriptActor.StuckSeconds, "a walk longer than the old 20 s limit");
            Assert.InRange(d, 0, 1000 + 64);
        }

        // Mire Pits (mires2.s): Laen leads through five fights. Each Death_0n sends him on (DelayControl LAEN 2 3 +
        // AddControl LAEN MoveC pL0n) into the next fight area, where Fight_0n+1 (INAREA-LAEN-F0n+1) starts it. With
        // the five undead already dead (the player killed MIRE_EVIL_03 before Laen came) each Death follows its Fight at
        // once, so the chain runs through every leg; pL01 -> pL02 into F03 is about 6900 units.
        [GameDataFact]
        public void LaenLeadsThroughAllFiveMirePitFights()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("mires2", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            for (int i = 1; i <= 5; i++)
            {
                Fighter evil = s.Combat.Find("MIRE_EVIL_0" + i);
                Assert.NotNull(evil);
                s.Combat.Damage(evil, evil.Hp + 1, null);
            }
            ScriptActor laen = scripts.Actor("LAEN");
            Assert.NotNull(laen);
            float px, py, ph;
            Assert.True(scripts.WhereIs("pL05", out px, out py, out ph));
            int ticks = 0;
            bool there = false;
            while (ticks < 60 * 240 && !there)
            {
                PersonControlTests.Play(s, scripts, 1);
                ticks++;
                there = s.World.Flags.Get("gt_MIRESPIT_FIGHT_05") == 2 && laen.Task != ScriptTask.Move
                    && Math.Abs(laen.Mover.X - px) < 100 && Math.Abs(laen.Mover.Y - py) < 100;
            }
            output.WriteLine("Laen at " + (int)laen.Mover.X + "," + (int)laen.Mover.Y + " after " + ticks + " ticks");
            for (int i = 1; i <= 5; i++)
                Assert.Equal(2, s.World.Flags.Get("gt_MIRESPIT_FIGHT_0" + i));
            Assert.True(there, "Laen stands at pL05");
        }
    }
}
