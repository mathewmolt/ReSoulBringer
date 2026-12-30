// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    public class KrakenTests
    {
        // TENTACLE NORM Info.txt order tmot3..tmot12: their frame counts in the shipped data.
        static readonly int[] Frames = { 241, 241, 241, 241, 241, 141, 141, 241, 121, 241 };

        static KrakenController New()
        {
            return new KrakenController(Frames);
        }

        [Fact]
        public void CooldownMatchesController()
        {
            Assert.Equal(14, KrakenController.Cooldown(0, 1000));
            Assert.Equal(11, KrakenController.Cooldown(6, 1000));
            Assert.Equal(8, KrakenController.Cooldown(11, 1000));
            Assert.Equal(5, KrakenController.Cooldown(16, 1000));
            Assert.Equal(2, KrakenController.Cooldown(16, 600));
        }

        [Fact]
        public void CoiledRequestsByDistance()
        {
            KrakenController k = New();
            int s, c;
            CrtRandom r = new CrtRandom(1);
            Assert.Equal(KrakenState.Spread, k.PickRequest(0, 1000, true, true, 0, r, out s, out c));
            Assert.Equal(KrakenState.Coiled, k.PickRequest(0, 2000, true, true, 0, r, out s, out c));
            Assert.Equal(KrakenState.Strike, k.PickRequest(0, 300, true, true, 0, r, out s, out c));
            Assert.InRange(s, 0, 7);
            Assert.Contains(c, new int[] { 0, 1, 2, 3, 4 });
            Assert.Equal(KrakenState.Dying, k.PickRequest(0, 1000, true, false, 0, r, out s, out c));
        }

        [Fact]
        public void StrikeDrawsAiRandOnlyWhenClose()
        {
            KrakenController k = New();
            int s, c;
            CrtRandom r = new CrtRandom(1), same = new CrtRandom(1);
            k.PickRequest(0, 1000, true, true, 0, r, out s, out c);   // no draw
            k.PickRequest(0, 300, true, true, 0, r, out s, out c);    // one draw (ai_rand_scaled_float)
            same.Next();
            Assert.Equal(same.Next(), r.Next());
        }

        [Fact]
        public void SpreadRequestsAndCast()
        {
            KrakenController k = New();
            k.State = KrakenState.Spread;
            int s, c;
            CrtRandom r = new CrtRandom(1);
            Assert.Equal(KrakenState.Coiled, k.PickRequest(0, 2300, true, true, 100, r, out s, out c));
            Assert.Equal(KrakenState.Coiled, k.PickRequest(0, 720, true, true, 100, r, out s, out c));
            Assert.Equal(KrakenState.Ring, k.PickRequest(0, 900, true, true, 100, r, out s, out c));
            k.LastRing = 100;
            Assert.Equal(KrakenState.Sweep, k.PickRequest(0, 900, true, true, 100, r, out s, out c));
            k.LastSweep = 100;
            Assert.Equal(KrakenState.Ripple, k.PickRequest(0, 900, true, true, 100, r, out s, out c));
            Assert.Equal(KrakenState.Ripple, k.PickRequest(0, 1700, true, true, 100, r, out s, out c));
            Assert.True(k.TryCast(900, true, true, 100));
            Assert.False(k.TryCast(900, true, true, 105));
            Assert.True(k.TryCast(900, true, true, 115));
            Assert.False(k.TryCast(1700, true, true, 200)); // far and no hits yet
            k.State = KrakenState.Coil;
            Assert.False(k.TryCast(900, true, true, 300));
        }

        [Fact]
        public void ClipTableFollowsTheState()
        {
            Assert.Equal(5, KrakenController.ClipIndex(KrakenState.Coiled, 0, 0, 3));    // tmot8
            Assert.Equal(5, KrakenController.ClipIndex(KrakenState.Unfurl, 0, 0, 3));
            Assert.Equal(9, KrakenController.ClipIndex(KrakenState.Sweep, 0, 0, 3));     // tmot12
            Assert.Equal(8, KrakenController.ClipIndex(KrakenState.Ripple, 0, 0, 3));    // tmot11
            Assert.Equal(7, KrakenController.ClipIndex(KrakenState.Ring, 0, 0, 3));      // tmot10
            Assert.Equal(6, KrakenController.ClipIndex(KrakenState.Dying, 0, 0, 3));     // tmot9
            Assert.Equal(6, KrakenController.ClipIndex(KrakenState.Spit, 0, 0, 3));
            Assert.Equal(4, KrakenController.ClipIndex(KrakenState.Strike, 3, 4, 3));    // the struck one: its choice
            Assert.Equal(0, KrakenController.ClipIndex(KrakenState.Strike, 3, 4, 2));    // the rest: tmot3
        }

        [Fact]
        public void UnfurlsThenRestsSpread()
        {
            KrakenController k = New();
            k.Step(KrakenState.Spread, 0, 0, 0.5f, 1);
            Assert.Equal(KrakenState.Unfurl, k.State);
            Assert.Equal(60, k.TentacleFrame(0));
            k.Step(KrakenState.Spread, 0, 0, 1.0f, 2);
            Assert.Equal(KrakenState.Spread, k.State);
            Assert.Equal(0, k.Timer);
            Assert.Equal(140, k.TentacleFrame(5));    // tmot8's last frame: laid out
            // too close or too far: coil back (tmot8 backwards) and rest coiled
            k.Step(KrakenState.Coiled, 0, 0, 0.25f, 3);
            Assert.Equal(KrakenState.Coil, k.State);
            Assert.Equal(141 - 30 - 1, k.TentacleFrame(2));
            k.Step(KrakenState.Coiled, 0, 0, 2.0f, 4);
            Assert.Equal(KrakenState.Coiled, k.State);
            Assert.Equal(0, k.TentacleFrame(2));
        }

        [Fact]
        public void SweepIsStaggeredAndRecordsTheClock()
        {
            KrakenController k = New();
            k.State = KrakenState.Spread;
            k.Step(KrakenState.Sweep, 0, 0, 0.5f, 42);
            Assert.Equal(KrakenState.Sweep, k.State);
            Assert.Equal(42, k.LastSweep);
            Assert.Equal(60, k.TentacleFrame(0));
            Assert.Equal(40, k.TentacleFrame(1));
            Assert.Equal(20, k.TentacleFrame(2));
            Assert.Equal(0, k.TentacleFrame(3));
            Assert.Equal(241 + 140, k.Duration());
        }

        [Fact]
        public void RippleRunsInTheOriginalOrder()
        {
            KrakenController k = New();
            k.State = KrakenState.Ripple;
            k.Timer = 120;
            Assert.Equal(120, k.TentacleFrame(0));   // order 0 4 1 5 2 6 3 7, 50 frames apart
            Assert.Equal(70, k.TentacleFrame(2));
            Assert.Equal(0, k.TentacleFrame(1));
            k.Timer = 300;
            Assert.Equal(120, k.TentacleFrame(0));   // clamped to tmot11's last frame
            Assert.Equal(100, k.TentacleFrame(1));
        }

        [Fact]
        public void StrikeSlamsAtFrame110AndTheNeighboursFollowLess()
        {
            KrakenController k = New();
            k.Step(KrakenState.Strike, 2, 4, 0.875f, 1);          // 105 frames
            Assert.Equal(KrakenState.Strike, k.State);
            Assert.Empty(k.Events);
            k.Step(KrakenState.Coiled, 0, 0, 0.125f, 1);          // 120: past the slam at 110
            Assert.Single(k.Events);
            Assert.Equal(KrakenEventKind.Strike, k.Events[0].Kind);
            Assert.Equal(2, k.Events[0].Tentacle);
            Assert.Equal(120, k.TentacleFrame(2));
            Assert.Equal(4, k.ClipIndex(2));
            Assert.Equal(57, k.TentacleFrame(1));   // (int)(120 / 2.1)
            Assert.Equal(57, k.TentacleFrame(3));
            Assert.Equal(40, k.TentacleFrame(0));   // 120 / 3
            Assert.Equal(40, k.TentacleFrame(4));
            Assert.Equal(30, k.TentacleFrame(5));   // 120 / 4
            Assert.Equal(30, k.TentacleFrame(7));
            Assert.Equal(24, k.TentacleFrame(6));   // 120 / 5, the opposite one
            k.Step(KrakenState.Coiled, 0, 0, 0.25f, 1);           // 150: past half, the neighbours come back
            Assert.Equal(150, k.TentacleFrame(2));
            Assert.Equal(42, k.TentacleFrame(1));   // (int)((241 - 150 - 1) / 2.1)
            k.Step(KrakenState.Coiled, 0, 0, 1.0f, 1);            // 270 >= 241: back to rest
            Assert.Equal(KrakenState.Coiled, k.State);
        }

        [Fact]
        public void RingsSpitAndDeath()
        {
            KrakenController k = New();
            k.State = KrakenState.Spread;
            k.Step(KrakenState.Ring, 0, 0, 1.0f, 7);
            Assert.Equal(3, k.Events.Count);
            Assert.Equal(1000.0, k.Events[0].RingDistance);
            Assert.Equal(0.22, k.Events[1].RingAngle);
            Assert.Equal(1200.0, k.Events[2].RingDistance);
            Assert.Equal(7, k.LastRing);

            k = New();
            k.State = KrakenState.Spread;
            k.Step(KrakenState.Spit, 0, 0, 0.5f, 9);
            Assert.Single(k.Events);
            Assert.Equal(KrakenEventKind.Spit, k.Events[0].Kind);

            k = New();
            k.State = KrakenState.Spread;
            k.Step(KrakenState.Dying, 0, 0, 0.25f, 1);
            Assert.False(k.Settled());
            for (int i = 0; i < 10; i++)
                k.Step(KrakenState.Dying, 0, 0, 0.25f, 1);
            Assert.Equal(KrakenState.Dying, k.State);
            Assert.True(k.Settled());
            Assert.Equal(60, k.TentacleFrame(0));
            Assert.Equal(6, k.ClipIndex(0));
        }

        [Fact]
        public void ARequestIsUsedOnce()
        {
            KrakenController k = New();
            k.State = KrakenState.Spread;
            k.Step(KrakenState.Ring, 0, 0, 2.125f, 1);   // 255 frames: the ring (241) ends inside this tick
            // back at rest with the request consumed (it became Spread when the ring started)
            Assert.Equal(KrakenState.Spread, k.State);
            Assert.Equal(0, k.Timer);
            k.Step(KrakenState.Ring, 0, 0, 0.125f, 2);   // the next tick's request starts it again
            Assert.Equal(KrakenState.Ring, k.State);
            Assert.Equal(15, k.Timer);
        }

        [Fact]
        public void AngleConstantsAreAiDlls()
        {
            Assert.Equal(0.78531495, ScriptWorld.KrakenTentacleStep);
            Assert.Equal(0.0f, KrakenController.NormalizeSigned(KrakenController.AiTwoPi));
            Assert.InRange(KrakenController.NormalizeSigned(4.0f), -2.29f, -2.28f);
        }
    }
}
