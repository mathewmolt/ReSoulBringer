// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // One entry of the original's 64-entry attached-sound table (0x200d528, 0x50 bytes each): a looping wav kept on
    // an areas.dat area. Every frame a live voice of that name is moved to the area's point nearest the camera eye
    // goal; without one the sound is started again, and an entry whose start fails (another terrain region than the
    // listener's, SamplesOff, a cutscene run-out, a missing file) leaves the table. Level loads empty the table.
    // was: ui_queue_message (0x5a6b10), ui_queue_named_message (0x61ef3c), snd_queued_sound_update (0x590ee4) mode 2
    public class AttachedSound
    {
        public const int MaxEntries = 0x40;

        public string Name;       // wav file name
        public string Area;       // areas.dat name
        public float Volume;      // script percent * 0.01
    }
}
