// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Audio
{
    // One line of data/tnames.dat: a teleport/arrival point and the acoustics of the place it leads to.
    // Entering through the point sets the EAX environment and the footstep surface for the whole stay.
    // was: teleport_name_list_init (0x6742f0), ui_message_set_current_by_key (0x54c434)
    public class PlaceSoundEntry
    {
        public string Key;        // teleport point name, e.g. ER_ALLIS_HUT_OUT
        public string TextId;     // banner text id in tnames.uni
        public int Environment;   // EAX preset 0..6 (0 outside, 1 narrow pass, 2 inside, 3 inside large, 4 sewers, 5 small cave, 6 large cave)
        public int Surface;       // footstep surface 0..8 (FootstepSurface)
        public int Value3;        // always 1 in the shipped file; not read by the sound code
    }
}
