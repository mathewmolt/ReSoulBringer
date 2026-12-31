// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Audio
{
    // The cries of one voice (data/wavs/screams/<voice>/): file names of the audio index.
    public class VoiceSet
    {
        public List<string> Short = new List<string>();   // a light hit
        public List<string> Long = new List<string>();    // a heavy hit
        public List<string> Death = new List<string>();
    }

    // Every voice by name ("ML", "DH1"; cinfo.dat +0xb4 names a character's).
    // was: snd_sfx_group_list_load_screams (0x6749f0), the list at 0x1e4ef9c
    public class VoiceSets
    {
        readonly Dictionary<string, VoiceSet> sets = new Dictionary<string, VoiceSet>(StringComparer.OrdinalIgnoreCase);

        public VoiceSets(AudioIndex index)
        {
            foreach (AudioFileInfo file in index.Files)
            {
                string[] part = file.Name.Split('/');   // screams/<voice>/<kind>/<file>
                if (part.Length != 4 || !string.Equals(part[0], "screams", StringComparison.OrdinalIgnoreCase))
                    continue;
                VoiceSet set;
                if (!sets.TryGetValue(part[1], out set))
                    sets[part[1]] = set = new VoiceSet();
                switch (part[2].ToLowerInvariant())
                {
                    case "short": set.Short.Add(file.Name); break;
                    case "long": set.Long.Add(file.Name); break;
                    case "death": set.Death.Add(file.Name); break;
                }
            }
        }

        public int Count { get { return sets.Count; } }

        // null: no such voice (the shipped "MG" of two women has no recordings).
        public VoiceSet Find(string voice)
        {
            VoiceSet set;
            return voice != null && sets.TryGetValue(voice, out set) ? set : null;
        }
    }
}
