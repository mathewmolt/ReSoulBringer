// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // `Engage who target dist` + `AddControl who ...`: the added order waits for the walk (Engage is a controller in the
    // slot +0x130, ai 0x10007f50; AddControl appends behind it, ai 0x1000a920). Playtest 2026-12-29: Renya never ran up to
    // Barthelago (faith FightBart) because AddControl MeleeAttack stopped her walk; she died 2900 units away.
    // Spec: docs/mechanics/person-control.md C.
    public class EngageQueueTests
    {
        readonly ITestOutputHelper output;

        public EngageQueueTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static float Distance(ScriptActor a, ScriptActor b)
        {
            float dx = a.Mover.X - b.Mover.X, dy = a.Mover.Y - b.Mover.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static PlaySession Faith(out ScriptWorld scripts, out ScriptActor renya, out ScriptActor barth)
        {
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            scripts.Engine.ExecuteNow("PlaceC BARTH pELRIC_FAITH_STONE");
            scripts.Engine.ExecuteNow("PlaceC RENYA pHAMMER_V_RATS");
            renya = scripts.Actor("RENYA");
            barth = scripts.Actor("BARTH");
            Assert.NotNull(renya);
            Assert.NotNull(barth);
            return s;
        }

        // Ticks until the walk is over; the attack must not have begun before that.
        static int WalkOut(PlaySession s, ScriptWorld scripts, ScriptActor a)
        {
            int ticks = 0;
            while (ticks < 60 * 40 && a.Task == ScriptTask.Move)
            {
                Assert.False(a.Fighter.FightsPeople, "MeleeAttack waits for the walk");
                PersonControlTests.Play(s, scripts, 1);
                ticks++;
            }
            return ticks;
        }

        [GameDataFact]
        public void RenyaRunsUpToBarthelagoAndThenAttacks()
        {
            ScriptWorld scripts;
            ScriptActor renya, barth;
            PlaySession s = Faith(out scripts, out renya, out barth);
            Assert.True(Distance(renya, barth) > 2500);
            scripts.Engine.ExecuteNow("Engage RENYA BARTH 750");
            scripts.Engine.ExecuteNow("AddControl RENYA MeleeAttack");
            int ticks = WalkOut(s, scripts, renya);
            output.WriteLine("walked " + ticks + " ticks, " + (int)Distance(renya, barth) + " from him");
            Assert.InRange(Distance(renya, barth), 0, 750 + 32);
            PersonControlTests.Play(s, scripts, 60);
            Assert.True(renya.Fighter.FightsPeople, "MeleeAttack runs after the walk");
        }

        // A save made while she runs keeps both orders (ControlRecord): the load walks on, then attacks.
        [GameDataFact]
        public void ASaveDuringTheWalkKeepsTheWalkAndTheAttack()
        {
            ScriptWorld scripts;
            ScriptActor renya, barth;
            PlaySession s = Faith(out scripts, out renya, out barth);
            scripts.Engine.ExecuteNow("Engage RENYA BARTH 750");
            scripts.Engine.ExecuteNow("AddControl RENYA MeleeAttack");
            PersonControlTests.Play(s, scripts, 60);
            ControlRecord r = renya.SaveControl();
            Assert.NotNull(r);
            Assert.Equal(2, r.Lines.Count);
            Assert.Equal("Engage", r.Lines[0].Words[0]);
            scripts.RestoreControl(renya.Fighter, r);
            float before = Distance(renya, barth);
            Assert.True(before > 1500);
            PersonControlTests.Play(s, scripts, 2);
            Assert.Equal(ScriptTask.Move, renya.Task);
            WalkOut(s, scripts, renya);
            Assert.InRange(Distance(renya, barth), 0, 800);
            PersonControlTests.Play(s, scripts, 60);
            Assert.True(renya.Fighter.FightsPeople);
        }

        // The hero keeps a finished controller in his slot; Engage replaces it all the same (shadow1 TalkToCandice).
        [GameDataFact]
        public void TheHeroWalksUpBeforeAnAddedTurn()
        {
            ScriptWorld scripts;
            ScriptActor renya, barth;
            PlaySession s = Faith(out scripts, out renya, out barth);
            s.Teleport(barth.Mover.X + 700, barth.Mover.Y, 0);
            scripts.Engine.ExecuteNow("PlayerControl off");
            scripts.Engine.ExecuteNow("LookAtTurn P BARTH");
            PersonControlTests.Play(s, scripts, 120);
            ScriptActor p = scripts.Hero;
            Assert.True(p.Control != null && p.ControlDone);
            scripts.Engine.ExecuteNow("Engage P BARTH 300");
            scripts.Engine.ExecuteNow("AddControl P LookAtTurn BARTH");
            Assert.Equal(ScriptTask.Move, p.Task);
            PersonControlTests.Play(s, scripts, 60 * 10);
            Assert.InRange(Distance(p, barth), 0, 310);
            Assert.False(p.Busy());
        }

        // StopC and a new direct order still end the walk at once and leave nothing queued.
        [GameDataFact]
        public void ANewDirectOrderReplacesTheWalkAndWhatWaitsBehindIt()
        {
            ScriptWorld scripts;
            ScriptActor renya, barth;
            PlaySession s = Faith(out scripts, out renya, out barth);
            scripts.Engine.ExecuteNow("Engage RENYA BARTH 750");
            scripts.Engine.ExecuteNow("AddControl RENYA MeleeAttack");
            PersonControlTests.Play(s, scripts, 30);
            scripts.Engine.ExecuteNow("StopC RENYA");
            float x = renya.Mover.X, y = renya.Mover.Y;
            PersonControlTests.Play(s, scripts, 60);
            Assert.NotEqual(ScriptTask.Move, renya.Task);
            Assert.False(renya.Fighter.FightsPeople);
            Assert.InRange(Math.Abs(renya.Mover.X - x) + Math.Abs(renya.Mover.Y - y), 0, 60);
            scripts.Engine.ExecuteNow("AddControl RENYA MeleeAttack");   // nothing to wait for: at once
            PersonControlTests.Play(s, scripts, 2);
            Assert.True(renya.Fighter.FightsPeople);
        }

        // The same pair elsewhere: the revenant camp's gate guards and Bishop Mortan's skeletons come within their
        // distance of the hero before they fight.
        [GameDataTheory]
        [InlineData("revcamp", "CAMP_REV_1", 1500, 2400)]
        [InlineData("stemple", "SB_SKEL_1", 1024, 1900)]
        public void GuardsComeToTheHeroFirst(string level, string name, int within, int start)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter(level, out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            Fighter f = s.Combat.Find(name);
            Assert.NotNull(f);
            f.Frozen = false;
            f.CannotBeHit = false;
            s.Teleport(f.Mover.X + start, f.Mover.Y, 0);
            s.Collision = new Soulbringer.Physics.CollisionWorld();
            scripts.Engine.ExecuteNow("Engage " + name + " P " + within);
            scripts.Engine.ExecuteNow("AddControl " + name + " AttackDemo2");
            ScriptActor a = scripts.Actor(name);
            Assert.Equal(ScriptTask.Move, a.Task);
            int ticks = 0;
            while (ticks < 60 * 40 && a.Task == ScriptTask.Move)
            {
                PersonControlTests.Play(s, scripts, 1);
                ticks++;
            }
            float d = Distance(a, scripts.Hero);
            output.WriteLine(name + " stopped after " + ticks + " ticks, " + (int)d + " from the hero");
            Assert.InRange(d, 0, within + 32);
            PersonControlTests.Play(s, scripts, 60);
            Assert.True(f.Hostile);
        }
    }
}
