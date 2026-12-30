// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // The game's view of the sound device (docs/csharp-style.md: game code never references MonoGame).
    // Sounds are named by their path under assets/audio, lower case: "ig_2.wav", "music/rpg11.wav".
    // Volume is a linear gain 0..1, pan -1 (left) .. 1 (right). 3D placement is computed by the game
    // (SoundPlacement) so every backend sounds the same.
    public interface IAudio
    {
        bool Has(string name);
        // Starts a voice; returns its handle, or -1 when the sound is missing or no voice is free.
        int Play(string name, bool loop, float volume, float pan);
        void Set(int voice, float volume, float pan);
        void Stop(int voice);
        bool IsPlaying(int voice);
        // One music stream at a time (the original's stream voice 0x2007fd0).
        void PlayMusic(string name, bool loop, float volume);
        void SetMusicVolume(float volume);
        void StopMusic();
        bool MusicPlaying();
    }
}
