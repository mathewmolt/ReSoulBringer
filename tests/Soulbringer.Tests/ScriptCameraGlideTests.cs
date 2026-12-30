// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // SetCamMoveConstant (gfx_camera_coupled_smooth_step 0x454480): the eye and the look-at arrive together.
    public class ScriptCameraGlideTests
    {
        static ScriptCamera Pan(Vec3 eye, Vec3 target, Vec3 goalEye, Vec3 goalTarget, float speed)
        {
            ScriptCamera c = new ScriptCamera();
            c.Cut(eye, target);
            c.Constant = true;
            c.Speed = speed;
            c.Pan(eye, target, goalEye, goalTarget);
            return c;
        }

        static float Dist(Vec3 a, Vec3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // shadpass BaneRalliesTroops: pos02 -> pos01 at speed 2 (levels/shadpass/cam.dat). The middle of the two points
        // has 1728 units to go: 864 ticks of 30 ms, 25.9 s.
        [Fact]
        public void TheMusterPanTakes26Seconds()
        {
            Vec3 eye = new Vec3(14940, 33832, 1338), target = new Vec3(16497, 35038, 848);
            Vec3 goalEye = new Vec3(17898, 33637, 1594), goalTarget = new Vec3(16915, 34539, 848);
            ScriptCamera c = Pan(eye, target, goalEye, goalTarget, 2);
            float ticks = 1.0f / 60 / 0.03f, seconds = 0;
            bool half = false;
            while (!c.Settled() && seconds < 60)
            {
                c.Update(ticks);
                seconds += 1.0f / 60;
                if (!half && seconds >= 12.96f)
                {
                    half = true;   // both are half way at half time
                    Assert.InRange(Dist(c.Eye, goalEye) / Dist(eye, goalEye), 0.49f, 0.51f);
                    Assert.InRange(Dist(c.Target, goalTarget) / Dist(target, goalTarget), 0.49f, 0.51f);
                }
            }
            Assert.True(half);
            Assert.InRange(seconds, 25.5f, 26.3f);
        }

        // Eye and look-at moving side by side: `speed` units per tick, as before.
        [Fact]
        public void AParallelPanMovesAtTheGivenSpeed()
        {
            ScriptCamera c = Pan(new Vec3(0, 0, 0), new Vec3(0, 500, 0), new Vec3(1000, 0, 0), new Vec3(1000, 500, 0), 10);
            c.Update(10);
            Assert.Equal(100, c.Eye.X, 1);
            Assert.Equal(100, c.Target.X, 1);
            c.Update(90);
            Assert.True(c.Settled());
        }
    }
}
