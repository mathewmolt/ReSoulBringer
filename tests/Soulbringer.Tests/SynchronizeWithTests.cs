// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // SynchronizeWith person partner: a person waits until its partner has come to its own SynchronizeWith for it; then
    // both go on. Seen in the original on 2026-12-30 (faith): MG_PATA stood still for the whole walk of the hero.
    // Spec: docs/mechanics/person-control.md C.
    public class SynchronizeWithTests
    {
        readonly ITestOutputHelper output;

        public SynchronizeWithTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [GameDataFact]
        public void OneWaitsForTheOthersWalk()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            scripts.Engine.ExecuteNow("PlayerControl off");
            s.Teleport(11186, 29408, 0);
            ScriptActor guard = scripts.Actor("MG_PATA"), p = scripts.Actor("P");
            Assert.NotNull(guard);
            scripts.Engine.ExecuteNow("EngagePoint P MG_PATA 1000");
            scripts.Engine.ExecuteNow("AddControl P SynchronizeWith MG_PATA");
            scripts.Engine.ExecuteNow("AddControl P Capture cM_POINT");
            scripts.Engine.ExecuteNow("SynchronizeWith MG_PATA P");
            scripts.Engine.ExecuteNow("AddControl MG_PATA Capture cM_POINT");
            int ticks = 0;
            for (; ticks < 60 * 40 && guard.Task != ScriptTask.Capture; ticks++)
            {
                Assert.True(guard.Busy());
                PersonControlTests.Play(s, scripts, 1);
            }
            output.WriteLine("waited " + ticks + " ticks");
            Assert.InRange(ticks, 120, 60 * 40 - 1);
            PersonControlTests.Play(s, scripts, 2);
            Assert.Equal(ScriptTask.Capture, p.Task);
        }

        // mine.s AsmodeusSpeaks with 100 ore: in each round P tosses (cM_TOSS_GENTLE) and ASMODEUS holds out the hand
        // (cM_OBJ_ACCEPT_1H1) three times. The clips differ in length (93 and 174 ticks here); every pair starts together.
        [GameDataFact]
        public void TossAndAcceptStartTogether()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("mine", out scripts, "gt_ASMODEUS_INTRO");
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            for (int i = 0; i < 100; i++)
                scripts.Engine.ExecuteNow("AwardOb P diingot ore");
            ScriptActor asmodeus = scripts.Actor("ASMODEUS"), p = scripts.Actor("P");
            Assert.NotNull(asmodeus);
            s.Teleport(asmodeus.Mover.X + 300, asmodeus.Mover.Y, 0);
            int tosses = 0, accepts = 0, apart = 0, ticks = 0;
            bool tossing = false, accepting = false;
            for (; ticks < 60 * 180 && !s.World.Flags.Has("xp_ASMODEUS_100_ORE") && !(tosses > 0 && !scripts.Engine.Busy()); ticks++)
            {
                PersonControlTests.Play(s, scripts, 1);
                bool t = p.Capture != null && p.Task == ScriptTask.Capture && p.Capture == scripts.CaptureClip("cM_TOSS_GENTLE");
                bool a = asmodeus.Task == ScriptTask.Capture && asmodeus.Capture == scripts.CaptureClip("cM_OBJ_ACCEPT_1H1");
                if (t && !tossing) tosses++;
                if (a && !accepting) accepts++;
                tossing = t;
                accepting = a;
                if (tosses != accepts)
                    apart++;
            }
            output.WriteLine(tosses + " tosses, " + accepts + " accepts, " + ticks + " ticks, apart " + apart);
            Assert.True(tosses >= 9);
            Assert.Equal(tosses, accepts);
            Assert.InRange(apart, 0, tosses * 2);
            Assert.False(scripts.Engine.Busy());
        }
    }
}
