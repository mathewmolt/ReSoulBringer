// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;
using Soulbringer.Formats.IO;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-027 (docs/original-bug-fixes.md): moon's lectern ramp has two cells painted shade -128 in a lit room; the
    // original draws no character there (0x4f9de4).
    public class BlackTileTests
    {
        const float X = 13675, Y = 19614;   // where the hero stood, cell (53,76)

        static LightGrid Moon()
        {
            LevelTerrain level = LevelLoader.Load(GameFileSystem.FromEnvironment(), "moon");
            return new LightGrid(level.Map, level.Features);
        }

        [GameDataFact]
        public void OB027CharacterOnABlackTileIsFaintlyVisible()
        {
            LightGrid g = Moon();
            Assert.Equal(-128, g.Shade[76 * g.Width + 53]);
            Assert.Equal(-128, g.Shade[77 * g.Width + 53]);
            Assert.Equal(-128, g.CharacterShade(X, Y, null, 0, true));
            Assert.Equal(OriginalBugFixes.BlackTileShade, g.CharacterShade(X, Y, null, 0, false));
        }

        [GameDataFact]
        public void OB027DistanceFadeAndFadeOutStillHide()
        {
            LightGrid g = Moon();
            DistanceFade fade = new DistanceFade();
            fade.Update(1, X, Y);
            Assert.Equal(OriginalBugFixes.BlackTileShade, g.CharacterShade(X, Y, fade, 0, false));
            Assert.Equal(-128, g.CharacterShade(X, Y, fade, -128, false));   // HexVanish's end
            fade.Update(1, X, Y + fade.Outer.Current + 10);
            Assert.Equal(-128, g.CharacterShade(X, Y, fade, 0, false));
        }

        [Fact]
        public void OB027ChangesOnlyTheBlackShade()
        {
            for (int s = -127; s <= 127; s++)
                Assert.Equal(s, OriginalBugFixes.CharacterCellShade(false, s));
            Assert.Equal(-128, OriginalBugFixes.CharacterCellShade(true, -128));
        }
    }
}
