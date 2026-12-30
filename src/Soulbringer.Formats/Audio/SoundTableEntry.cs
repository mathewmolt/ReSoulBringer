// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Audio
{
    // One line of data/wavs.dat: the indexed sound table the code plays by number
    // (snd_3d_request_indexed_sound, 0x5a5c9c). File "none" = no sound.
    public class SoundTableEntry
    {
        public int Index;        // the leading number; the code's sound index
        public string Name;      // symbolic name, e.g. WAV_ERIVLOOP (documentation only)
        public string File;      // file in data/wavs, or "none"
        public float Volume;     // 1 for every shipped entry; scales the play volume
        public int Value2;       // 0, or 700 on the potion-drink sounds; read into 0x2006fd0, use not traced (likely a delay in ms)
    }
}
