// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // shadow1.s TalkToCurt: `EngagePoint P pASSN_F_START 250`. From behind the bar or beside its end the straight line to
    // the point stops inside the counter (cells 5..9,172), and the hero stood on top of it (playtest 2026-12-14).
    public class CurtCounterTests
    {
        [GameDataTheory]
        [InlineData(2300, 43900)]   // behind the bar, by Curt
        [InlineData(2700, 44100)]   // beside its end
        [InlineData(2850, 44650)]   // from the inn door (beside its exit record)
        public void TalkingToCurtEndsInFrontOfTheCounter(float x, float y)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("shadow1", out scripts);
            s.Teleport(x, y, 0);
            PersonControlTests.Play(s, scripts, 10);
            scripts.Engine.ExecuteNow("EngagePoint P pASSN_F_START 250");
            PersonControlTests.Play(s, scripts, 900);
            InFront(s);
        }

        static void InFront(PlaySession s)
        {
            var p = s.FindPoint("pASSN_F_START");
            float dx = s.Hero.X - p.X, dy = s.Hero.Y - p.Y;
            Assert.True(s.Hero.Y > 173 * 256, "on the customers' side: " + s.Hero.X + "," + s.Hero.Y);
            Assert.Equal(1152, s.Ground.GroundHeight(s.Hero.X, s.Hero.Y), 1);   // the floor; the counter's top is 1328
            Assert.InRange(Math.Sqrt(dx * dx + dy * dy), 0, 250 + ScriptActor.ArriveDistance + 30);   // plus the last step
            Assert.False(s.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius - 1));
        }
    }
}
