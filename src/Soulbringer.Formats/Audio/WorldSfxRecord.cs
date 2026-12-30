// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Audio
{
    // How a data/wsfx.dat record plays (field +0x10 of the CSoundFX record).
    public enum WorldSfxMode
    {
        AreaLoop = 0,      // looping sound at the nearest point of the area, started when the camera's region changes
        RandomOneShot = 1, // one-shot at a random point of the area, on average every Interval seconds
        CameraLoop = 2,    // non-positional, while the camera is inside the area; restarted at most every 5 s
    }

    // One world sound effect of data/wsfx.dat: "<wav> <area> <level> <interval> <mode> <volume>".
    // was: snd_sfx_record_load (0x5fd630)
    public class WorldSfxRecord
    {
        public string Wav;       // file in data/wavs
        public string Area;      // area name in the level's areas.dat
        public string Level;     // level directory (maps.dat), e.g. eriv
        public int Interval;     // seconds; mean gap between RandomOneShot plays
        public int Mode;         // WorldSfxMode
        public int Volume;       // percent (x 0.01)
    }
}
