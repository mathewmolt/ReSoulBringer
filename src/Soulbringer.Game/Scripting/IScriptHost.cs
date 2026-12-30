// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // The game side of the interpreter: binds the world commands into the table and answers the world queries of
    // conditions (INAREA-, ISDEAD-, CC-, DISTFROM-, DOOROPEN-, SPEAKING ...). Query returns false in `known` for
    // queries it does not implement (the engine then logs them once and treats them as false).
    public interface IScriptHost
    {
        void Bind(ScriptEngine engine, ScriptCommandTable table);
        bool Query(string atom, out bool known);
        // A file of data/script/, null when missing.
        byte[] ReadScript(string name);
    }
}
