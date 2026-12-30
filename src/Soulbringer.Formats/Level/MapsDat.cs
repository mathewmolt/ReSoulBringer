// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Level
{
    // data/maps.dat: one line per level, whitespace separated: two-letter code, level directory,
    // map file name, name of the default start point (a record in the level's spos/tele files).
    public class MapsDatEntry
    {
        public string Code;
        public string Directory;
        public string MapFile;
        public string StartPoint;
    }

    public static class MapsDat
    {
        public static List<MapsDatEntry> Parse(string text)
        {
            List<MapsDatEntry> list = new List<MapsDatEntry>();
            string[] lines = text.Split('\n');
            foreach (string raw in lines)
            {
                string[] f = raw.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 3)
                    continue;
                MapsDatEntry e = new MapsDatEntry();
                e.Code = f[0];
                e.Directory = f[1];
                e.MapFile = f[2];
                e.StartPoint = f.Length > 3 ? f[3] : null;
                list.Add(e);
            }
            return list;
        }

        public static MapsDatEntry FindByDirectory(List<MapsDatEntry> list, string dir)
        {
            foreach (MapsDatEntry e in list)
            {
                if (string.Equals(e.Directory, dir, StringComparison.OrdinalIgnoreCase))
                    return e;
            }
            return null;
        }
    }
}
