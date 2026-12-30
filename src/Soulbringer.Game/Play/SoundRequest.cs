// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Play
{
    // A one-shot wavs.dat sound the game asks the host to play at a map point (the audio side drains
    // PlaySession.Sounds every frame). was: snd_3d_request_indexed_sound (0x5a5c9c)
    public struct SoundRequest
    {
        public int Index;     // wavs.dat index (743 = WAV_FX_Reveal, twink1.wav)
        public float X, Y;
        public string Name;   // a wav by file name instead (PlaySFXPerson "IG_52.WAV"), else null
        public bool MovingLoop; // update/restart the named cart voice (0x47c4f8), looped at gain 0.8
        public bool TrackPosition; // keep attenuation/pan current while a fountain's sample plays
        public bool Loop;     // PlayLoopSFX*: a looped voice of Name (an already playing one is only moved)
        public bool Stop;     // StopSFX: stop every voice of Name and drop its attached entries (0x679430)
        public float Volume;  // 0 = full volume
        public string Area;   // PlayLoopSFXArea: placed at the areas.dat area's point nearest the camera
    }
}
