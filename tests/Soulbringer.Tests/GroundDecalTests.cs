// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class GroundDecalTests
    {
        // Flat floor at 100 with a 600-high terrain-step wall from x >= 40.
        class Step : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return x >= 40 ? 700.0f : 100.0f; }
        }

        [Fact]
        public void TargetMarkerNextToWallStaysOnTheGround()
        {
            var g = new Step();
            float h = CombatSystem.MarkerHalfSize, step = 2 * h / 8;
            for (int j = 0; j <= 8; j++)
                for (int i = 0; i <= 8; i++)
                {
                    float z = GroundDecal.Height(g, -h + i * step, -h + j * step, 0, 0, g.GroundHeight(0, 0));
                    Assert.InRange(z, 100.0f, 100.0f + GroundDecal.MaxRise);
                }
        }

        [Fact]
        public void GentleSlopeIsFollowed()
        {
            Assert.Equal(110.0f, GroundDecal.Clamp(110.0f, 100.0f, 80.0f));
            Assert.Equal(100.0f, GroundDecal.Clamp(100.0f, 100.0f, 0.0f));
            Assert.Equal(68.0f, GroundDecal.Clamp(-500.0f, 100.0f, 80.0f));
        }
    }
}
