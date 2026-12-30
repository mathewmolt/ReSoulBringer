// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // A named static camera of cam.dat: one text line "ax,ay,az,bx,by,bz,name" (6 ints, then a 1..7 character name).
    // A is the camera position (a = g_camera_a_cur) and B the point it looks at (b = g_camera_b_cur); both are
    // x east, y south, z up in world units. At most 64 nodes per level. Used by cutscenes and scripts ("camon <name>").
    // was: gfx_camera_add_node_from_current (0x450964), console_cmd_camera (0x44e938), cam.dat load in level_finish_load_and_init (0x58f810)
    public class CamNode
    {
        public const int MaxNodes = 64;

        public int[] Eye = new int[3];
        public int[] Target = new int[3];
        public string Name;

        public static List<CamNode> Parse(string text)
        {
            List<CamNode> list = new List<CamNode>();
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string[] f = raw.Trim().Split(',');
                if (f.Length < 7)
                    continue;
                CamNode c = new CamNode();
                for (int i = 0; i < 3; i++)
                {
                    c.Eye[i] = int.Parse(f[i].Trim(), CultureInfo.InvariantCulture);
                    c.Target[i] = int.Parse(f[3 + i].Trim(), CultureInfo.InvariantCulture);
                }
                c.Name = f[6].Trim();
                list.Add(c);
            }
            return list;
        }
    }
}
