// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Progress;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/experience.md: player_award_xp_and_level_up (0x5177e4).
    public class ExperienceTests
    {
        [Fact]
        public void ThresholdsFollowTheTable()
        {
            Assert.Equal(75u, Experience.Threshold(1));
            Assert.Equal(250000u, Experience.Threshold(40));
            Assert.Equal(1250000u, Experience.Threshold(41));
            Assert.Equal(2250000u, Experience.Threshold(42));
        }

        [Fact]
        public void AwardLevelsUpRepeatedly()
        {
            uint xp = 0;
            int level = 1, points = 6;
            Assert.Equal(0, Experience.Award(ref xp, ref level, ref points, 74));
            Assert.Equal(1, level);
            Assert.Equal(1, Experience.Award(ref xp, ref level, ref points, 1));
            Assert.Equal(2, level);
            Assert.Equal(12, points);
            // 75 -> 260: passes 150 and 250 at once
            Assert.Equal(2, Experience.Award(ref xp, ref level, ref points, 185));
            Assert.Equal(4, level);
            Assert.Equal(24, points);
        }
    }
}
