// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Interaction
{
    // The original's cursor mode (0x35767f8), set every frame by ui_update_hover_cursor_and_tooltip (0x555140)
    // and mapped to a cursor animation by ui_update_cursor_mode (0x554f10). docs/mechanics/interaction.md.
    public enum CursorMode
    {
        Hidden = 0,      // pentacle frames; cursor off / player dead
        Normal = 1,      // walk pointer
        Attack = 2,      // sword: a character without dialogue
        Item = 3,        // grabbing hand: an item on the ground
        Hud = 4,         // over the HUD (same frames as Normal)
        Talk = 5,        // a character with dialogue
        Use = 6,         // pointing hand: a usable door / object
        Unknown7 = 7,    // skull medallion, not identified
        Unknown8 = 8,    // same frames as Normal
        Unknown9 = 9,    // dagger, not identified
        Spell = 10,      // red rings: ground target
    }
}
