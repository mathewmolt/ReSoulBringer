// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // Node kinds of a parsed condition (the original's token kinds: 0 FALSE, 1 TRUE, 4 &&, 5 ||, 6 !, 7 query).
    public enum ScriptExprKind
    {
        False,
        True,
        Atom,
        Not,
        And,
        Or,
    }
}
