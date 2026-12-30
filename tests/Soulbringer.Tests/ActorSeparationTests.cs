// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Play;
using Xunit;

namespace Soulbringer.Tests
{
    // Character against character (docs/mechanics/movement.md A7b).
    public class ActorSeparationTests
    {
        static PlayerMover At(float x, float y)
        {
            PlayerMover m = new PlayerMover();
            m.X = x;
            m.Y = y;
            return m;
        }

        [Fact]
        public void StepIntoOtherIsRejected()
        {
            PlayerMover a = At(0, 0), b = At(100, 0);
            a.X = 50;   // a stepped from 0 to 50: 50 apart < 64
            Assert.True(PlaySession.SeparateActors(a, 0, 0, b, 100, 0, null));
            Assert.Equal(0, a.X);
            Assert.Equal(100, b.X);
            Assert.True(a.Blocked);
        }

        [Fact]
        public void StepAwayIsAllowed()
        {
            PlayerMover a = At(0, 0), b = At(100, 0);
            Assert.False(PlaySession.SeparateActors(a, 0, 0, b, 100, 0, null));
            Assert.Equal(0, a.X);
        }

        [Fact]
        public void MergedActorsArePushedApart()
        {
            PlayerMover a = At(10, 10), b = At(10, 10);
            PlaySession.SeparateActors(a, 10, 10, b, 10, 10, null);
            float d = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            Assert.True(d >= a.Params.Radius + b.Params.Radius - 0.01f);
        }

        // Remake M3-B1: a later pair (here with a person far away) must not clear the block an earlier one set, or
        // GroundClick never sees it and the hero pushes against the body for ever.
        [Fact]
        public void LaterPairDoesNotClearTheBlock()
        {
            PlayerMover a = At(0, 0), b = At(100, 0), c = At(5000, 0);
            a.X = 50;
            Assert.True(PlaySession.SeparateActors(b, 100, 0, a, 0, 0, null));
            Assert.True(a.Blocked);
            Assert.False(PlaySession.SeparateActors(c, 5000, 0, a, 0, 0, null));
            Assert.True(a.Blocked);
        }

        // Only the mover whose step was rejected is blocked, not the one standing still.
        [Fact]
        public void OnlyTheRejectedMoverIsBlocked()
        {
            PlayerMover a = At(0, 0), b = At(100, 0);
            b.X = 50;
            Assert.True(PlaySession.SeparateActors(a, 0, 0, b, 100, 0, null));
            Assert.True(b.Blocked);
            Assert.False(a.Blocked);
        }

        // The block belongs to one step: the mover's next tick starts unblocked.
        [Fact]
        public void NextTickClearsTheBlock()
        {
            PlayerMover a = At(0, 0), b = At(100, 0);
            a.X = 50;
            PlaySession.SeparateActors(a, 0, 0, b, 100, 0, null);
            Assert.True(a.Blocked);
            a.Tick(1.0f / 60, new MoveInput(), 0, null, null);
            Assert.False(a.Blocked);
        }
    }
}
