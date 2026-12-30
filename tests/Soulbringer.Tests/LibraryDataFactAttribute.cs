// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;

namespace Soulbringer.Tests
{
    public class LibraryDataFactAttribute : GameDataFactAttribute
    {
        public LibraryDataFactAttribute()
        {
            string library = SampleSaves.Dir();
            if (!Directory.Exists(library)) Skip = "Save library not available";
        }
    }
}
