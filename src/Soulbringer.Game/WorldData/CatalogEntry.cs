// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // The files of the install that one catalog rule matched.
    public class CatalogEntry
    {
        public CatalogRule Rule;
        public List<string> Files = new List<string>();
        public long Bytes;
        public int Parsed;          // files the validator read without error
        public int Failed;          // files it rejected
        public List<string> Problems = new List<string>();   // first few failures / unknown-data notes
    }
}
