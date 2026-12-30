// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;

namespace Soulbringer.Tools
{
    // sbtool gallery --check [--warnings]: loads every model, character (with every clip of its type) and texture
    // page the gallery shows, prints counts per kind and per group and lists every failure. Exit 1 on failures.
    public static class GalleryTool
    {
        public static int Check(IFileSystem fs, string[] args)
        {
            bool warnings = Array.IndexOf(args, "--warnings") >= 0;
            GalleryCheck r = GalleryCheck.Run(fs);
            List<string> groups = new List<string>(r.PerGroup.Keys);
            groups.Sort(StringComparer.Ordinal);
            foreach (string g in groups)
                Console.WriteLine("  {0,-10} {1,5} entries", g, r.PerGroup[g]);
            if (warnings)
            {
                foreach (string w in r.Warnings)
                    Console.WriteLine("warning: " + w);
            }
            foreach (string f in r.Failures)
                Console.WriteLine("FAILED: " + f);
            Console.WriteLine("gallery: models {0} ({1} triangles, {2} with missing pages), characters {3} ({4} parts), clips {5}, texture pages {6}, warnings {7}, failures {8}",
                r.Models, r.ModelTriangles, r.ModelsMissingPages, r.Characters, r.CharacterParts, r.Clips, r.Textures, r.Warnings.Count, r.Failures.Count);
            return r.Failures.Count == 0 ? 0 : 1;
        }
    }
}
