// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // A DontGoFar filter over a wander (WanderNotFar, RestrictedWander*; docs/mechanics/person-control.md D). The thard
    // townspeople (`WanderNotFar THARD_BOD_1`: near 15 cells, far 5, so near > far) stood turning on the spot: the walk
    // home was made and dropped on alternate ticks (ai 0x1002b550 does the same), the wander drew a new path each time
    // it got the person back, and the person's heading went one turn step toward each goal per tick (playtest
    // 2026-12-06: THARD_BOD_1 in TurnInPlace from 60 s on). The original steers only at clip ends and keeps the
    // wander's path; the rebuild now picks the steering child once per step and the wander carries on along its path.
    public class WanderLeashTests
    {
        readonly ITestOutputHelper output;
        public WanderLeashTests(ITestOutputHelper output) { this.output = output; }

        class Track
        {
            public Fighter F;
            public FilterControl Filter;
            public MoveState Last;
            public int Flips, TurnTicks, TurnRun, TurnRunMax, AnchorTick, StillMax;
            public float Walked, MaxFromHome, LastX, LastY, AnchorX, AnchorY;
        }

        // Three game minutes in Thardolin docks: every WanderNotFar person walks about its post. Before: flips up to
        // 3968, THARD_BOD_1 104 s on end in TurnInPlace, 117 s within 64 units of one spot, 13792 units walked.
        [GameDataFact]
        public void ThardTownspeopleWanderInsteadOfTurningOnTheSpot()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("thard", out scripts);
            PersonControlTests.Settle(s, scripts);
            List<Track> ts = new List<Track>();
            foreach (Fighter f in s.Combat.Npcs)
            {
                FilterControl fc = f.Actor != null ? f.Actor.Control as FilterControl : null;
                if (fc == null || fc.Kind != FilterKind.DontGoFar || !(fc.Inner is WanderControl))
                    continue;
                Track t = new Track();
                t.F = f;
                t.Filter = fc;
                t.Last = f.Mover.State;
                t.LastX = t.AnchorX = f.Mover.X;
                t.LastY = t.AnchorY = f.Mover.Y;
                ts.Add(t);
            }
            Assert.True(ts.Count >= 10, "the docks' WanderNotFar people (THARD_MAD_MER_1..3, THARD_BOD_1..8)");
            const int ticks = 180 * 60;
            for (int i = 0; i < ticks; i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                foreach (Track t in ts)
                {
                    PlayerMover m = t.F.Mover;
                    if (m.State != t.Last)
                        t.Flips++;
                    t.Last = m.State;
                    bool turning = m.State == MoveState.TurnInPlace;
                    if (turning)
                        t.TurnTicks++;
                    t.TurnRun = turning ? t.TurnRun + 1 : 0;
                    t.TurnRunMax = Math.Max(t.TurnRunMax, t.TurnRun);
                    float dx = m.X - t.LastX, dy = m.Y - t.LastY;
                    t.Walked += (float)Math.Sqrt(dx * dx + dy * dy);
                    t.LastX = m.X;
                    t.LastY = m.Y;
                    float ax = m.X - t.AnchorX, ay = m.Y - t.AnchorY;
                    if (ax * ax + ay * ay > 64 * 64)
                    {
                        t.AnchorX = m.X;
                        t.AnchorY = m.Y;
                        t.AnchorTick = i;
                    }
                    t.StillMax = Math.Max(t.StillMax, i - t.AnchorTick);
                    float hx = m.X - t.Filter.X, hy = m.Y - t.Filter.Y;
                    t.MaxFromHome = Math.Max(t.MaxFromHome, (float)Math.Sqrt(hx * hx + hy * hy));
                }
            }
            foreach (Track t in ts)
                output.WriteLine(t.F.Name + " near/far " + t.Filter.Near + "/" + t.Filter.Far + ": flips " + t.Flips
                    + ", TurnInPlace " + t.TurnTicks + " ticks (longest " + t.TurnRunMax + "), longest within 64 units "
                    + t.StillMax + " ticks, walked " + (int)t.Walked + ", farthest " + (int)t.MaxFromHome);
            foreach (Track t in ts)
            {
                Assert.True(t.Flips < 1200, t.F.Name + " mover state flips " + t.Flips);
                Assert.True(t.TurnRunMax < 60, t.F.Name + " turned on the spot for " + t.TurnRunMax + " ticks on end");
                Assert.True(t.StillMax < 900, t.F.Name + " stayed near one spot for " + t.StillMax + " ticks");
                Assert.True(t.Walked > 30000, t.F.Name + " walked only " + t.Walked);
                // the leash holds: beyond Near the walk home steers every step
                Assert.True(t.MaxFromHome < t.Filter.Near + 500, t.F.Name + " went " + t.MaxFromHome + " from its post");
            }
        }

        // Beyond the threshold but inside Near the walk home exists on alternate ticks; the steering changes at most
        // once per step (a walk clip, >= 58 frames at rate <= 2: 0.24 s), not every tick.
        [GameDataFact]
        public void FlickeringWalkHomeSteersWholeSteps()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("thard", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter bod = s.Combat.Find("THARD_BOD_1");
            Assert.NotNull(bod);
            FilterControl fc = Assert.IsType<FilterControl>(bod.Actor.Control);
            Assert.True(fc.Near > fc.Far + 1100, "WanderNotFar's 2-word form: near 15 cells, far 5 (ai 0x10006ef0)");
            // where the playtest found him: 2561 from his post, beyond every threshold (far + rand(0..1100) <= 2380)
            bod.Mover.X = 21966;
            bod.Mover.Y = 20668;
            object owner = bod.Actor.TaskOwner;
            int changes = 0;
            const int ticks = 600;
            for (int i = 0; i < ticks; i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                if (bod.Actor.TaskOwner != owner)
                    changes++;
                owner = bod.Actor.TaskOwner;
            }
            output.WriteLine("steering changes in " + ticks + " ticks: " + changes);
            Assert.True(changes <= ticks / 14, "steering changed " + changes + " times");
            Assert.True(changes >= 2, "the walk home and the wander both steer");
        }

        // The wander keeps its path (ai +0x90; ai 0x10021600 draws a new one only once it is walked): after another
        // order had the person (the walk home), it carries on to the same end.
        [GameDataFact]
        public void WanderCarriesOnAlongItsPathAfterAnotherOrder()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter pat = s.Combat.Find("MG_PATA");
            Assert.NotNull(pat);
            ScriptActor a = ScriptWorld.ActorOf(pat);
            WanderControl wander = new WanderControl();
            a.SetControl(wander);
            PersonControlTests.Play(s, scripts, 30);
            Assert.Same(wander, a.TaskOwner);
            Assert.Equal(ScriptTask.Move, a.Task);
            float endX = a.TargetX, endY = a.TargetY;
            // another order takes the person for a moment
            object other = new object();
            a.TaskOwner = other;
            a.MoveTo(a.Mover.X + 200, a.Mover.Y, false, 0);
            PersonControlTests.Play(s, scripts, 1);
            Assert.Same(wander, a.TaskOwner);
            Assert.Equal(endX, a.TargetX);
            Assert.Equal(endY, a.TargetY);
        }

        // KeepPosition(D): back to the point once farther than 200, every time (ai 0x1002bc00: dist2 > 40000, a fixed
        // constant); the threshold used to become 200 + rand(0..1100) after the first walk back.
        [GameDataFact]
        public void KeepPositionThresholdStays200()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter pat = s.Combat.Find("MG_PATA");
            ScriptActor a = ScriptWorld.ActorOf(pat);
            FilterControl f = new FilterControl();
            f.Kind = FilterKind.KeepPosition;
            f.X = a.Mover.X;
            f.Y = a.Mover.Y;
            f.Near = FilterControl.KeepNear;
            f.Far = f.Threshold = FilterControl.KeepFar;
            DelayControl stand = new DelayControl();
            stand.Base = 1000;
            f.Inner = stand;
            a.SetControl(f);
            PersonControlTests.Play(s, scripts, 5);
            for (int round = 0; round < 3; round++)
            {
                pat.Mover.X = f.X + 400;
                int i = 0;
                for (; i < 1200 && (f.Home != null || i < 5); i++)
                    PersonControlTests.Play(s, scripts, 1);
                Assert.True(f.Home == null, "walked back to the point");
                Assert.Equal(FilterControl.KeepFar, f.Threshold);
            }
        }
    }
}
