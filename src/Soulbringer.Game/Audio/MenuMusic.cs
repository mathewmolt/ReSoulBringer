// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // NF-035 The frontend's music: rpg02.wav, looped, on the title screen and the screens reached from it (options,
    // load, credits). The original queues it when the frontend loop starts (ui_run_screen_state_loop 0x457830, and the
    // game menu's Quit -> frontend in ui_run_ingame_screen_loop 0x4248c4 case 14: string 0x3677e9c "rpg02.wav") and
    // queues "garble.wav" when the frontend is left (0x3677e90; the install has no such file, so the stream just fades
    // to silence before the level's own PlayMusic). Its credits screen (state 0x12) leaves the music alone.
    // The stream fade is ui_frontend_menu_run's fmr_sound_update (0x424ca0): the old track fades, then the new starts.
    // The rebuild: while the menu wants music this class owns the one music stream and the level's music is suspended
    // (LevelAudio.SuspendMusic); when the menu is left, or the note toggle (GameSettings.MenuMusic) is switched off,
    // rpg02 fades out and the level gets the stream back. The toggle never touches the level's music or the volume.
    public class MenuMusic
    {
        public const string Track = "music/rpg02.wav";
        public const float FadeSeconds = 0.5f;   // rebuild: a short fade (the original's rate constant is not decoded)

        public bool Owning;       // the menu has the stream
        public bool Playing;      // rpg02 was started and not stopped
        bool fadingOut;
        float fade;
        float fadeFrom;
        float lastGain = -1;
        LevelAudio suspended;

        // Once per frame. frontend: a frontend screen is up (the menu owns the stream, the level's music is held);
        // play: rpg02 should sound (the toggle is on and no movie plays); gain: the Options music volume (0..1).
        // With the toggle off the frontend is silent: the level's music does not play behind the title either.
        public void Update(float dt, IAudio audio, LevelAudio level, bool frontend, bool play, float gain)
        {
            if (audio == null)
                return;
            bool want = frontend && play;
            if (frontend && !Owning)
            {
                Owning = true;
                Suspend(level);
                BeginFade(audio, gain);
            }
            if (!Owning)
                return;
            if (level != suspended)
                Suspend(level);   // a level switch replaced the LevelAudio
            if (fadingOut)
            {
                fade += dt / FadeSeconds;
                if (fade < 1.0f)
                {
                    audio.SetMusicVolume((1.0f - fade) * fadeFrom);
                    return;
                }
                fadingOut = false;
                audio.StopMusic();
                Playing = false;
            }
            if (want)
            {
                if (!Playing)
                {
                    if (audio.Has(Track))
                        audio.PlayMusic(Track, true, gain);
                    Playing = true;
                    lastGain = gain;
                }
                else if (gain != lastGain)
                {
                    audio.SetMusicVolume(gain);
                    lastGain = gain;
                }
                return;
            }
            if (Playing)
            {
                BeginFade(audio, lastGain);
                return;
            }
            if (frontend)
                return;
            Owning = false;
            if (suspended != null)
                suspended.ResumeMusic();
            suspended = null;
        }

        void Suspend(LevelAudio level)
        {
            suspended = level;
            if (level != null)
                level.SuspendMusic();
        }

        void BeginFade(IAudio audio, float from)
        {
            if (audio.MusicPlaying())
            {
                fadingOut = true;
                fade = 0;
                fadeFrom = from;
            }
            else
            {
                fadingOut = false;
                Playing = false;
            }
        }
    }
}
