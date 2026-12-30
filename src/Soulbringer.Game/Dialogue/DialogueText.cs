// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Soulbringer.Dialogue
{
    // One language's script texts, imported by `sbtool import dialogue` to assets/dialogue/<language>.json from
    // data/lang/<language>/<l>_Stage1.uni (speech lines and choice texts, the conversation widget's table),
    // <l>_qltext.uni (quest log) and <l>_cinfo.uni (character names). Keys without the language prefix.
    public class DialogueText
    {
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public string Language;          // directory name under data/lang ("english")
        public string Letter;            // key prefix letter ("e")
        public Dictionary<string, string> Speech = new Dictionary<string, string>();
        public Dictionary<string, string> QuestLog = new Dictionary<string, string>();
        public Dictionary<string, string> Names = new Dictionary<string, string>();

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
        public static DialogueText Load(string dialogueDir, string language)
        {
            string path = Path.Combine(dialogueDir, language.ToLowerInvariant() + ".json");
            if (!File.Exists(path))
                return null;
            DialogueText t = JsonSerializer.Deserialize<DialogueText>(File.ReadAllText(path), Options());
            if (t.Version != FormatVersion)
                return null;
            t.Speech = new Dictionary<string, string>(t.Speech, StringComparer.OrdinalIgnoreCase);
            t.QuestLog = new Dictionary<string, string>(t.QuestLog, StringComparer.OrdinalIgnoreCase);
            t.Names = new Dictionary<string, string>(t.Names, StringComparer.OrdinalIgnoreCase);
            return t;
        }

        // was: npc_get_name (0x44d064), shared by hover (0x555140) and target HUD (0x422590).
        public static string PersonName(Soulbringer.Combat.Fighter person, DialogueText text)
        {
            string key = Soulbringer.Combat.CombatSystem.NameKey(person);
            string value;
            if (key != null && text != null && text.Names.TryGetValue(key, out value))
                return value;
            return null;
        }

        // The text of a script id; a blank or unknown id gives the original's error text.
        // was: gfx_object_set_text_by_script_id (0x5e1104)
        public string Line(string id)
        {
            string s;
            if (id != null && Speech.TryGetValue(id, out s) && s.Trim().Length > 0)
                return s;
            return "TEXT ERROR: Script ID " + id + " has a blank text field";
        }

        public bool Has(string id)
        {
            return id != null && Speech.ContainsKey(id);
        }
    }
}
