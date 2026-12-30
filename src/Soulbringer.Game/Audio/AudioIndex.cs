// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Audio;

namespace Soulbringer.Audio
{
    // assets/audio/audio.json, written by `sbtool import audio`: the converted files and the original's sound
    // tables (wavs.dat, wsfx.dat, tnames.dat) in plain JSON.
    public class AudioIndex
    {
        public const int FormatVersion = 1;
        public const string FileName = "audio.json";

        public int Version = FormatVersion;
        public List<AudioFileInfo> Files = new List<AudioFileInfo>();
        public List<SoundTableEntry> Sounds = new List<SoundTableEntry>();
        public List<WorldSfxRecord> WorldSfx = new List<WorldSfxRecord>();
        public List<PlaceSoundEntry> Places = new List<PlaceSoundEntry>();
        public List<string> Missing = new List<string>();   // names the tables or scripts use that are not shipped

        static JsonSerializerOptions Options()
        {
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            o.WriteIndented = true;
            return o;
        }

        public void Save(string path)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options()));
        }

        // null when not imported (or imported by another format version).
        public static AudioIndex Load(string audioDir)
        {
            string path = Path.Combine(audioDir, FileName);
            if (!File.Exists(path))
                return null;
            AudioIndex a = JsonSerializer.Deserialize<AudioIndex>(File.ReadAllText(path), Options());
            return a.Version == FormatVersion ? a : null;
        }

        // The level's world sound effects, in the original's list order (reverse of the file).
        public List<WorldSfxRecord> WorldSfxFor(string level)
        {
            List<WorldSfxRecord> list = new List<WorldSfxRecord>();
            for (int i = WorldSfx.Count - 1; i >= 0; i--)
            {
                if (string.Equals(WorldSfx[i].Level, level, StringComparison.OrdinalIgnoreCase))
                    list.Add(WorldSfx[i]);
            }
            return list;
        }
    }
}
