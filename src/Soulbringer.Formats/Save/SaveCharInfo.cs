// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Save
{
    // One CHAR_START record of s_script.sav's CHARINFO section: a g_npc_info_list node (0x35565c4), made by
    // AddCharacter (script_char_init_man_add_char 0x675460, script_char_init_node_ctor 0x671070) and keyed by the
    // person's script name. was: misc_save_char_record (0x6713b0) / char_data_load_from_file (0x671150)
    public class SaveCharInfo
    {
        public string Name;      // +0: the person ("FAY_CHAMPION")
        public string Mcap;      // +4: SetMCap key (null: none)
        public string Profile;   // +8: the cinfo archetype
        public int Field0c;      // +0xc: passed to the render object as the mcap argument (meaning not decoded)
        public int Field10;      // +0x10
        public int Spawned;      // +0x14: 1 once obj_spawn_npc_from_info (0x613ff0) gave the archetype's kit and stats
        public int Good;         // +0x18: alignment, 1 good / 0 bad (archetype +0x24 at AddCharacter; SetGoodBad)
    }
}
