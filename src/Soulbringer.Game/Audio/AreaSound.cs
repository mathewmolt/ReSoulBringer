// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.Level;

namespace Soulbringer.Audio
{
    // A wsfx.dat record bound to its area in the current level, with its playing voice.
    public class AreaSound
    {
        public WorldSfxRecord Record;
        public AreaRecord Area;     // null when the level's areas.dat has no such name (the record never plays)
        public int AreaRegion = -1; // terrain region under the centre of the area's first rectangle
        public int Voice = -1;
        public float SinceStart = 1e9f;  // seconds since the last CameraLoop start
    }
}
