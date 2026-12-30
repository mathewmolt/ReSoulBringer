// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO;

namespace Soulbringer.Tests
{
    // The saved game is a local file and must never be checked in.
    public class ForestSaveFactAttribute : GameDataFactAttribute
    {
        public ForestSaveFactAttribute()
        {
            if (Skip == null && !Directory.Exists(ForestPerformanceTests.SaveDirectory()))
                Skip = "Forest lag save unavailable; set SB_FOREST_LAG_SAVE";
        }
    }
}
