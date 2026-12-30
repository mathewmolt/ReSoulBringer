// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // What clicking a HUD element does in the original (hud_process_button_and_hotkey_input 0x4204f0).
    public enum HudCommand
    {
        None = 0,
        PrevItem,        // cmd 7: step the hovered item back
        NextItem,        // cmd 8
        ListMode,        // cmds 9..14: inv_switch_list_mode(0..5) (Index)
        HeldItem,        // cmd 15: the item shown in the top frame
        ActionSlot,      // cmds 16..20: activate + select action/spell slot 0..4 (Index)
        Combo,           // cmd 21: opens the sequence (combo) screen
        Sequence,        // cmds 22..31: cast + select sequence slot 0..9 (Index)
        Inventory,       // first round button: screen 1 (inventory)
        Screen2,         // second: screen 2, the character screen (ui_run_character_screen 0x42cb10)
        Options,         // centre button: screen 0xf (options)
        Compass          // big left disc: ui_compass_roll_jam
    }
}
