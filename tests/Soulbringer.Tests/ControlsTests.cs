// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Atmosphere;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The original's camera keys (numpad 2/8/4/6, Z), the F2/F3 brightness and the camera yaw on level entry
    // (docs/mechanics/camera.md A4/A7, docs/mechanics/hud.md "Keys").
    public class ControlsTests
    {
        const float Tick = PlaySession.TickSeconds;

        [Fact]
        public void NumpadTurnsAtTheOriginalRate()
        {
            FollowCamera c = new FollowCamera();
            // numpad 4: +0.16 rad per 30 ms frame (W/40 px at 6.4 rad per screen width), so 0.0889 per 1/60 s tick
            Assert.False(c.ApplyKeys(new CameraInput { TurnLeft = true }, 0, Tick));
            Assert.Equal(0.16f * Tick / 0.03f, c.GoalYaw, 5);
            c.GoalYaw = 0;
            c.ApplyKeys(new CameraInput { TurnRight = true }, 0, 0.03f);
            Assert.Equal(-0.16f, c.GoalYaw, 5);
            // one second held: 5.33 rad
            c.GoalYaw = 0;
            for (int i = 0; i < 60; i++)
                c.ApplyKeys(new CameraInput { TurnLeft = true }, 0, Tick);
            Assert.Equal(0.16f / 0.03f, c.GoalYaw, 3);
        }

        [Fact]
        public void NumpadSnapsInFrontAndBehind()
        {
            FollowCamera c = new FollowCamera();
            c.Yaw = 0.2f;
            c.ApplyKeys(new CameraInput { Front = true }, 1.0f, Tick);
            Assert.Equal(1.0f, c.GoalYaw, 5);
            c.ApplyKeys(new CameraInput { Behind = true }, 1.0f, Tick);
            Assert.Equal(0, PlayerMover.AngleDiff(c.GoalYaw, 1.0f + 3.1412598f), 5);
            // the shortest way from the current yaw
            Assert.True(Math.Abs(c.GoalYaw - c.Yaw) <= Math.PI);
            // numpad 2 wins over numpad 8 (the original's else-if order)
            c.ApplyKeys(new CameraInput { Behind = true, Front = true }, 0, Tick);
            Assert.Equal(0, PlayerMover.AngleDiff(c.GoalYaw, 3.1412598f), 5);
        }

        [Fact]
        public void ZoomOnlyWhileNoNumpadKeyIsHeld()
        {
            FollowCamera c = new FollowCamera();
            Assert.True(c.ApplyKeys(new CameraInput { ZoomHeld = true }, 0, Tick));
            Assert.False(c.ApplyKeys(new CameraInput { ZoomHeld = true, TurnLeft = true }, 0, Tick));
            Assert.False(c.ApplyKeys(new CameraInput(), 0, Tick));
            Assert.Equal(CameraSettings.ZoomedFactor, c.ZoomGoal(true));
        }

        [Fact]
        public void GammaStepsByTenWithoutAnUpperLimit()
        {
            DisplayGamma g = new DisplayGamma();
            Assert.Equal(100, g.Percent);
            Assert.Equal(1.0f, g.Scale);
            Assert.True(g.Update(Tick, true, false));            // a fresh press acts at once
            Assert.Equal(90, g.Percent);
            g.Update(0.03f, true, false);                        // then every 30 ms held
            Assert.Equal(80, g.Percent);
            g.Update(0, false, false);
            for (int i = 0; i < 12; i++)
            {
                g.Update(0.03f, true, false);
            }
            // below 0 the percent keeps going, the factor stays 0 (black)
            Assert.Equal(-40, g.Percent);
            Assert.Equal(0.0f, g.Scale);
            g.Update(0, false, false);
            g.Update(0.03f, false, false);
            for (int i = 0; i < 40; i++)
                g.Update(0.03f, false, true);
            Assert.Equal(360, g.Percent);
            Assert.Equal(3.6f, g.Scale, 4);
            // both keys cancel
            g.Update(0, false, false);
            Assert.False(g.Update(0.03f, true, true));
            Assert.Equal(360, g.Percent);
        }

        [Fact]
        public void EntryYawIsBesideTheHerosFront()
        {
            Assert.Equal(1.0f + 0.62825197f, FollowCamera.EntryYaw(1.0f, 16384, true), 5);
            Assert.Equal(1.0f - 0.62825197f, FollowCamera.EntryYaw(1.0f, 16383, true), 5);
            Assert.Equal(-0.62825197f, FollowCamera.EntryYaw(0, 0, true), 5);
        }

        // NF-029: straight behind the hero, whatever the random side.
        [Fact]
        public void EntryYawIsStraightBehindTheHeroByDefault()
        {
            float pi = (float)Math.PI;
            Assert.Equal(1.0f + pi, FollowCamera.EntryYaw(1.0f, 16384, false), 5);
            Assert.Equal(1.0f + pi, FollowCamera.EntryYaw(1.0f, 16383, false), 5);
            Assert.Equal(0, PlayerMover.AngleDiff(FollowCamera.EntryYaw(2.0f, 5, false), 2.0f + pi), 5);
        }

        static PlaySession Start(string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            return PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
        }

        // eriv's start point, the faith gate (a door transition to another level) and an m_ teleport inside the level:
        // each settles the camera at EntryYaw (straight behind; original: heading +- 0.628) by the next rand() draw, with no smoothing.
        [GameDataFact]
        public void LevelEntryDoorAndTeleportPlaceTheCameraAsTheOriginal()
        {
            CrtRandom rand = new CrtRandom(1);
            PlaySession s = Start("eriv");
            float want = FollowCamera.EntryYaw(s.Hero.Heading, rand.Next());
            Assert.Equal(0, PlayerMover.AngleDiff(s.Camera.Yaw, want), 4);
            float off = FollowCamera.OriginalEntryCamera ? (float)Math.PI - 0.62825197f : (float)Math.PI;
            Assert.Equal(off, Math.Abs(PlayerMover.AngleDiff(s.Camera.Yaw, s.Hero.Heading)), 4);

            // the faith gate (InteractionTests.WalkingThroughTheOpenGateRequestsFaith)
            s.Doors.Find("deriv_faith").State = Soulbringer.Interaction.DoorState.Open;
            s.Doors.Find("deriv_faith").Progress = 0;
            s.Teleport(8800, 21120, 4.71189f);
            rand.Next();
            s.Tick(new MoveInput(), new CameraInput());
            Assert.Equal("faith", s.PendingLevel);
            s.EnterPendingLevel(GameFileSystem.FromEnvironment());
            Assert.Equal("faith", s.Level.Directory);
            want = FollowCamera.EntryYaw(s.Hero.Heading, rand.Next());
            Assert.Equal(0, PlayerMover.AngleDiff(s.Camera.Yaw, want), 4);

            // an m_ teleport to one of faith's points
            PointRecord p = s.Level.Points[0];
            s.UseTeleMessage("m_" + p.Name);
            Assert.Equal(p.Angle, s.Hero.Heading, 4);
            want = FollowCamera.EntryYaw(p.Angle, rand.Next());
            Assert.Equal(0, PlayerMover.AngleDiff(s.Camera.Yaw, want), 4);
            Assert.Equal(0, PlayerMover.AngleDiff(s.Camera.GoalYaw, want), 4);
        }
    }
}
