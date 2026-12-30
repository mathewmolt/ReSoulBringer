// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Map;
using Soulbringer.Maths;
using Soulbringer.Physics;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Test vectors of docs/mechanics/animation.md A12 (player part), movement.md B6 and camera.md B7.
    public class PlayTests
    {
        [Fact]
        public void TransitionWeightUpperBody()
        {
            Assert.Equal(57f / 58f, TransitionBlend.Weight(-1, 0, 58, 0, 0, 10, 40), 5);
            Assert.Equal(29f / 58f, TransitionBlend.Weight(-1, 28, 58, 0, 0, 10, 40), 5);
            Assert.Equal(0f, TransitionBlend.Weight(-1, 57, 58, 0, 0, 10, 40), 5);
        }

        [Fact]
        public void TransitionWeightFoot()
        {
            // Dend = 166.95, L = 50, lead = 40, at the frame where D = 83.5: l = min(83.5/50, 83.5/166.95) = 0.5.
            Assert.Equal(0.5f, TransitionBlend.Weight(1, 20, 58, 83.5f, 166.95f, 50, 40), 3);
            // Planted foot (Dend = 0), L = 30 <= lead: the offset is carried for the whole clip.
            Assert.Equal(1f, TransitionBlend.Weight(0, 0, 58, 0, 0, 30, 40));
            Assert.Equal(1f, TransitionBlend.Weight(0, 57, 58, 0, 0, 30, 40));
        }

        [Fact]
        public void PointClasses()
        {
            Assert.Equal(0, TransitionBlend.PointClass(20));
            Assert.Equal(1, TransitionBlend.PointClass(19));
            Assert.Equal(2, TransitionBlend.PointClass(28));
            Assert.Equal(3, TransitionBlend.PointClass(11));
            Assert.Equal(-1, TransitionBlend.PointClass(4));
        }

        [Fact]
        public void GroundFitClamps()
        {
            Assert.Equal(30f, GroundFit.Lift(0, 500, 0, 1));
            Assert.Equal(-15f, GroundFit.Lift(2, -100, 0, 1));
            Assert.Equal(12f, GroundFit.Lift(1, 112, 100, 1));
            Assert.Equal(0f, GroundFit.Lift(-1, 500, 0, 1));
        }

        class Ends : IAnimationEvents
        {
            public int Steps;
            public int Ended;
            public void Footstep(AnimationPlayer p, int foot) { Steps++; }
            public void ClipEnded(AnimationPlayer p) { Ended++; }
        }

        [GameDataFact]
        public void PlayheadAdvancesTwoFramesPerTickAndCarries()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            ClipRef walkr = lib.Resolve("norm", "walkr", false);
            Assert.Equal(58, walkr.FrameCount);
            AnimationPlayer p = new AnimationPlayer();
            p.Play(walkr, 0);
            p.WalkType = true;
            Ends ev = new Ends();
            for (int i = 0; i < 28; i++)
                p.Advance(1f / 60f, ev);
            Assert.Equal(56f, p.Time, 3);
            Assert.Equal(0, ev.Ended);
            // The step ends after 28.5 ticks; with no next clip the last frame is held.
            p.Advance(1f / 60f, ev);
            Assert.Equal(1, ev.Ended);
            Assert.Equal(1, ev.Steps);
            Assert.True(p.Ended);
            Assert.Equal(57, p.Frame());
        }

        [GameDataFact]
        public void ChainedClipCarriesLeftoverTime()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            AnimationPlayer p = new AnimationPlayer();
            p.Play(lib.Resolve("norm", "walkr", false), 0);
            Chain ev = new Chain();
            ev.Next = lib.Resolve("norm", "walkr", true);
            for (int i = 0; i < 29; i++)
                p.Advance(1f / 60f, ev);
            Assert.Same(ev.Next, p.Current);
            Assert.Equal(1f, p.Time, 3);   // 58 frames of time - 57 played: 1 frame into the next clip
            Assert.True(p.Blend.Active);
        }

        class Chain : IAnimationEvents
        {
            public ClipRef Next;
            public void Footstep(AnimationPlayer p, int foot) { }
            public void ClipEnded(AnimationPlayer p) { if (p.Current != Next) p.Play(Next, TransitionBlend.WalkLead); }
        }

        [GameDataFact]
        public void LibraryFlipsThroughDerive()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            // RUN Derive.txt: walkr=<flip>walkl.
            ClipRef r = lib.Resolve("run", "walkr", false);
            int last = (r.FrameCount - 1) * 3;
            Assert.Equal(225.79f, r.Clip.Root[last], 1);
            Assert.Equal(-2.26656f, r.Clip.Root[last + 2], 3);
            ClipRef l = lib.Resolve("run", "walkl", false);
            // Foot tracks swap with the mirror.
            Assert.Equal(l.Feet.Get(0, 49), r.Feet.Get(1, 49));
            Assert.Same(l.Clip, lib.Resolve("run", "walkr", true).Clip);
        }

        [Fact]
        public void WishDirectionFollowsCameraYaw()
        {
            float x, y;
            MoveInput w = new MoveInput(); w.Forward = 1;
            MoveInput d = new MoveInput(); d.Right = 1;
            PlayerMover.WishDirection(w, 0, out x, out y);
            Assert.Equal(0f, x, 4); Assert.Equal(-1f, y, 4);
            PlayerMover.WishDirection(d, 0, out x, out y);
            Assert.Equal(1f, x, 4); Assert.Equal(0f, y, 4);
            PlayerMover.WishDirection(w, (float)Math.PI / 2, out x, out y);
            Assert.Equal(-1f, x, 4); Assert.Equal(0f, y, 4);
            PlayerMover.WishDirection(d, (float)Math.PI / 2, out x, out y);
            Assert.Equal(0f, x, 4); Assert.Equal(-1f, y, 4);
            PlayerMover.WishDirection(w, (float)Math.PI, out x, out y);
            Assert.Equal(0f, x, 4); Assert.Equal(1f, y, 4);
            MoveInput wd = new MoveInput(); wd.Forward = 1; wd.Right = 1;
            PlayerMover.WishDirection(wd, 0, out x, out y);
            Assert.Equal(0.7071f, x, 3); Assert.Equal(-0.7071f, y, 3);
        }

        [Fact]
        public void MoverAcceleratesToWalkSpeed()
        {
            PlayerMover m = new PlayerMover();
            m.Params.WalkSpeed = 150;
            m.X = 1000;
            m.Y = 1000;
            m.Heading = (float)Math.PI / 2;   // facing +x
            MoveInput w = new MoveInput(); w.Forward = 1;
            int reached = -1;
            for (int i = 0; i < 60; i++)
            {
                m.Tick(1f / 60f, w, -(float)Math.PI / 2, null, null);   // camera facing +x
                if (reached < 0 && m.Speed >= 150)
                    reached = i + 1;
            }
            Assert.Equal(18, reached);
            Assert.InRange(m.X, 1125f, 1130f);
            Assert.Equal(1000f, m.Y, 2);
            Assert.Equal(MoveState.Walk, m.State);
        }

        [Fact]
        public void SlidesAlongAWall()
        {
            CollisionWorld w = new CollisionWorld();
            w.AddPolygon(new float[] { 1100, 0, 2000, 0, 2000, 3000, 1100, 3000 });
            float x = 1000, y = 1000;
            w.MoveAndSlide(ref x, ref y, 32, 200, 100);
            Assert.InRange(x, 1067f, 1068.01f);
            Assert.Equal(1100f, y, 2);
        }

        static MapFile FlatMap(int size)
        {
            MapFile m = new MapFile();
            m.Width = size;
            m.Height = size;
            m.Cells = new MapCell[size * size];
            for (int i = 0; i < m.Cells.Length; i++)
                m.Cells[i] = new MapCell();
            return m;
        }

        [Fact]
        public void HeightVectors()
        {
            MapFile m = FlatMap(4);
            m.At(1, 0).Height = 256;
            m.At(1, 1).Height = 256;
            Assert.Equal(128, TerrainHeight.HeightAt(m, null, 128, 64));
            MapFile n = FlatMap(4);
            n.At(0, 0).Flags = MapCellFlags.AltDiagonal;
            n.At(0, 1).Height = 512;
            n.At(1, 1).Height = 512;
            Assert.Equal(256, TerrainHeight.HeightAt(n, null, 0, 128));
            // Feature: shape 1 (north strip), extent 64, offset 300 on a cell at 100.
            MapFile f = FlatMap(4);
            f.At(0, 0).Height = 100;
            f.At(0, 0).FeatureMask = 1;
            MapCellFeature feat = new MapCellFeature();
            feat.Shape = FeatureShape.StripNorth;
            feat.ExtentY = 64;
            feat.VertexHeight[0] = 300;
            MapCellFeature[] fs = { feat };
            Assert.Equal(400, TerrainHeight.HeightAt(f, fs, 100, 10));
            Assert.NotEqual(400, TerrainHeight.HeightAt(f, fs, 100, 100));
        }

        [Fact]
        public void FollowCameraDefault()
        {
            FollowCamera c = new FollowCamera();
            c.SnapTo(new Vec3(5000, 5000, 300), 0, null);
            Assert.Equal(5000f, c.Eye.X, 1);
            Assert.Equal(7048f, c.Eye.Y, 0);
            Assert.Equal(1400f, c.Eye.Z, 0);
            Assert.Equal(400f, c.Target.Z, 3);
        }

        [Fact]
        public void FollowCameraYawRampKeepsDistance()
        {
            FollowCamera c = new FollowCamera();
            c.SnapTo(new Vec3(5000, 5000, 300), 0, null);
            CameraInput turn = new CameraInput();
            turn.YawDelta = -(float)Math.PI / 2 / CameraSettings.Sensitivity;   // goal yaw += pi/2
            CameraInput none = new CameraInput();
            for (int i = 0; i < 36; i++)
            {
                c.Tick(1f / 600f, i == 0 ? turn : none, new Vec3(5000, 5000, 300), null);
                float dx = c.Eye.X - c.Target.X, dy = c.Eye.Y - c.Target.Y, dz = c.Eye.Z - c.Target.Z;
                Assert.Equal(2279.1f, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz), 0);
            }
            Assert.Equal(0.993f, c.Yaw, 2);   // after 0.06 s: (1 - 1/e) pi/2
        }

        [Fact]
        public void MouseRightDecreasesYaw()
        {
            FollowCamera c = new FollowCamera();
            c.SnapTo(new Vec3(0, 0, 0), 0, null);
            CameraInput i = new CameraInput();
            i.YawDelta = 100;
            c.Tick(1f / 60f, i, new Vec3(0, 0, 0), null);
            Assert.Equal(-0.4f, c.GoalYaw, 4);
        }

        [Fact]
        public void TargetSmoothingIsFrameRateIndependent()
        {
            float[] rates = { 30, 60, 144 };
            foreach (float r in rates)
            {
                FollowCamera c = new FollowCamera();
                c.SnapTo(new Vec3(0, 0, 0), 0, null);
                int n = (int)Math.Round(0.134f * r);
                for (int i = 0; i < n; i++)
                    c.Tick(0.134f / n, new CameraInput(), new Vec3(1000, 0, 0), null);
                Assert.Equal(632.1f, c.Target.X, 0);
            }
        }
    }
}
