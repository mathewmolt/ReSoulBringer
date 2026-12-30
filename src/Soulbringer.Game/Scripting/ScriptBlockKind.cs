// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // The block keywords of a .s file. was: script_classify_block_keyword (0x604930): END = 1, SETUP = 2, VIG = 3.
    public enum ScriptBlockKind
    {
        None = 0,
        End = 1,
        Setup = 2,
        Vig = 3,
    }
}
