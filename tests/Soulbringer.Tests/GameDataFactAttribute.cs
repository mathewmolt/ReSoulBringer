// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Xunit;

namespace Soulbringer.Tests
{
    // A fact that needs the original game files; skipped when SB_GAME_DIR is not set.
    public class GameDataFactAttribute : FactAttribute
    {
        public GameDataFactAttribute()
        {
            if (GameFileSystem.FromEnvironment() == null)
                Skip = "SB_GAME_DIR not set";
        }
    }
}
