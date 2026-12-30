// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;
using Xunit;

namespace Soulbringer.Tests
{
    public class EffectVisibilityTests
    {
        [Fact]
        public void AdditiveSubmissionGateUsesCameraTargetAndCurrentOuterRadius()
        {
            DistanceFade fade = new DistanceFade();
            fade.Update(0, 1000, 2000);
            Assert.Equal(2048, fade.Inner.Current);
            Assert.Equal(2560, fade.Outer.Current);
            Assert.True(DistanceFade.Visible(fade, 1000, 2000));
            Assert.True(DistanceFade.Visible(fade, 3559, 2000));
            Assert.False(DistanceFade.Visible(fade, 3560, 2000));
            Assert.False(DistanceFade.Visible(fade, 3561, 2000));
            Assert.False(DistanceFade.Visible(fade, 3000, 4000));
            Assert.True(DistanceFade.Visible(null, 100000, 100000));
            fade.SetRange(5);
            fade.Update(0, 1000, 2000);
            Assert.True(DistanceFade.Visible(fade, 2023, 2000));
            Assert.False(DistanceFade.Visible(fade, 2024, 2000));
            fade.CueOuter(512, 0);
            fade.Update(1, 2000, 3000);
            Assert.False(DistanceFade.Visible(fade, 2600, 3000));
        }
    }
}
