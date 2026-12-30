// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;

namespace Soulbringer.Tests
{
    // Where the tests find sample saves of the original game (never in the repository): SB_SAVE_SAMPLES, else
    // test-saves in the rebuild's data folder. One folder per sample, each with save/save<N>/. Tests that need one
    // are skipped, or end at once, when it is not there.
    public static class SampleSaves
    {
        public const string Variable = "SB_SAVE_SAMPLES";

        public static string Dir()
        {
            string dir = Environment.GetEnvironmentVariable(Variable);
            return string.IsNullOrEmpty(dir)
                ? Soulbringer.Formats.IO.PlayerFolder.File("test-saves")
                : dir;
        }
    }
}
