// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;

namespace Soulbringer.Tests
{
    // Held weapon frame, combat idle, Special clips, foot length and capture root motion (2026-10-22 fixes).
    public class AnimationFixTests
    {
        [Fact]
        public void WeaponFrameFollowsTheOriginalLayout()
        {
            HeldItemFrame f;
            // tip straight up from the base, up reference toward +x
            Assert.True(HeldItemFrame.Build(new Vec3(0, 80, 0), new Vec3(0, 0, 0), new Vec3(10, 5, 0), 5, 0, 0, out f));
            Assert.Equal(0, f.Origin.Y, 4);                 // weapons: grip (model origin) at point 30
            Assert.Equal(1, f.X.Y, 4);                      // model x along the blade
            Assert.Equal(-1, f.Z.X, 4);                     // model z away from the up reference
            Assert.Equal(1, Math.Abs(f.Y.Z), 4);            // model y to the side
            Assert.True(HeldItemFrame.Build(new Vec3(0, 80, 0), new Vec3(0, 0, 0), new Vec3(10, 5, 0), 1, 0, 0, out f));
            Assert.Equal(-HeldItemFrame.PullBack, f.Origin.Y, 4);   // other items hang 20 units behind the base
            Assert.Equal(1, f.Y.Y, 4);                      // model y along the limb
        }

        [GameDataFact]
        public void SpecialClipsLoadAndCombatIdleHolds()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            Assert.NotNull(lib.Special("MOAL1"));
            Assert.NotNull(lib.Special("RNMECA1"));
            Assert.NotNull(lib.Special("MOAH2"));
            Assert.Null(lib.Special("nosuchclip"));

            HeroAnimator a = new HeroAnimator(lib);
            PlayerMover m = new PlayerMover();
            a.Stance = "comb1";
            ClipRef draw = lib.Resolve("comb1", "draw", false);
            a.PlayAction(draw, -1, false);
            for (int i = 0; i < 400 && a.Busy(); i++)
                a.Tick(1 / 30f, m);
            Assert.False(a.Busy());
            for (int i = 0; i < 60; i++)
                a.Tick(1 / 30f, m);
            Assert.Same(draw, a.Player.Current);           // not the `norm direct` transition clip
            Assert.True(a.Player.Ended);
        }

        [GameDataFact]
        public void TransitionsKeepFootLength()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            AnimationPlayer p = new AnimationPlayer();
            p.Play(lib.Resolve("norm", "stopl", false), 0);
            p.Time = p.Current.FrameCount - 1;
            p.Play(lib.Resolve("run", "walkr", false), TransitionBlend.WalkLead);
            float[] o = new float[105], r = new float[105];
            for (int f = 0; f < p.Current.FrameCount; f += 3)
            {
                p.Time = f;
                p.SamplePose(o);
                AnimationPlayer.SampleRaw(p.Current, f, r);
                Assert.Equal(Len(r, 17, 19), Len(o, 17, 19), 2);
                Assert.Equal(Len(r, 18, 20), Len(o, 18, 20), 2);
            }
        }

        [GameDataFact]
        public void FerryJumpCaptureMovesTheActor()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            HeroAnimator a = new HeroAnimator(lib);
            PlayerMover m = new PlayerMover();
            ClipRef jump = lib.Special("MV1a3");
            a.Player.Play(jump, TransitionBlend.WalkLead);
            a.RootMotionClip = jump;
            for (int i = 0; i < 600 && !a.Player.Ended; i++)
                a.Tick(1 / 30f, m);
            Assert.InRange(m.Y, 220f, 235f);                // 228 units forward onto the jetty
            Assert.InRange(m.X, -20f, -10f);
        }

        static float Len(float[] p, int a, int b)
        {
            float x = p[b * 3] - p[a * 3], y = p[b * 3 + 1] - p[a * 3 + 1], z = p[b * 3 + 2] - p[a * 3 + 2];
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
