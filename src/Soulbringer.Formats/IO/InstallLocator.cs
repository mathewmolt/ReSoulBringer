// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;

namespace Soulbringer.Formats.IO
{
    // Finds the user's Soulbringer install: SB_GAME_DIR first, then the folder the player chose at the first start
    // (game-folder.txt with the saves), then every Steam library (steamapps/libraryfolders.vdf ->
    // steamapps/common/Soulbringer), then the GOG folders (on Windows also as the registry names them).
    // A directory counts as an install when it holds data/ and levels/ (any case).
    public static class InstallLocator
    {
        public const string GameDirVariable = "SB_GAME_DIR";
        public const string SteamFolderName = "Soulbringer";

        // Where the last Find() found the install ("SB_GAME_DIR", "Steam", "GOG") or why it failed.
        // Per thread: every GameFileSystem.FromEnvironment() calls Find(), so a process-wide field was overwritten by
        // concurrent lookups (parallel tests) between a caller's Find() and its read of LastSource.
        [ThreadStatic] public static string LastSource;

        public static string Find()
        {
            string set = Environment.GetEnvironmentVariable(GameDirVariable);
            string chosen = string.IsNullOrEmpty(set) ? Chosen(ChosenFile()) : null;
            if (chosen != null)
            {
                LastSource = "chosen folder";
                return chosen;
            }
            return Find(set, SteamRoots(), GogPaths());
        }

        public static string ChosenFile()
        {
            return PlayerFolder.File("game-folder.txt");
        }

        // The folder named in `file`; null when there is none or it is no install (any more).
        public static string Chosen(string file)
        {
            if (!File.Exists(file))
                return null;
            string dir = File.ReadAllText(file).Trim();
            return dir.Length > 0 && IsInstall(dir) ? dir : null;
        }

        public static void Choose(string file, string install)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, install + "\n");
        }

        // The install a player means by `picked`: that folder, one of its files or folders (data, the exe), or the
        // folder that holds "Soulbringer". Null: none.
        public static string FromPicked(string picked)
        {
            if (string.IsNullOrWhiteSpace(picked))
                return null;
            string p = picked.Trim().Trim('"');
            if (File.Exists(p))
                p = Path.GetDirectoryName(Path.GetFullPath(p));
            if (!Directory.Exists(p))
                return null;
            p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
            if (IsInstall(p))
                return p;
            string below = GameFileSystem.ResolveUnder(p, SteamFolderName, true);
            if (below != null && IsInstall(below))
                return below;
            string above = Path.GetDirectoryName(p);
            return above != null && IsInstall(above) ? above : null;
        }

        // Testable core. An explicitly set gameDirVar that is not an install is an error (no fallback), so a
        // typo does not silently pick another copy.
        public static string Find(string gameDirVar, List<string> steamRoots, List<string> gogPaths)
        {
            if (!string.IsNullOrEmpty(gameDirVar))
            {
                if (IsInstall(gameDirVar))
                {
                    LastSource = GameDirVariable;
                    return Path.GetFullPath(gameDirVar);
                }
                LastSource = GameDirVariable + "=" + gameDirVar + " is not a Soulbringer install (no data/ and levels/)";
                return null;
            }
            foreach (string root in steamRoots)
            {
                foreach (string lib in SteamLibraries(root))
                {
                    string dir = GameFileSystem.ResolveUnder(lib, "steamapps/common/" + SteamFolderName, true);
                    if (dir != null && IsInstall(dir))
                    {
                        LastSource = "Steam";
                        return dir;
                    }
                }
            }
            foreach (string gog in gogPaths)
            {
                if (IsInstall(gog))
                {
                    LastSource = "GOG";
                    return gog;
                }
            }
            LastSource = "Soulbringer install not found: set " + GameDirVariable
                + " to the game folder (the one holding data/ and levels/); searched Steam libraries and GOG paths";
            return null;
        }

        public static bool IsInstall(string dir)
        {
            if (dir == null || !Directory.Exists(dir))
                return false;
            return GameFileSystem.ResolveUnder(dir, "data", true) != null
                && GameFileSystem.ResolveUnder(dir, "levels", true) != null;
        }

        // A Steam root and every library listed in its steamapps/libraryfolders.vdf.
        public static List<string> SteamLibraries(string steamRoot)
        {
            List<string> libs = new List<string>();
            if (steamRoot == null || !Directory.Exists(steamRoot))
                return libs;
            libs.Add(steamRoot);
            string vdf = GameFileSystem.ResolveUnder(steamRoot, "steamapps/libraryfolders.vdf", false);
            if (vdf == null)
                return libs;
            foreach (string p in ParseLibraryFolders(File.ReadAllText(vdf)))
            {
                bool seen = false;
                foreach (string l in libs)
                    if (string.Equals(Path.GetFullPath(l), Path.GetFullPath(p), StringComparison.Ordinal))
                        seen = true;
                if (!seen)
                    libs.Add(p);
            }
            return libs;
        }

        // The "path" values of a libraryfolders.vdf (KeyValues text). Also accepts the old format where
        // library paths are the values of numeric keys ("1" "D:\\SteamLibrary").
        public static List<string> ParseLibraryFolders(string text)
        {
            List<string> result = new List<string>();
            List<string> tokens = new List<string>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    i++;
                    while (i < text.Length && text[i] != '"')
                    {
                        if (text[i] == '\\' && i + 1 < text.Length)
                            i++;
                        sb.Append(text[i]);
                        i++;
                    }
                    tokens.Add(sb.ToString());
                }
                else if (c == '{' || c == '}')
                {
                    tokens.Add(c.ToString());
                }
                i++;
            }
            for (int t = 0; t + 1 < tokens.Count; t++)
            {
                string key = tokens[t];
                string value = tokens[t + 1];
                if (value == "{" || value == "}" || key == "{" || key == "}")
                    continue;
                bool numericKey = key.Length > 0 && char.IsDigit(key[0]) && (value.Contains('/') || value.Contains('\\'));
                if (string.Equals(key, "path", StringComparison.OrdinalIgnoreCase) || numericKey)
                {
                    result.Add(value);
                    t++;
                }
            }
            return result;
        }

        static List<string> SteamRoots()
        {
            List<string> roots = new List<string>();
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
            {
                string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string steam = Registry(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath");
                if (steam != null)
                    roots.Add(Path.GetFullPath(steam));
                if (!string.IsNullOrEmpty(pf86))
                    roots.Add(Path.Combine(pf86, "Steam"));
                if (!string.IsNullOrEmpty(pf))
                    roots.Add(Path.Combine(pf, "Steam"));
            }
            else
            {
                roots.Add(Path.Combine(home, ".local", "share", "Steam"));
                roots.Add(Path.Combine(home, ".steam", "steam"));
                roots.Add(Path.Combine(home, ".steam", "root"));
                roots.Add(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"));
                roots.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
            }
            return roots;
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        static string Registry(string key, string value)
        {
            return Microsoft.Win32.Registry.GetValue(key, value, null) as string;
        }

        // HKLM\SOFTWARE\GOG.com\Games\<id>: gameName, path (the 32-bit view, where GOG's installers write).
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        static void AddGogRegistry(List<string> paths)
        {
            using (Microsoft.Win32.RegistryKey root = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32))
            using (Microsoft.Win32.RegistryKey games = root.OpenSubKey(@"SOFTWARE\GOG.com\Games"))
            {
                if (games == null)
                    return;
                foreach (string id in games.GetSubKeyNames())
                {
                    using (Microsoft.Win32.RegistryKey game = games.OpenSubKey(id))
                    {
                        string name = game.GetValue("gameName") as string;
                        string path = game.GetValue("path") as string;
                        if (name != null && path != null && name.Contains("Soulbringer", StringComparison.OrdinalIgnoreCase))
                            paths.Add(path);
                    }
                }
            }
        }

        static List<string> GogPaths()
        {
            List<string> paths = new List<string>();
            if (OperatingSystem.IsWindows())
                AddGogRegistry(paths);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
            {
                string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (!string.IsNullOrEmpty(pf86))
                {
                    paths.Add(Path.Combine(pf86, "GOG Galaxy", "Games", "Soulbringer"));
                    paths.Add(Path.Combine(pf86, "GOG Games", "Soulbringer"));
                }
                if (!string.IsNullOrEmpty(pf))
                    paths.Add(Path.Combine(pf, "GOG Galaxy", "Games", "Soulbringer"));
                paths.Add(@"C:\GOG Games\Soulbringer");
            }
            else
            {
                paths.Add(Path.Combine(home, "GOG Games", "Soulbringer"));
                paths.Add(Path.Combine(home, "Games", "gog", "soulbringer", "drive_c", "GOG Games", "Soulbringer"));
                paths.Add(Path.Combine(home, "Games", "soulbringer", "drive_c", "GOG Games", "Soulbringer"));
                paths.Add(Path.Combine(home, ".wine", "drive_c", "GOG Games", "Soulbringer"));
            }
            return paths;
        }
    }
}
