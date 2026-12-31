// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Soulbringer.Ui
{
    // The rebuild's options file: `key=value` lines in options.ini (SB_OPTIONS_FILE, default
    // PlayerFolder: options.ini, next to the save directory, not in it): the original's eight options, which it
    // keeps in data/soul.opt, and the rebuild's own (HUD, fullscreen, NF-030 retro look, NF-035 menu music).
    // Unknown keys are kept on save; a missing or unreadable file, or a value out of range, leaves the default.
    // was: sys_load_soul_opt (0x631b80), misc_save_soul_opt (0x637d40)
    public static class GameSettingsStore
    {
        public const string FileVariable = "SB_OPTIONS_FILE";

        public static string DefaultPath()
        {
            string env = Environment.GetEnvironmentVariable(FileVariable);
            if (!string.IsNullOrEmpty(env))
                return env;
            return Soulbringer.Formats.IO.PlayerFolder.File("options.ini");
        }

        static Dictionary<string, string> Read(string path)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (path == null || !File.Exists(path))
                return d;
            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                        continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                        continue;
                    d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            return d;
        }

        static bool Bool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v))
                return fallback;
            v = v.ToLowerInvariant();
            if (v == "1" || v == "on" || v == "true") return true;
            if (v == "0" || v == "off" || v == "false") return false;
            return fallback;
        }

        static int Number(Dictionary<string, string> d, string key, int min, int max, int fallback)
        {
            string v;
            int n;
            if (d.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= min && n <= max)
                return n;
            return fallback;
        }

        // Writes a row's value, unless the row was only set for this run (GameSettings.ThisRun).
        static void Put(Dictionary<string, string> d, GameSettings s, string row, string key, string value)
        {
            if (!s.ThisRun.Contains(row))
                d[key] = value;
        }

        static string Text(bool v)
        {
            return v ? "1" : "0";
        }

        static string Text(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        // One raw value (null when missing); e.g. playlog=0 (Play.PlayLogWriter).
        public static string ReadKey(string path, string key)
        {
            string v;
            return Read(path).TryGetValue(key, out v) ? v : null;
        }

        public static void Load(GameSettings s, string path)
        {
            Dictionary<string, string> d = Read(path);
            s.RetroLook = Bool(d, "retro_look", s.RetroLook);
            s.Retro16Bit = Bool(d, "retro_16bit", s.Retro16Bit);
            s.MenuMusic = Bool(d, "menu_music", s.MenuMusic);
            s.RetroHeight = Number(d, "retro_height", 120, 4320, s.RetroHeight);
            s.Blood = Number(d, "blood", 0, GameSettings.BloodKeys.Length - 1, s.Blood);
            s.Effects = Number(d, "effects", 0, GameSettings.EffectsKeys.Length - 1, s.Effects);
            s.ToolTips = Bool(d, "tool_tips", s.ToolTips);
            s.TextDelay = Number(d, "text_delay", 0, GameSettings.TextDelayKeys.Length - 1, s.TextDelay);
            s.AlwaysRun = Bool(d, "always_run", s.AlwaysRun);
            s.Music = Number(d, "music", 0, 100, s.Music);
            s.SoundFx = Number(d, "sound_fx", 0, 100, s.SoundFx);
            s.Speech = Number(d, "speech", 0, 100, s.Speech);
            s.Fullscreen = Bool(d, "fullscreen", s.Fullscreen);
            string hud;
            if (d.TryGetValue("hud", out hud))
                s.Hud = Hud(hud, s.Hud);
        }

        // "classic" or "widescreen" (also the --hud switch).
        public static HudMode Hud(string v, HudMode fallback)
        {
            if (string.Equals(v, "classic", StringComparison.OrdinalIgnoreCase)) return HudMode.Classic;
            if (string.Equals(v, "widescreen", StringComparison.OrdinalIgnoreCase)) return HudMode.Widescreen;
            return fallback;
        }

        // Writes the persisted keys; returns false (and leaves the file) on an I/O error.
        public static bool Save(GameSettings s, string path)
        {
            if (path == null)
                return false;
            try
            {
                Dictionary<string, string> d = Read(path);
                d["retro_look"] = Text(s.RetroLook);
                d["retro_height"] = Text(s.RetroHeight);
                d["retro_16bit"] = Text(s.Retro16Bit);
                d["menu_music"] = Text(s.MenuMusic);
                Put(d, s, "blood", "blood", Text(s.Blood));
                Put(d, s, "effects", "effects", Text(s.Effects));
                Put(d, s, "tooltips", "tool_tips", Text(s.ToolTips));
                Put(d, s, "textdelay", "text_delay", Text(s.TextDelay));
                Put(d, s, "alwaysrun", "always_run", Text(s.AlwaysRun));
                Put(d, s, "music", "music", Text(s.Music));
                Put(d, s, "sfx", "sound_fx", Text(s.SoundFx));
                Put(d, s, "speech", "speech", Text(s.Speech));
                Put(d, s, "hud", "hud", s.Hud == HudMode.Classic ? "classic" : "widescreen");
                Put(d, s, "fullscreen", "fullscreen", Text(s.Fullscreen));
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                List<string> lines = new List<string> { "# " + Soulbringer.Formats.IO.PlayerFolder.ProjectName + " options" };
                List<string> keys = new List<string>(d.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string k in keys)
                    lines.Add(k + "=" + d[k]);
                File.WriteAllLines(path, lines);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
