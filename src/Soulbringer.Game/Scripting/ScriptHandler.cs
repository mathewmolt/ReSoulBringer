// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // One script command implementation (the original's handlers are function pointers in a chain): words[0] is
    // the keyword. Returns what to wait for, or null to go on with the next line.
    public delegate ScriptWait ScriptHandler(string[] words);
}
