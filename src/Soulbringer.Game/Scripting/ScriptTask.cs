// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // What a ScriptActor is doing for the script.
    public enum ScriptTask
    {
        None,
        Move,
        Turn,
        Capture,
        Delay,      // AddControl DelayControl: stand still for DelaySeconds
    }
}
