// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // One converted sound in assets/audio (audio.json).
    public class AudioFileInfo
    {
        public string Name;       // path under assets/audio, lower case
        public int Channels;
        public int Rate;
        public int Bits;
        public int Frames;
        public bool Truncated;    // the original's data chunk ran past the end of the file
    }
}
