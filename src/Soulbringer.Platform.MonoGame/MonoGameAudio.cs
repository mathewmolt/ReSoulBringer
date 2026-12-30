// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework.Audio;
using Soulbringer.Audio;

namespace Soulbringer.Platform.MonoGame
{
    // IAudio on MonoGame SoundEffect (OpenAL): the converted WAVs of assets/audio, 64 voices like the original's
    // channel table, one music instance. Without an audio device every call is a no-op (Enabled = false).
    public class MonoGameAudio : IAudio, IDisposable
    {
        public const int Voices = 64;

        public bool Enabled = true;
        public string Error;
        string dir;
        HashSet<string> names = new HashSet<string>();
        Dictionary<string, SoundEffect> cache = new Dictionary<string, SoundEffect>();
        SoundEffectInstance[] voices = new SoundEffectInstance[Voices];
        int[] voiceHandles = new int[Voices];
        int serial;
        SoundEffectInstance music;
        SoundEffect musicEffect;
        int next;

        public MonoGameAudio(string audioDir, AudioIndex index)
        {
            dir = audioDir;
            if (index != null)
            {
                foreach (AudioFileInfo f in index.Files)
                    names.Add(f.Name);
            }
        }

        public bool Has(string name)
        {
            return names.Contains(name);
        }

        SoundEffect Load(string name)
        {
            SoundEffect e;
            if (cache.TryGetValue(name, out e))
                return e;
            e = null;
            if (Enabled && names.Contains(name))
            {
                try
                {
                    e = SoundEffect.FromFile(Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar)));
                }
                catch (Exception x)
                {
                    // No device (headless runs): stop trying.
                    Enabled = false;
                    Error = x.Message;
                }
            }
            cache[name] = e;
            return e;
        }

        public int Play(string name, bool loop, float volume, float pan)
        {
            SoundEffect e = Load(name);
            if (e == null)
                return -1;
            for (int k = 0; k < Voices; k++)
            {
                int i = (next + k) % Voices;
                if (voices[i] != null && voices[i].State != SoundState.Stopped)
                    continue;
                if (voices[i] != null)
                    voices[i].Dispose();
                try
                {
                    SoundEffectInstance v = e.CreateInstance();
                    v.IsLooped = loop;
                    v.Volume = Clamp(volume, 0, 1);
                    v.Pan = Clamp(pan, -1, 1);
                    v.Play();
                    voices[i] = v;
                }
                catch (Exception x)
                {
                    Error = x.Message;
                    voices[i] = null;
                    return -1;
                }
                next = (i + 1) % Voices;
                // A positioned voice may finish and its slot be reused between updates.
                // Serial handles prevent its old owner from moving/stopping the new sound.
                serial = (serial + 1) & 0x1ffffff;
                voiceHandles[i] = serial * Voices + i;
                return voiceHandles[i];
            }
            return -1;
        }

        public void Set(int voice, float volume, float pan)
        {
            int slot = VoiceSlot(voice);
            if (slot < 0)
                return;
            voices[slot].Volume = Clamp(volume, 0, 1);
            voices[slot].Pan = Clamp(pan, -1, 1);
        }

        public void Stop(int voice)
        {
            int slot = VoiceSlot(voice);
            if (slot < 0)
                return;
            voices[slot].Stop();
        }

        public bool IsPlaying(int voice)
        {
            int slot = VoiceSlot(voice);
            if (slot < 0)
                return false;
            return voices[slot].State == SoundState.Playing;
        }

        int VoiceSlot(int handle)
        {
            if (handle < 0) return -1;
            int slot = handle % Voices;
            return voices[slot] != null && voiceHandles[slot] == handle ? slot : -1;
        }

        public void PlayMusic(string name, bool loop, float volume)
        {
            StopMusic();
            SoundEffect e = Load(name);
            if (e == null)
                return;
            musicEffect = e;
            music = e.CreateInstance();
            music.IsLooped = loop;
            music.Volume = Clamp(volume, 0, 1);
            music.Play();
        }

        public void SetMusicVolume(float volume)
        {
            if (music != null)
                music.Volume = Clamp(volume, 0, 1);
        }

        public void StopMusic()
        {
            if (music == null)
                return;
            music.Stop();
            music.Dispose();
            music = null;
            // Music tracks are large: drop the decoded track instead of keeping it cached.
            foreach (KeyValuePair<string, SoundEffect> kv in cache)
            {
                if (kv.Value == musicEffect)
                {
                    cache.Remove(kv.Key);
                    break;
                }
            }
            musicEffect.Dispose();
            musicEffect = null;
        }

        public bool MusicPlaying()
        {
            return music != null && music.State == SoundState.Playing;
        }

        static float Clamp(float v, float lo, float hi)
        {
            if (float.IsNaN(v))
                return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }

        public void Dispose()
        {
            if (music != null)
                StopMusic();
            for (int i = 0; i < Voices; i++)
            {
                if (voices[i] != null)
                    voices[i].Dispose();
            }
            foreach (SoundEffect e in cache.Values)
            {
                if (e != null)
                    e.Dispose();
            }
            cache.Clear();
        }
    }
}
