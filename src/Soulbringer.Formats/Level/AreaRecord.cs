// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Level
{
    // One named area of areas.dat: a set of up to 32 axis rectangles in world units. Records are 0x128 bytes, little endian:
    //   +0x000  ushort[4] x N      rectangle i: x1, y1, x2, y2 (inclusive map units; the default whole-map area is 0,0,W*256-1,H*256-1)
    //   +0x100  int                number of rectangles N
    //   +0x108  char[32]           name, NUL terminated (bytes after the NUL are leftovers)
    // was: area_load_table_from_file (0x688d60), area_save_table_with_new_entry (0x688ba0)
    public class AreaRecord
    {
        public const int RecordSize = 0x128;
        public const int MaxRects = 32;

        public string Name;
        public int[][] Rects;   // each [x1, y1, x2, y2]

        public static List<AreaRecord> ReadAll(byte[] data)
        {
            List<AreaRecord> list = new List<AreaRecord>();
            int count = data.Length / RecordSize;     // the game stops at the first short read
            for (int i = 0; i < count; i++)
            {
                int o = i * RecordSize;
                AreaRecord a = new AreaRecord();
                int n = BitConverter.ToInt32(data, o + 0x100);
                if (n < 0 || n > MaxRects)
                    throw new FormatException("areas.dat record " + i + ": rect count " + n);
                a.Rects = new int[n][];
                for (int k = 0; k < n; k++)
                {
                    a.Rects[k] = new int[4];
                    for (int j = 0; j < 4; j++)
                        a.Rects[k][j] = BitConverter.ToUInt16(data, o + k * 8 + j * 2);
                }
                int end = o + 0x108;
                while (end < o + RecordSize && data[end] != 0)
                    end++;
                a.Name = Encoding.Latin1.GetString(data, o + 0x108, end - (o + 0x108));
                list.Add(a);
            }
            return list;
        }

        public bool Contains(int x, int y)
        {
            foreach (int[] r in Rects)
            {
                if (x >= r[0] && x <= r[2] && y >= r[1] && y <= r[3])
                    return true;
            }
            return false;
        }
    }
}
