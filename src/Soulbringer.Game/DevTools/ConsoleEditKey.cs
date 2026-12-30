// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.DevTools
{
    // Editing keys the host forwards to the open console (typed characters go through DevConsole.Type).
    public enum ConsoleEditKey
    {
        Enter,
        Backspace,
        Delete,
        Left,
        Right,
        Home,
        End,
        Up,          // history: older
        Down,        // history: newer
        Tab,         // complete
        PageUp,      // scroll back
        PageDown,
        Escape,      // close
    }
}
