// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;

namespace Soulbringer.Tests
{
    // A fact that needs the game files and one sample save (SampleSaves.Dir()/<path>); skipped without it.
    public class SampleSaveFactAttribute : GameDataFactAttribute
    {
        public SampleSaveFactAttribute(string path)
        {
            if (Skip == null && !Directory.Exists(Path.Combine(SampleSaves.Dir(), path)))
                Skip = "Sample save " + path + " not found; set " + SampleSaves.Variable;
        }
    }

    // The same for a save of our own in build/saves/<name> of the checkout (never in the repository).
    public class LocalSaveFactAttribute : GameDataFactAttribute
    {
        public LocalSaveFactAttribute(string name)
        {
            if (Skip == null && !Directory.Exists(Path.GetFullPath("../../../../../build/saves/" + name, AppContext.BaseDirectory)))
                Skip = "Local save build/saves/" + name + " not found";
        }
    }
}
