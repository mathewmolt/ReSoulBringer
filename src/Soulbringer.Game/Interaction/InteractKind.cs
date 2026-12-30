// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Interaction
{
    // What is under the cursor / in front of the hero. Values are the original's hover kinds (0x21f9bdc).
    public enum InteractKind
    {
        None = 0,
        Ground = 64,     // rebuild: terrain aim point while a ranged action waits for a click
        Door = 1,        // an xform (placed object) whose command string makes it usable
        Character = 4,
        Item = 8,
        Fighter = 32,    // a placed person in combat (CombatSystem.Npcs): a click targets it
        Object = 16,     // a placed object with a click command (rtr.dat); the original's kind 1 like doors
    }
}
