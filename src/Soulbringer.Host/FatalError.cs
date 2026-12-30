// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using Soulbringer.Formats.IO;

namespace Soulbringer.Host
{
    // The last word when the program cannot go on: the console, error.txt with the saves and options, and on Windows,
    // where a game has no console, a message box.
    public static class FatalError
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int MessageBoxW(IntPtr owner, string text, string title, uint kind);

        public static void Show(Exception e, bool scripted)
        {
            Console.Error.WriteLine(e);
            string dir = PlayerFolder.Dir();
            string file = Path.Combine(dir, "error.txt");
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, DateTime.Now.ToString("u") + "\n" + e + "\n");
            }
            catch (IOException) { }
            if (OperatingSystem.IsWindows() && !scripted)
                MessageBoxW(IntPtr.Zero, PlayerFolder.ProjectName + " has stopped:\n\n" + e.Message + "\n\nDetails: " + file, PlayerFolder.ProjectName, 0x10);
        }
    }
}
