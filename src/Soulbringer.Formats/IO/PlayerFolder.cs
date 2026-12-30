// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;

namespace Soulbringer.Formats.IO
{
    // The project's name, and the player's own folder: saves, options, the play log and the converted game files.
    // ~/.local/share/ReSoulBringer on Linux, %LOCALAPPDATA%\ReSoulBringer on Windows.
    public static class PlayerFolder
    {
        public const string ProjectName = "ReSoulBringer";
        const string EarlierName = "soulbringer-rebuild";   // before the project had its name; a folder with saves stays in use

        public static string Dir()
        {
            // Create: on a fresh account the system's folder may not exist yet, and .NET then answers ""
            return Under(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create));
        }

        public static string Under(string data)
        {
            string earlier = Path.Combine(data, EarlierName);
            return Directory.Exists(earlier) ? earlier : Path.Combine(data, ProjectName);
        }

        public static string File(string name)
        {
            return Path.Combine(Dir(), name);
        }
    }
}
