// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // Where one script flag is written and tested, over all shipped scripts.
    public class FlagUse
    {
        public List<string> Set = new List<string>();
        public List<string> Cleared = new List<string>();
        public List<string> Read = new List<string>();
    }
}
