// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Soulbringer.Ui
{
    // The original's UI strings (data/lang/<language>/<p>_panel.uni, imported to assets/ui/text/<language>.json),
    // looked up by the original keys ("opt0ng" -> "New Game"). Falls back to the built-in English defaults
    // below when not imported, and to the key itself when unknown.
    public class UiText
    {
        public Dictionary<string, string> Table = new Dictionary<string, string>();

        // The English panel strings the UI uses (e_panel.uni), so the menus work before `sbtool import ui`.
        static readonly string[] Defaults = {
            // Rebuild-only key: imported original quit strings must keep their original meaning.
            "rb_quit_to_main_menu", "Quit to main menu",
            "opt0ng", "New Game", "opt0lg", "Load Game", "optopt", "Options", "optcrd", "Credits", "optqut", "Quit",
            "optqt2", "Quit the game?", "optlso", "Yes", "optlsn", "No", "optext", "Resume", "optmnu", "Menu",
            "opt001", "Tool Tips", "opt004", "Blood", "opt014", "Sound FX", "opt015", "Speech", "opt016", "Music",
            "opt020", "Load", "opt021", "Save", "opt023", "Text Delay", "opt0on", "On", "optoff", "Off",
            "opt0hi", "High", "optmed", "Medium", "optlow", "Low", "optnor", "Normal", "optgor", "Gore",
            "optclk", "Click", "opteff", "Effects", "opteax", "Always Run",
            "pan167", "Back", "pan010", "Hit Points", "pan011", "Mana Points", "pan189", "COMBO", "pan190", "-",
            "pancop", "© Copyright 2000 Infogrames. All rights reserved."
        };

        public UiText()
        {
            for (int i = 0; i + 1 < Defaults.Length; i += 2)
                Table[Defaults[i]] = Defaults[i + 1];
        }

        public static UiText Load(string path)
        {
            UiText t = new UiText();
            if (path != null && File.Exists(path))
            {
                Dictionary<string, string> d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                foreach (KeyValuePair<string, string> kv in d)
                    t.Table[kv.Key] = kv.Value;
            }
            return t;
        }

        public string Get(string key)
        {
            string v;
            if (Table.TryGetValue(key, out v))
                return v;
            return key;
        }
    }
}
