// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class DoorCollisionTests
    {
        [Theory]
        [InlineData(DoorState.Open, false)]
        [InlineData(DoorState.Opening, false)]
        [InlineData(DoorState.Closed, true)]
        [InlineData(DoorState.Locked, true)]
        [InlineData(DoorState.Closing, true)]
        [InlineData(DoorState.Locking, true)]
        public void OriginalFootprintLifetime(DoorState state, bool blocks)
        {
            Door d = new Door(); d.State = state;
            Assert.Equal(blocks, d.BlocksMovement());
            d.Flags = Door.NoAnimationFlag;
            Assert.True(d.BlocksMovement());
        }

        [Fact]
        public void FlaggedLockedDoorOnlyNotifiesScripts()
        {
            Door d = new Door(); d.State = DoorState.Locked; d.Flags = Door.NoAnimationFlag;
            Assert.Equal(DoorResult.Nothing, DoorSet.Activate(d, false));
            Assert.Equal(DoorState.Locked, d.State);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BothMovementPathsStopAtClosedDoor(bool click)
        {
            CollisionWorld w = new CollisionWorld();
            w.Extra = new CollisionWorld();
            w.Extra.AddPolygon(new float[] { 200, 0, 220, 0, 220, 1000, 200, 1000 });
            PlayerMover hero = new PlayerMover(); hero.X = 100; hero.Y = 500;
            hero.Heading = (float)Math.PI / 2;
            MoveInput m = new MoveInput(); m.Right = 1; m.RejectCollision = click;
            Assert.False(PathPlanner.Clear(w, 100, 500, 400, 500, hero.Params.Radius));
            for (int i = 0; i < 120; i++) hero.Tick(1.0f / 60, m, 0, w, null);
            Assert.True(hero.X <= 200 - hero.Params.Radius);
        }

        [GameDataFact]
        public void KingsBarrowOpenGrateIsPassableAndCannotBeToggled()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelObjects objects = LevelObjects.Load(fs, "barrowin", null);
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "barrowin"), objects);
            Door grate = s.Doors.Find("dgargos");
            Assert.NotNull(grate);
            Assert.Equal(0, grate.Flags);
            // barrowin.s SETUP uses IDoorOpen dGARGOS; use the same instant script path.
            s.SetDoorsByName("dgargos", DoorState.Open);
            Assert.Equal(DoorResult.Nothing, DoorSet.Activate(grate, false));
            Assert.Equal(DoorState.Open, grate.State);
            ObjectPlacement p = objects.Placements[grate.Placements[0]];
            Assert.False(s.Collision.Extra.Overlaps(p.X, p.Y, s.Hero.Params.Radius));
            s.Hero.X = p.X - 232; s.Hero.Y = p.Y - 160;
            s.Hero.Heading = 0;
            MoveInput m = new MoveInput(); m.Forward = -1;
            for (int i = 0; i < 80; i++)
                s.Hero.Tick(1.0f / 60, m, 0, s.Collision, s.Ground);
            Assert.True(s.Hero.Y > p.Y + 100, "Keyboard walk must cross dgargos: " + s.Hero.Y);
            s.SetDoorsByName("dgargos", DoorState.Closed);
            s.Hero.X = p.X - 232; s.Hero.Y = p.Y - 160; s.Hero.Speed = 0;
            m.RejectCollision = true;
            for (int i = 0; i < 80; i++)
                s.Hero.Tick(1.0f / 60, m, 0, s.Collision, s.Ground);
            Assert.True(s.Hero.Y < p.Y - s.Hero.Params.Radius, "Click walk must stop at closed dgargos");
        }

        [Theory]
        [InlineData(DoorState.Opening)]
        [InlineData(DoorState.Closing)]
        [InlineData(DoorState.Locking)]
        public void PlayerCannotReverseMovingDoors(DoorState state)
        {
            Door d = new Door(); d.State = state;
            Assert.Equal(DoorResult.Nothing, DoorSet.Activate(d, false));
            Assert.Equal(state, d.State);
        }
    }
}
