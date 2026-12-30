// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;

namespace Soulbringer.Tests
{
    // A person out of the camera view radius snaps to a new clip (no transition offset): the Madrigal north gate
    // captain placed far from the camera kept the stop clip's splayed feet through every guard-stand capture
    // (vigmcap MHRa1..3, .rft travel 0, so foot offsets up to the 40-unit lead are never consumed).
    // was: ai_obj_set_motion_wrapper (ai 0x10055220), misc_actor_in_camera_view_radius (0x530f30)
    public class OffscreenSnapTests
    {
        [Fact]
        public void ViewRadiusIsElevenCellsAroundCameraB()
        {
            Vec3 b = new Vec3(1000, 1000, 50);
            Assert.True(CombatSystem.InViewRadius(1000 + 11 * 256 - 1, 1000, b, 11));
            Assert.False(CombatSystem.InViewRadius(1000 + 11 * 256, 1000, b, 11));
            Assert.False(CombatSystem.InViewRadius(1000 + 2000, 1000 + 2000, b, 11));
        }

        [GameDataFact]
        public void OutOfViewCaptureSnapsAndKeepsFeetOnTheClip()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            ClipRef stop = lib.Resolve("norm", "stopl", false);
            ClipRef guard = lib.Special("MHRa1");
            Assert.Equal(0, guard.FootTravel(0, guard.FrameCount - 1));

            AnimationPlayer seen = new AnimationPlayer();
            seen.Play(stop, 0);
            seen.Play(guard, TransitionBlend.WalkLead);
            Assert.True(seen.Blend.Active);   // in view: the original blends (and carries the feet's offset)

            AnimationPlayer far = new AnimationPlayer();
            far.Play(stop, 0);
            far.InView = false;
            far.Play(guard, TransitionBlend.WalkLead);
            Assert.False(far.Blend.Active);
            far.Time = guard.FrameCount - 1;
            float[] pose = new float[MotionLibrary.HumanoidPoints * 3];
            float[] p = new float[3];
            far.SamplePose(pose);
            foreach (int i in new[] { 17, 18, 19, 20 })
            {
                guard.Clip.GetPoint(guard.FrameCount - 1, i, p);
                Assert.Equal(p[0], pose[i * 3], 2);
                Assert.Equal(p[2], pose[i * 3 + 2], 2);
            }
        }
    
        // The original installs a Capture as the queued override motion with lead 0 (ai 0x10055440 queued branch,
        // ai_obj_set_motion_wrapper(me, motion, 1, 0.0f)), so even with .rft travel 0 the offset is used up by the
        // clip's last frame. With the walk lead of 40, looping guard-stand captures kept up to 40 units per foot.
        [GameDataFact]
        public void LoopingCapturesInViewDoNotKeepFootOffsets()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            ClipRef[] loop = { lib.Special("MHRa1"), lib.Special("MHRa3"), lib.Special("MHRa2"), lib.Special("MHRa3") };
            float lead0 = Residual(lib, loop, 0), lead40 = Residual(lib, loop, TransitionBlend.WalkLead);
            Assert.True(lead0 < 0.01f, "lead 0 residual " + lead0);
            Assert.True(lead40 > 5f, "lead 40 residual " + lead40);   // the old behaviour: feet off their clip
        }

        // Largest foot-point distance from the clip's own pose at the last frame of each capture, starting from a
        // mid-stride walk frame (in view, so every change blends).
        static float Residual(MotionLibrary lib, ClipRef[] loop, float lead)
        {
            AnimationPlayer p = new AnimationPlayer();
            p.Play(lib.Resolve("norm", "walkr", false), 0);
            p.Time = 28;
            float[] pose = new float[MotionLibrary.HumanoidPoints * 3];
            float[] q = new float[3];
            float worst = 0;
            foreach (ClipRef c in loop)
            {
                p.Play(c, lead);
                p.Time = c.FrameCount - 1;
                p.SamplePose(pose);
                foreach (int i in new[] { 17, 18, 19, 20 })
                {
                    c.Clip.GetPoint(c.FrameCount - 1, i, q);
                    float dx = pose[i * 3] - q[0], dy = pose[i * 3 + 1] - q[1], dz = pose[i * 3 + 2] - q[2];
                    worst = System.Math.Max(worst, (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz));
                }
            }
            return worst;
        }
    }
}
