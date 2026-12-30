// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Audio
{
    // Sound of one level (docs/formats/audio.md "Runtime rules"): the level's world sound effects from
    // wsfx.dat (area loops, random one-shots, camera loops), the hero's footsteps on the place's surface,
    // and the music stream with its fade. Engine-free: plays through IAudio.
    // was: snd_sfx_list_update_level_sounds (0x5848c4) and its callees, snd_update_stream_fade_in (0x423f50)
    public class LevelAudio
    {
        public const float SourceLift = 200.0f;            // 3D sources sit 200 units above the ground (map_get_height_at + 200)
        public const float CameraLoopRestartSeconds = 5.0f; // was: +5000 ms in snd_sfx_list_update_region_ambient_sounds (0x61e034)
        public const float MaxFrameSeconds = 0.1f;          // random one-shots skip frames longer than 100 ms
        // Music fade: progress += frame time * 0.02 per frame (0x3677d88), new track starts at 1.0.
        // Taken as milliseconds: a 50 ms fade-out before the next track (unverified unit, docs/formats/audio.md).
        public const float MusicFadeSeconds = 0.05f;

        public IAudio Audio;
        public AudioSettings Settings;
        public List<AreaSound> Sounds = new List<AreaSound>();
        public FootstepSounds Footsteps = new FootstepSounds();
        public int Surface;                 // FootstepSurface of the place entered
        public int Environment;             // EAX preset of the place entered (not rendered: no reverb yet)
        public int Region = -1;             // terrain region of the camera target
        public int FootstepsPlayed;
        // SamplesOff / SamplesOn (0x200d524): while set no new 3D sound starts (snd_3d_start_named_sound 0x5a6f40
        // returns before loading); voices already playing go on. Music and speech are not 3D sounds.
        public bool SamplesOff;
        // The attached-sound table (AttachLoopSFXArea); the host passes PlaySession.AttachedSounds.
        public List<AttachedSound> Attached;
        public int LoopsStarted;
        public int OneShotsPlayed;
        LevelTerrain terrain;
        IGroundHeight ground;
        Random random = new Random(1);
        int lastFootstepCount;
        string pendingMusic;
        bool pendingLoop;
        float fade = 1.0f;                  // 1: no fade running
        bool fading;
        // NF-035: while the frontend's menu music (MenuMusic) owns the stream, PlayMusic requests are only recorded.
        // The last looping track asked for is kept so it comes back when the menu hands the stream back.
        public bool MusicSuspended;
        public string CurrentMusic;
        public bool CurrentLoop;
        Vec3 listener;
        float forwardX, forwardY = -1;
        AudioIndex soundIndex;
        Dictionary<string, int> namedVoices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<PositionedVoice> positioned = new List<PositionedVoice>();
        Dictionary<string, int> movingVoices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> loopVoices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // Every voice this level started, by wav name: StopSFX stops all live matches, as snd_stop_sounds_by_name
        // (0x679390) scans all 64 channels.
        List<KeyValuePair<string, int>> live = new List<KeyValuePair<string, int>>();
        // GameOver unloaded the level (misc_reset_camera_fade_state 0x455eb0 -> level_unload_objects_and_models):
        // no level sound plays or starts any more; the next level gets a new LevelAudio.
        public bool Unloaded;
        // While a frontend screen is up (title, its sub-menus) the level loaded behind it stays silent: the original
        // plays no level yet at that point. Music is driven separately (NF-035).
        public bool FrontendHeld;
        string weatherLoop;                 // the weather loop's wav (0x6b8514: 0 rain.wav, 1 wind.wav)
        int weatherVoice = -1;

        float EffectsGain()
        {
            return FrontendHeld ? 0.0f : Settings.EffectsGain();
        }

        int Start(string name, bool loop, float volume, float pan)
        {
            int voice = Audio.Play(name, loop, volume, pan);
            if (voice >= 0)
            {
                for (int i = live.Count - 1; i >= 0; i--)
                    if (!Audio.IsPlaying(live[i].Value) || live[i].Value == voice)
                        live.RemoveAt(i);
                live.Add(new KeyValuePair<string, int>(name.ToLowerInvariant(), voice));
            }
            return voice;
        }
        List<AreaRecord> areaRecords;

        public LevelAudio(IAudio audio, AudioSettings settings, AudioIndex index, LevelTerrain terrain,
            IGroundHeight ground, List<AreaRecord> areas, string arrivalPoint)
        {
            Audio = audio;
            Settings = settings;
            areaRecords = areas;
            this.terrain = terrain;
            this.ground = ground;
            soundIndex = index;
            if (index == null)
                return;
            PlaceSoundEntry place = PlaceSoundTable.Find(index.Places, arrivalPoint);
            if (place != null)
            {
                Surface = place.Surface;
                Environment = place.Environment;
            }
            foreach (WorldSfxRecord r in index.WorldSfxFor(terrain.Directory))
            {
                AreaSound s = new AreaSound();
                s.Record = r;
                s.Area = FindArea(areas, r.Area);
                if (s.Area != null && s.Area.Rects.Length > 0)
                {
                    int[] rc = s.Area.Rects[0];
                    s.AreaRegion = terrain.RegionAt((int)((rc[0] + rc[2]) * 0.5), (int)((rc[1] + rc[3]) * 0.5));
                }
                Sounds.Add(s);
            }
        }

        static AreaRecord FindArea(List<AreaRecord> areas, string name)
        {
            if (areas == null)
                return null;
            foreach (AreaRecord a in areas)
            {
                if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                    return a;
            }
            return null;
        }

        // Leaving the level: stops every world sound (the music keeps playing until the next PlayMusic fades it).
        public void StopSounds()
        {
            // every voice started went through Start (the live list): each is stopped once
            foreach (KeyValuePair<string, int> v in live)
                Audio.Stop(v.Value);
            live.Clear();
            namedVoices.Clear();
            positioned.Clear();
            movingVoices.Clear();
            loopVoices.Clear();
            foreach (AreaSound s in Sounds)
                s.Voice = -1;
        }

        // The script command PlayMusic: fade out what plays, then start `name` (a file in data/wavs/music).
        // "None", "STOP!" or a missing file just leave silence after the fade (three misplaced tracks are found: OB-026).
        // was: script_handler_character_dialog_door_commands (0x5eb490) "playmusic", snd_stream_voice_play_music_wav (0x5a6c28)
        public void PlayMusic(string name, bool loop)
        {
            pendingMusic = name;
            pendingLoop = loop;
            fading = true;
            fade = !MusicSuspended && Audio.MusicPlaying() ? 0.0f : 1.0f;
            bool none = name == null || string.Equals(name, "none", StringComparison.OrdinalIgnoreCase);
            CurrentMusic = none ? null : name;
            CurrentLoop = loop;
        }

        // A level switch: this level's audio takes the music over from the level left. There is one music stream and
        // one request (track 0x200d40c, loop flag 0x200d50c, fade 0x200d3fc / 0x200d3f8), global in the original, so a
        // request the new level's entry scripts made while `old` was still the current audio starts here.
        public void TakeMusic(LevelAudio old)
        {
            pendingMusic = old.pendingMusic;
            pendingLoop = old.pendingLoop;
            fade = old.fade;
            fading = old.fading;
            MusicSuspended = old.MusicSuspended;
            CurrentMusic = old.CurrentMusic;
            CurrentLoop = old.CurrentLoop;
        }

        // The level is unloaded (level change, load, new game): the music fades out, unless the next level's entry
        // scripts ask for a track. A request not started yet is dropped.
        // was: level_unload_objects_to_limbo (0x58eec0), level_unload_objects_and_models (0x465bc0): track "none"
        public void UnloadMusic()
        {
            PlayMusic("none", false);
        }

        // NF-035: the menu music takes the stream (the level's music stops being driven) ...
        public void SuspendMusic()
        {
            MusicSuspended = true;
        }

        // ... and gives it back: a pending request starts now; otherwise the last looping track starts again.
        public void ResumeMusic()
        {
            if (!MusicSuspended)
                return;
            MusicSuspended = false;
            if (fading)
                fade = 1.0f;
            else if (CurrentMusic != null && CurrentLoop)
                PlayMusic(CurrentMusic, true);
        }

        // Called every frame with real time, the camera, and the hero's footstep event count and foot position.
        public void Update(float dt, Vec3 eye, Vec3 target, int footstepCount, float footX, float footY)
        {
            if (Unloaded)
            {
                UpdateMusic(dt);
                return;
            }
            listener = new Vec3((eye.X + target.X) * 0.5f, (eye.Y + target.Y) * 0.5f, (eye.Z + target.Z) * 0.5f);
            forwardX = target.X - eye.X;
            forwardY = target.Y - eye.Y;
            for (int i = positioned.Count - 1; i >= 0; i--)
            {
                PositionedVoice v = positioned[i];
                if (!Audio.IsPlaying(v.Handle)) { positioned.RemoveAt(i); continue; }
                Audio.Set(v.Handle, v.Volume * EffectsGain() * SoundPlacement.Gain(listener, v.Position),
                    SoundPlacement.Pan(listener, forwardX, forwardY, v.Position));
            }
            UpdateMusic(dt);
            int region = terrain.RegionAt((int)target.X, (int)target.Y);
            if (region != Region)
                EnterRegion(region);
            for (int i = 0; i < Sounds.Count; i++)
                UpdateSound(Sounds[i], dt, target);
            if (footstepCount != lastFootstepCount)
            {
                lastFootstepCount = footstepCount;
                Footstep(footX, footY, target);
            }
            UpdateAttached(eye);
        }

        // was: snd_update_per_frame (0x590c00) -> snd_queued_sound_update (0x590ee4), mode 2 (an area), loop entries
        void UpdateAttached(Vec3 eye)
        {
            if (Attached == null)
                return;
            for (int i = 0; i < Attached.Count; i++)
            {
                AttachedSound a = Attached[i];
                AreaRecord area = FindArea(areaRecords, a.Area);
                // An area without rectangles (emoors fire1..4, southsq fire) leaves the nearest point at its (0, 0)
                // start value, so the sound is placed at the map origin, usually in another region: it never starts.
                Vec3 p = area != null && area.Rects.Length > 0 ? NearestPoint(area, eye) : new Vec3(0, 0, Height(0, 0));
                string name = a.Name.ToLowerInvariant();
                int voice;
                if (loopVoices.TryGetValue(name, out voice) && Audio.IsPlaying(voice))
                {
                    Track(voice, p, a.Volume);
                    Audio.Set(voice, a.Volume * EffectsGain() * SoundPlacement.Gain(listener, p),
                        SoundPlacement.Pan(listener, forwardX, forwardY, p));
                    continue;
                }
                if (StartLoop(name, p, a.Volume) < 0)
                {
                    // the original copies the last entry over this one and looks at this index again
                    Attached[i] = Attached[Attached.Count - 1];
                    Attached.RemoveAt(Attached.Count - 1);
                    i--;
                }
            }
        }

        // A looped 3D voice of `name` at p; -1 when snd_3d_start_named_sound (0x5a6f40) would refuse it: samples off,
        // the source outside the listener's terrain region, or no such file.
        int StartLoop(string name, Vec3 p, float volume)
        {
            if (SamplesOff || terrain.RegionAt((int)p.X, (int)p.Y) != Region || !Audio.Has(name))
                return -1;
            int voice = Start(name, true, volume * EffectsGain() * SoundPlacement.Gain(listener, p),
                SoundPlacement.Pan(listener, forwardX, forwardY, p));
            if (voice >= 0)
            {
                loopVoices[name] = voice;
                positioned.Add(new PositionedVoice { Handle = voice, Volume = volume, Position = p });
                LoopsStarted++;
            }
            return voice;
        }

        // PlayLoopSFXPerson / PlayLoopSFXPosid / PlayLoopSFXArea: start the looped wav at (x, y), or only move it when
        // a voice of that name already plays (reuse_existing). was: snd_3d_start_named_sound (0x5a6f40) with reuse 1
        public bool PlayLoopNamed(string file, float x, float y, float volume)
        {
            string name = file.ToLowerInvariant();
            Vec3 p = new Vec3(x, y, Height(x, y));
            int voice;
            if (loopVoices.TryGetValue(name, out voice) && Audio.IsPlaying(voice))
            {
                Track(voice, p, volume);
                Audio.Set(voice, volume * EffectsGain() * SoundPlacement.Gain(listener, p),
                    SoundPlacement.Pan(listener, forwardX, forwardY, p));
                return true;
            }
            return StartLoop(name, p, volume) >= 0;
        }

        // The weather loop while the camera's region has weather (its SetWeather byte is not 0): rain.wav while it rains,
        // else wind.wav, looped at the camera (queued sound mode 5: the eye/look-at midpoint), so at full 3D gain and
        // centred. A switch or a region without weather stops the old one by name. Volume = factor (0..0.5, the ease-out
        // of Weather.AmbienceVolume) x the effects volume. was: snd_update_speed_sound_or_clear_message (0x593c80),
        // snd_update_speed_sound (0x5a1680), snd_update_speed_sound_volume (0x5a1750)
        public void UpdateWeather(int enable, bool raining, float factor)
        {
            if (Unloaded)
                return;
            string want = raining ? Soulbringer.Atmosphere.Weather.RainLoop : Soulbringer.Atmosphere.Weather.WindLoop;
            if (weatherLoop != null && (enable == 0 || weatherLoop != want))
            {
                StopNamed(weatherLoop);
                weatherLoop = null;
                weatherVoice = -1;
            }
            if (enable == 0)
                return;
            weatherLoop = want;
            if (weatherVoice >= 0 && Audio.IsPlaying(weatherVoice))
            {
                Audio.Set(weatherVoice, factor * EffectsGain(), 0.0f);
                return;
            }
            if (SamplesOff || !Audio.Has(want))
                return;
            weatherVoice = Start(want, true, factor * EffectsGain(), 0.0f);
        }

        public bool WeatherLoopPlaying(out string name)
        {
            name = weatherLoop;
            return weatherVoice >= 0 && Audio.IsPlaying(weatherVoice);
        }

        // A point of an area for a looped area sound: the point nearest the camera eye.
        public bool AreaPoint(string areaName, out float x, out float y)
        {
            AreaRecord area = FindArea(areaRecords, areaName);
            x = y = 0;
            if (area == null || area.Rects.Length == 0)
                return false;
            Vec3 p = NearestPoint(area, listener);
            x = p.X;
            y = p.Y;
            return true;
        }

        // Keeps a positioned voice's world point (the per-frame gain/pan update uses it).
        void Track(int voice, Vec3 p, float volume)
        {
            foreach (PositionedVoice v in positioned)
            {
                if (v.Handle == voice)
                {
                    v.Position = p;
                    v.Volume = volume;
                    return;
                }
            }
            positioned.Add(new PositionedVoice { Handle = voice, Volume = volume, Position = p });
        }

        // Level unload (GameOver): every level voice stops and nothing starts again.
        public void Unload()
        {
            StopSounds();
            if (Attached != null)
                Attached.Clear();
            Unloaded = true;
        }

        // StopSFX name: every voice of that wav stops and its attached entries go. was: ui_remove_queued_messages_by_name
        // (0x679430) -> snd_stop_sounds_by_name
        public void StopNamed(string file)
        {
            string name = file.ToLowerInvariant();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i].Key != name)
                    continue;
                if (Audio.IsPlaying(live[i].Value))
                    Audio.Stop(live[i].Value);
                live.RemoveAt(i);
            }
            loopVoices.Remove(name);
            namedVoices.Remove(name);
            movingVoices.Remove(name);
            foreach (AreaSound s in Sounds)
                if (s.Voice >= 0 && string.Equals(s.Record.Wav, file, StringComparison.OrdinalIgnoreCase))
                    s.Voice = -1;
            if (Attached != null)
                Attached.RemoveAll(a => string.Equals(a.Name, file, StringComparison.OrdinalIgnoreCase));
        }

        void UpdateMusic(float dt)
        {
            if (!fading || MusicSuspended)
                return;
            fade += dt / MusicFadeSeconds;
            if (fade < 1.0f)
            {
                Audio.SetMusicVolume((1.0f - fade) * Settings.MusicGain());
                return;
            }
            fading = false;
            Audio.StopMusic();
            if (pendingMusic == null || string.Equals(pendingMusic, "none", StringComparison.OrdinalIgnoreCase))
                return;
            string name = OriginalBugFixes.MusicFile(Settings.OriginalMissingMusic, pendingMusic, Audio);
            if (Audio.Has(name))
                Audio.PlayMusic(name, pendingLoop, Settings.MusicGain());
        }

        // Applies new volume settings to the running music.
        public void SettingsChanged()
        {
            if (!fading && !MusicSuspended)
                Audio.SetMusicVolume(Settings.MusicGain());
        }

        // The camera crossed into another terrain region: area loops of the old region stop, those of the new
        // region start. (The original only does this on a change after the first frame; the rebuild also starts
        // them on arrival, see docs/formats/audio.md.)
        // was: snd_sfx_list_update_region_emitters (0x61e624)
        void EnterRegion(int region)
        {
            Region = region;
            foreach (AreaSound s in Sounds)
            {
                if (s.Record.Mode != (int)WorldSfxMode.AreaLoop)
                    continue;
                if (s.Voice >= 0)
                {
                    Audio.Stop(s.Voice);
                    s.Voice = -1;
                }
                if (s.Area == null || s.AreaRegion != region || SamplesOff)
                    continue;
                s.Voice = Start(s.Record.Wav.ToLowerInvariant(), true, 0, 0);
            }
        }

        float BaseGain(WorldSfxRecord r)
        {
            return r.Volume * 0.01f * EffectsGain();
        }

        void UpdateSound(AreaSound s, float dt, Vec3 target)
        {
            if (s.Area == null)
                return;
            WorldSfxRecord r = s.Record;
            if (r.Mode == (int)WorldSfxMode.AreaLoop)
            {
                if (s.Voice < 0)
                    return;
                // was: snd_queued_sound_update (0x590ee4) mode 2: nearest point of the area to the camera goal
                Vec3 p = NearestPoint(s.Area, target);
                Audio.Set(s.Voice, BaseGain(r) * SoundPlacement.Gain(listener, p),
                    SoundPlacement.Pan(listener, forwardX, forwardY, p));
            }
            else if (r.Mode == (int)WorldSfxMode.RandomOneShot)
            {
                // Each frame plays with probability frame time / interval (rand * interval_ms / 32768 <= gap).
                if (dt >= MaxFrameSeconds || r.Interval <= 0 || s.AreaRegion != Region)
                    return;
                if (random.NextDouble() * r.Interval >= dt)
                    return;
                Vec3 p = RandomPoint(s.Area);
                // snd_3d_start_named_sound: a source outside the current region does not start
                if (terrain.RegionAt((int)p.X, (int)p.Y) != Region || SamplesOff)
                    return;
                Start(r.Wav.ToLowerInvariant(), false, BaseGain(r) * SoundPlacement.Gain(listener, p),
                    SoundPlacement.Pan(listener, forwardX, forwardY, p));
                OneShotsPlayed++;
            }
            else if (r.Mode == (int)WorldSfxMode.CameraLoop)
            {
                // was: snd_sfx_list_update_region_ambient_sounds (0x61e034)
                s.SinceStart += dt;
                bool inside = s.Area.Contains((int)target.X, (int)target.Y) && s.AreaRegion == Region;
                bool playing = s.Voice >= 0 && Audio.IsPlaying(s.Voice);
                if (!inside)
                {
                    if (playing)
                        Audio.Stop(s.Voice);
                    s.Voice = -1;
                    return;
                }
                if (playing || s.SinceStart < CameraLoopRestartSeconds || SamplesOff)
                    return;
                s.Voice = Start(r.Wav.ToLowerInvariant(), false, BaseGain(r), 0);
                s.SinceStart = 0;
            }
        }

        // was: fx_footstep_print_and_sound_if_near_camera (0x5335d0), snd_play_footstep_at_pos_if_near (0x534b28)
        void Footstep(float x, float y, Vec3 target)
        {
            float cells = Math.Max(Math.Abs(x - target.X), Math.Abs(y - target.Y)) / 256.0f;
            if (cells > FootstepSounds.AudibleCells || SamplesOff)
                return;
            string name = Footsteps.Pick(Surface, random.Next(32768));
            Vec3 p = new Vec3(x, y, Height(x, y));
            Start(name, false, FootstepSounds.Volume * EffectsGain() * SoundPlacement.Gain(listener, p),
                SoundPlacement.Pan(listener, forwardX, forwardY, p));
            FootstepsPlayed++;
        }

        // A wavs.dat sound by index, once, at map point (x, y) on the ground (snd_3d_request_indexed_sound
        // 0x5a5c9c with the ground variant). False when the index is unknown or silent ("none").
        public bool PlayIndexed(int index, float x, float y, bool trackPosition = false)
        {
            if (soundIndex == null || SamplesOff)
                return false;
            // snd_3d_start_named_sound (0x5a6f40) rejects sources outside the listener's region.
            if (trackPosition && terrain.RegionAt((int)x, (int)y) != Region)
                return false;
            foreach (Soulbringer.Formats.Audio.SoundTableEntry e in soundIndex.Sounds)
            {
                if (e.Index != index)
                    continue;
                if (string.Equals(e.File, "none", StringComparison.OrdinalIgnoreCase))
                    return false;
                string name = e.File.ToLowerInvariant();
                if (!Audio.Has(name))
                    return false;
                // Glow calls 0x5289a8 use actual ground height (0x52bd3c), without the
                // +200 lift used by the level's ambient emitters.
                Vec3 p = new Vec3(x, y, Height(x, y) - (trackPosition ? SourceLift : 0));
                int voice = Start(name, false, e.Volume * EffectsGain() * SoundPlacement.Gain(listener, p),
                    SoundPlacement.Pan(listener, forwardX, forwardY, p));
                if (trackPosition && voice >= 0)
                    positioned.Add(new PositionedVoice { Handle = voice, Volume = e.Volume, Position = p });
                OneShotsPlayed++;
                return true;
            }
            return false;
        }

        // was: snd_3d_move_or_start_named_sound (0x47c4f8). One loop per cart name,
        // repositioned while its direction is active, including at a blocked track end.
        public bool MoveLoop(string file, float x, float y)
        {
            string name = file.ToLowerInvariant();
            if (!Audio.Has(name)) return false;
            Vec3 p = new Vec3(x, y, Height(x, y) - SourceLift);
            float gain = 0.8f * EffectsGain() * SoundPlacement.Gain(listener, p);
            float pan = SoundPlacement.Pan(listener, forwardX, forwardY, p);
            int voice;
            if (!movingVoices.TryGetValue(name, out voice) || !Audio.IsPlaying(voice))
            {
                if (SamplesOff) return false;
                voice = Start(name, true, gain, pan);
                movingVoices[name] = voice;
            }
            else Audio.Set(voice, gain, pan);
            return voice >= 0;
        }

        public bool IsNamedPlaying(string file)
        {
            int voice;
            return namedVoices.TryGetValue(file, out voice) && voice >= 0 && Audio.IsPlaying(voice);
        }

        // A wav by file name (script PlaySFXPerson / PlaySFXPosid), once, at map point (x, y), full volume.
        public bool PlayNamed(string file, float x, float y)
        {
            string name = file.ToLowerInvariant();
            if (!Audio.Has(name) || SamplesOff)
                return false;
            Vec3 p = new Vec3(x, y, Height(x, y));
            namedVoices[name] = Start(name, false, EffectsGain() * SoundPlacement.Gain(listener, p),
                SoundPlacement.Pan(listener, forwardX, forwardY, p));
            OneShotsPlayed++;
            return true;
        }

        float Height(float x, float y)
        {
            return (ground == null ? 0 : ground.GroundHeight(x, y)) + SourceLift;
        }

        Vec3 NearestPoint(AreaRecord a, Vec3 to)
        {
            float bx = to.X, by = to.Y, best = float.MaxValue;
            foreach (int[] rc in a.Rects)
            {
                float nx = Math.Max(rc[0], Math.Min(rc[2], to.X));
                float ny = Math.Max(rc[1], Math.Min(rc[3], to.Y));
                float d = (nx - to.X) * (nx - to.X) + (ny - to.Y) * (ny - to.Y);
                if (d < best)
                {
                    best = d;
                    bx = nx;
                    by = ny;
                }
            }
            return new Vec3(bx, by, Height(bx, by));
        }

        Vec3 RandomPoint(AreaRecord a)
        {
            int[] rc = a.Rects[random.Next(a.Rects.Length)];
            float x = rc[0] + (float)random.NextDouble() * (rc[2] - rc[0]);
            float y = rc[1] + (float)random.NextDouble() * (rc[3] - rc[1]);
            return new Vec3(x, y, Height(x, y));
        }
    }
}
