// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;

namespace Soulbringer.Formats.IO
{
    // Read-only view of the user's original install, with mod overlay directories layered on top. Paths are
    // game-relative ("levels/eriv/EAST.map") and matched case-insensitively per segment, because the data was
    // authored on Windows and its names differ in case from the references.
    //
    // Overlays mirror the install layout (mods/<name>/data, mods/<name>/levels). They are kept in load order:
    // a later overlay overrides an earlier one, and every overlay overrides the install.
    public class GameFileSystem : IFileSystem
    {
        public const string ModsDirVariable = "SB_MODS_DIR";   // folder holding mods/<name>/ (default ./mods)
        public const string ModsVariable = "SB_MODS";          // enabled mods in load order, comma separated

        public string GameDir;
        public List<string> Overlays = new List<string>();   // load order; last one wins

        public GameFileSystem(string gameDir)
        {
            GameDir = gameDir;
        }

        // Single-overlay convenience (null = none).
        public GameFileSystem(string gameDir, string overlayDir)
        {
            GameDir = gameDir;
            if (overlayDir != null)
                Overlays.Add(overlayDir);
        }

        public GameFileSystem(string gameDir, List<string> overlays)
        {
            GameDir = gameDir;
            if (overlays != null)
                Overlays.AddRange(overlays);
        }

        // Builds the file system from the detected install (see InstallLocator) and the enabled mods.
        // Returns null when no install is found.
        public static GameFileSystem FromEnvironment()
        {
            string game = InstallLocator.Find();
            if (game == null)
                return null;
            string modsDir = Environment.GetEnvironmentVariable(ModsDirVariable);
            if (string.IsNullOrEmpty(modsDir))
                modsDir = Path.Combine(Directory.GetCurrentDirectory(), "mods");
            return new GameFileSystem(game, ModOverlays(modsDir, Environment.GetEnvironmentVariable(ModsVariable)));
        }

        // Overlay dirs for mods/<name>/. With a comma-separated list, those mods in that order (missing ones
        // skipped); with null/empty, every subdirectory sorted by name.
        public static List<string> ModOverlays(string modsDir, string enabled)
        {
            List<string> result = new List<string>();
            if (modsDir == null || !Directory.Exists(modsDir))
                return result;
            if (string.IsNullOrEmpty(enabled))
            {
                List<string> names = new List<string>();
                AddNames(names, modsDir, true);
                names.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string n in names)
                    result.Add(Path.Combine(modsDir, n));
                return result;
            }
            string[] wanted = enabled.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (string w in wanted)
            {
                string dir = ResolveUnder(modsDir, w, true);
                if (dir != null)
                    result.Add(dir);
            }
            return result;
        }

        public string Resolve(string relativePath)
        {
            for (int i = Overlays.Count - 1; i >= 0; i--)
            {
                string o = ResolveUnder(Overlays[i], relativePath, false);
                if (o != null)
                    return o;
            }
            return ResolveUnder(GameDir, relativePath, false);
        }

        public string ResolveDirectory(string relativePath)
        {
            for (int i = Overlays.Count - 1; i >= 0; i--)
            {
                string o = ResolveUnder(Overlays[i], relativePath, true);
                if (o != null)
                    return o;
            }
            return ResolveUnder(GameDir, relativePath, true);
        }

        public bool Exists(string relativePath)
        {
            return Resolve(relativePath) != null;
        }

        public byte[] ReadAllBytes(string relativePath)
        {
            string path = Resolve(relativePath);
            if (path == null)
                throw new FileNotFoundException("game file not found: " + relativePath);
            return File.ReadAllBytes(path);
        }

        public string ReadAllText(string relativePath)
        {
            byte[] data = ReadAllBytes(relativePath);
            // The original files are 8-bit ANSI text; Latin-1 keeps every byte.
            return System.Text.Encoding.Latin1.GetString(data);
        }

        public List<string> ListFiles(string relativeDir)
        {
            return ListMerged(relativeDir, false);
        }

        public List<string> ListDirectories(string relativeDir)
        {
            return ListMerged(relativeDir, true);
        }

        // Names (as stored on disk, topmost layer's spelling) merged over all layers, sorted.
        List<string> ListMerged(string relativeDir, bool directories)
        {
            List<string> names = new List<string>();
            for (int i = Overlays.Count - 1; i >= 0; i--)
                AddNames(names, ResolveUnder(Overlays[i], relativeDir, true), directories);
            AddNames(names, ResolveUnder(GameDir, relativeDir, true), directories);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        static void AddNames(List<string> names, string dir, bool directories)
        {
            if (dir == null)
                return;
            string[] entries = directories ? Directory.GetDirectories(dir) : Directory.GetFiles(dir);
            foreach (string e in entries)
            {
                string name = Path.GetFileName(e);
                bool seen = false;
                foreach (string n in names)
                {
                    if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                    {
                        seen = true;
                        break;
                    }
                }
                if (!seen)
                    names.Add(name);
            }
        }

        // Walks the path one segment at a time, taking an exact match first, then a case-insensitive one.
        public static string ResolveUnder(string root, string relativePath, bool wantDirectory)
        {
            if (root == null || !Directory.Exists(root))
                return null;
            string[] parts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            string current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                bool last = i == parts.Length - 1;
                bool needDir = !last || wantDirectory;
                string exact = Path.Combine(current, parts[i]);
                if (needDir ? Directory.Exists(exact) : File.Exists(exact))
                {
                    current = exact;
                    continue;
                }
                string found = null;
                string[] entries = needDir ? Directory.GetDirectories(current) : Directory.GetFiles(current);
                foreach (string e in entries)
                {
                    if (string.Equals(Path.GetFileName(e), parts[i], StringComparison.OrdinalIgnoreCase))
                    {
                        found = e;
                        break;
                    }
                }
                if (found == null)
                    return null;
                current = found;
            }
            return current;
        }
    }
}
