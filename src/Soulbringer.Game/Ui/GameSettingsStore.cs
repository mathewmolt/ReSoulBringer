// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Soulbringer.Ui
{
    // The rebuild's options file: `key=value` lines in options.ini (SB_OPTIONS_FILE, default
    // PlayerFolder: options.ini, next to the save directory, not in it). Only the rebuild's own
    // persisted options are kept here so far (NF-030 retro look, NF-035 menu music); the original's soul.opt settings are not
    // written. Unknown keys are kept on save; a missing or unreadable file leaves the defaults.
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
            string h;
            int height;
            if (d.TryGetValue("retro_height", out h) && int.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out height) && height >= 120 && height <= 4320)
                s.RetroHeight = height;
        }

        // Writes the persisted keys; returns false (and leaves the file) on an I/O error.
        public static bool Save(GameSettings s, string path)
        {
            if (path == null)
                return false;
            try
            {
                Dictionary<string, string> d = Read(path);
                d["retro_look"] = s.RetroLook ? "1" : "0";
                d["retro_height"] = s.RetroHeight.ToString(CultureInfo.InvariantCulture);
                d["retro_16bit"] = s.Retro16Bit ? "1" : "0";
                d["menu_music"] = s.MenuMusic ? "1" : "0";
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
