// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // A named point/rectangle from tele.dat, spos.dat or hexstone.dat (same text layout):
    //   x,y,angle,w,h        (map units: 256 per cell; angle in radians)
    //   NAME
    //   MESSAGE              ("NULL" when none)
    // was: map_load_tele_spos_hexstone (0x4a2700)
    public class PointRecord
    {
        public int X;
        public int Y;
        public float Angle;
        public int W;
        public int H;
        public string Name;
        public string Message;

        public static List<PointRecord> Parse(string text)
        {
            List<PointRecord> list = new List<PointRecord>();
            string[] lines = text.Replace("\r", "").Split('\n');
            int i = 0;
            while (i + 2 < lines.Length)
            {
                string[] n = lines[i].Split(',');
                if (n.Length < 5)
                {
                    i++;
                    continue;
                }
                PointRecord r = new PointRecord();
                r.X = int.Parse(n[0].Trim(), CultureInfo.InvariantCulture);
                r.Y = int.Parse(n[1].Trim(), CultureInfo.InvariantCulture);
                r.Angle = float.Parse(n[2].Trim(), CultureInfo.InvariantCulture);
                r.W = int.Parse(n[3].Trim(), CultureInfo.InvariantCulture);
                r.H = int.Parse(n[4].Trim(), CultureInfo.InvariantCulture);
                r.Name = lines[i + 1].Trim();
                r.Message = lines[i + 2].Trim();
                list.Add(r);
                i += 3;
            }
            return list;
        }

        public static PointRecord Find(List<PointRecord> list, string name)
        {
            foreach (PointRecord r in list)
            {
                if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
            return null;
        }
    }
}
