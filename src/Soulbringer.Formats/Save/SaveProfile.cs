// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Save
{
    // One CHAR_PROF_START record of s_script.sav's CHAR_PROFMAN section (char_profile_save_to_file 0x6024a4 /
    // char_profile_manager_load 0x602604): the cinfo archetype's identified flag (+0x10), portrait (+0x1c) and
    // character-of-destiny flag (+0x28).
    public class SaveProfile
    {
        public string Name;
        public int Known;       // +0x10: ChangeProfileTo(Not)Identified
        public string Portrait; // +0x1c: ChangeProfilePortrait (null: none)
        public int Destiny;     // +0x28: ChangeProfileTo(Not)Destiny
    }
}
