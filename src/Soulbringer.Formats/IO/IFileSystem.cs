// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Formats.IO
{
    // Read-only access to the game's data by game-relative path ("levels/eriv/EAST.map"). Lookups are
    // case-insensitive; mod overlays (if any) take precedence over the original install.
    public interface IFileSystem
    {
        // Full path of an existing file; null when missing.
        string Resolve(string relativePath);
        // Full path of an existing directory (the topmost layer that has it); null when missing.
        string ResolveDirectory(string relativePath);
        bool Exists(string relativePath);
        byte[] ReadAllBytes(string relativePath);
        string ReadAllText(string relativePath);
        // File / subdirectory names in a directory, merged over all layers, sorted case-insensitively.
        List<string> ListFiles(string relativeDir);
        List<string> ListDirectories(string relativeDir);
    }
}
