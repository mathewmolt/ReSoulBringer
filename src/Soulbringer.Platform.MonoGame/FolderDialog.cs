// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;

namespace Soulbringer.Platform.MonoGame
{
    // The system's own "choose a folder" window: Windows' shell dialog, zenity or kdialog elsewhere. It blocks, so the
    // caller runs it on a thread of its own.
    public static class FolderDialog
    {
        // The chosen folder; null: cancelled. Throws NotSupportedException when the system has no such window.
        public static string Show(string title)
        {
            if (OperatingSystem.IsWindows())
                return Windows(title);
            string path;
            if (Run("zenity", new string[] { "--file-selection", "--directory", "--title=" + title }, out path)
                || Run("kdialog", new string[] { "--title", title, "--getexistingdirectory", "." }, out path))
                return path;
            throw new NotSupportedException("no zenity or kdialog");
        }

        static bool Run(string program, string[] args, out string path)
        {
            path = null;
            ProcessStartInfo info = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string a in args)
                info.ArgumentList.Add(a);
            try
            {
                using (Process p = Process.Start(info))
                {
                    p.ErrorDataReceived += delegate { };
                    p.BeginErrorReadLine();
                    string text = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit();
                    if (p.ExitCode == 0 && text.Length > 0)
                        path = text;
                    return p.ExitCode <= 1;   // 1: cancelled; anything else: it could not open
                }
            }
            catch (Win32Exception)
            {
                return false;   // not installed
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BrowseInfo
        {
            public IntPtr Owner, Root, DisplayName;
            [MarshalAs(UnmanagedType.LPWStr)] public string Title;
            public uint Flags;
            public IntPtr Callback, Param;
            public int Image;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHBrowseForFolderW(ref BrowseInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHGetPathFromIDListEx(IntPtr id, StringBuilder path, uint length, int flags);

        [DllImport("ole32.dll")]
        static extern void CoTaskMemFree(IntPtr p);

        const uint OnlyFileFolders = 0x1, NewStyle = 0x40, NoNewFolder = 0x200;

        [SupportedOSPlatform("windows")]
        static string Windows(string title)
        {
            string result = null;
            Thread t = new Thread(() =>
            {
                BrowseInfo info = new BrowseInfo { Title = title, Flags = OnlyFileFolders | NewStyle | NoNewFolder };
                IntPtr id = SHBrowseForFolderW(ref info);
                if (id == IntPtr.Zero)
                    return;
                StringBuilder path = new StringBuilder(1024);
                if (SHGetPathFromIDListEx(id, path, (uint)path.Capacity, 0))
                    result = path.ToString();
                CoTaskMemFree(id);
            });
            t.SetApartmentState(ApartmentState.STA);   // the new-style dialog asks for it
            t.Start();
            t.Join();
            return result;
        }
    }
}
