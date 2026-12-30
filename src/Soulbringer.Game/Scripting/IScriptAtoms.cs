// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // Evaluates one condition word (a flag name, `MSG-iALLIS`, `ONESEC`, `gt_X=1`, ...). The engine implements it.
    public interface IScriptAtoms
    {
        bool Atom(string text);
    }
}
