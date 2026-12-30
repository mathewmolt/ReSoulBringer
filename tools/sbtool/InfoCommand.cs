// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;

namespace Soulbringer.Tools
{
    // sbtool info: where the install is, which release it is, the active mod overlays and file counts.
    public static class InfoCommand
    {
        public static int Run(GameFileSystem fs)
        {
            if (fs == null)
            {
                Console.Error.WriteLine(InstallLocator.LastSource);
                return 1;
            }
            GameVersion v = GameVersion.Identify(fs);
            Console.WriteLine("install:  {0}  (found via {1})", fs.GameDir, InstallLocator.LastSource);
            Console.WriteLine("version:  {0}  ({1}/{2} known files match{3})", v.Name, v.FilesMatched, v.FilesChecked,
                v.MainExeSha1 == null ? "" : ", SoulbringeVC.exe sha1 " + v.MainExeSha1);
            if (fs.Overlays.Count == 0)
                Console.WriteLine("mods:     none");
            for (int i = 0; i < fs.Overlays.Count; i++)
                Console.WriteLine("mod {0}:    {1}", i + 1, fs.Overlays[i]);
            int[] counts = new int[2];
            Count(fs, "data", counts);
            Console.WriteLine("data:     {0} files in {1} dirs", counts[0], counts[1]);
            counts = new int[2];
            Count(fs, "levels", counts);
            Console.WriteLine("levels:   {0} files in {1} dirs ({2} levels)", counts[0], counts[1], fs.ListDirectories("levels").Count);
            return 0;
        }

        // counts[0] files, counts[1] directories, recursively over all layers.
        static void Count(IFileSystem fs, string dir, int[] counts)
        {
            counts[0] += fs.ListFiles(dir).Count;
            foreach (string sub in fs.ListDirectories(dir))
            {
                counts[1]++;
                Count(fs, dir + "/" + sub, counts);
            }
        }
    }
}
