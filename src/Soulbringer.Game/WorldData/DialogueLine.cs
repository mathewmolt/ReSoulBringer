// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.WorldData
{
    // A spoken line a script can play: `Say key PORTRAIT.BIN`, with the English text of <l>_stage1.uni.
    public class DialogueLine
    {
        public string Key;
        public string Portrait;   // speaker portrait file named by the Say line ("" = default of the speech prefix)
        public string Text;       // null when the key is missing from the language file
        public string Guard;      // IF / CASE conditions it is under
        public string Via;        // RunS chain
    }
}
