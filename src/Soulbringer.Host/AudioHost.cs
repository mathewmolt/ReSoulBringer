// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Audio;
using Soulbringer.Formats.Level;
using Soulbringer.Platform.MonoGame;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Host
{
    // Level sound for the play host (docs/formats/audio.md): loads assets/audio/audio.json (`sbtool import audio`),
    // binds a LevelAudio to the PlaySession and adds it to the viewer's components. SB_MUSIC / SB_EFFECTS set the
    // volumes (0..10, default 10); SB_NO_AUDIO=1 turns sound off.
    public static class AudioHost
    {
        static MonoGameAudio device;
        static AudioIndex index;
        static AudioSettings settings;
        static AudioComponent component;

        // The current level's sound (null without audio); the level scripts' PlayMusic goes through it.
        public static LevelAudio Current()
        {
            return component != null ? component.Audio : null;
        }

        // After a level switch: the new level's world sounds, footstep surface and entry music.
        public static void LevelChanged(PlaySession play)
        {
            if (component == null)
                return;
            component.Audio.StopSounds();
            LevelAudio audio = new LevelAudio(device, settings, index, play.Level, play.Ground,
                play.Objects == null ? null : play.Objects.Areas, play.Level.StartPointName);
            component.Audio = audio;
            if (play.Script != null)
                play.Script.SetAudio(audio);
            Console.WriteLine("audio: {0}: {1} world sounds", play.Level.Directory, audio.Sounds.Count);
        }

        public static void Start(TerrainViewer viewer, PlaySession play, LevelTerrain level, LevelObjects objects)
        {
            if (Environment.GetEnvironmentVariable("SB_NO_AUDIO") == "1")
                return;
            string dir = Path.Combine(LevelLoader.AssetsDir(), "audio");
            index = AudioIndex.Load(dir);
            if (index == null)
            {
                Console.WriteLine("audio: not imported (run `sbtool import audio`)");
                return;
            }
            settings = new AudioSettings();
            settings.Music = Volume("SB_MUSIC", settings.Music);
            settings.Effects = Volume("SB_EFFECTS", settings.Effects);
            device = new MonoGameAudio(dir, index);
            LevelAudio audio = new LevelAudio(device, settings, index, level, play.Ground,
                objects == null ? null : objects.Areas, level.StartPointName);
            component = new AudioComponent(viewer, audio, play);
            viewer.Components.Add(component);
            int bound = 0;
            foreach (AreaSound s in audio.Sounds)
            {
                if (s.Area != null)
                    bound++;
            }
            Console.WriteLine("audio: {0} world sounds ({1} with areas), surface {2}, eax {3}", audio.Sounds.Count, bound,
                (FootstepSurface)audio.Surface, audio.Environment);
        }

        static float Volume(string variable, float fallback)
        {
            string v = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(v))
                return fallback;
            return float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
