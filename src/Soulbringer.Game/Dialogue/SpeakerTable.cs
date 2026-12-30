// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Text;

namespace Soulbringer.Dialogue
{
    // Who says a line and which portrait shows: the archetype profiles of data/cinfo.dat (speech prefix, portrait)
    // and the person -> profile list the scripts build with AddCharacter (g_npc_info_list; chars.s fills it at
    // game start). Imported to assets/dialogue/speakers.json. docs/mechanics/dialogue.md.
    public class SpeakerTable
    {
        public const string FileName = "speakers.json";

        public List<CharacterProfile> Profiles = new List<CharacterProfile>();
        // person name (upper case in the scripts) -> archetype name
        public Dictionary<string, string> Characters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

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

        public static SpeakerTable Load(string dialogueDir)
        {
            string path = Path.Combine(dialogueDir, FileName);
            if (!File.Exists(path))
                return new SpeakerTable();
            SpeakerTable t = JsonSerializer.Deserialize<SpeakerTable>(File.ReadAllText(path), Options());
            t.Characters = new Dictionary<string, string>(t.Characters, StringComparer.OrdinalIgnoreCase);
            return t;
        }

        // Script AddCharacter person profile. was: script_char_init_man_add_char
        public void AddCharacter(string person, string profile)
        {
            Characters[person] = profile;
        }

        public CharacterProfile FindProfile(string name)
        {
            for (int i = 0; i < Profiles.Count; i++)
            {
                if (string.Equals(Profiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return Profiles[i];
            }
            return null;
        }

        // The portrait for a speech line: by the speaker (a person of the list, else the speaker word itself is a
        // portrait file, e.g. "Say ha0010 HAMMER.BIN"), or with no speaker by the line id's prefix: a profile
        // whose (lower-cased) speech prefix starts with the whole id wins, else the first one starting with the
        // id's first two characters. Returns the portrait asset stem ("allis"), or null for the original's
        // fallback slot 0x4e. was: ui_portrait_speech_start (0x5444ac), char_archetype_list_find_portrait_by_speech_code (0x6071e0)
        public string PortraitFor(string lineId, string speaker)
        {
            if (speaker != null)
            {
                string arch;
                if (!Characters.TryGetValue(speaker, out arch))
                    return PortraitStem(speaker);
                CharacterProfile p = FindProfile(arch);
                if (p != null && p.Portrait != null)
                    return PortraitStem(p.Portrait);
                return null;
            }
            string id = lineId.ToLowerInvariant();
            string two = id.Length > 2 ? id.Substring(0, 2) : id;
            CharacterProfile byTwo = null;
            for (int i = 0; i < Profiles.Count; i++)
            {
                string pre = Profiles[i].SpeechPrefix;
                if (pre != null && pre.ToLowerInvariant().StartsWith(two, StringComparison.Ordinal))
                {
                    byTwo = Profiles[i];
                    break;
                }
            }
            for (int i = 0; i < Profiles.Count; i++)
            {
                string pre = Profiles[i].SpeechPrefix;
                if (pre != null && pre.ToLowerInvariant().StartsWith(id, StringComparison.Ordinal))
                    return PortraitStem(Profiles[i].Portrait);
            }
            if (byTwo != null)
                return PortraitStem(byTwo.Portrait);
            return null;
        }

        // The person's portrait for a choice menu. was: npc_get_archetype_tpage_file (0x544b34)
        public string PortraitForPerson(string person)
        {
            string arch;
            if (person != null && Characters.TryGetValue(person, out arch))
            {
                CharacterProfile p = FindProfile(arch);
                if (p != null && p.Portrait != null)
                    return PortraitStem(p.Portrait);
            }
            return null;
        }

        // ui_portrait_load strips the last 4 characters (the extension) and loads data/ports/<stem>.
        public static string PortraitStem(string file)
        {
            if (file == null)
                return null;
            string s = file;
            if (s.Length > 4 && s[s.Length - 4] == '.')
                s = s.Substring(0, s.Length - 4);
            return s.ToLowerInvariant();
        }
    }
}
