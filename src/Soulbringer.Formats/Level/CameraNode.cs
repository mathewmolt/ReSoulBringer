// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // A named scripted-camera shot from levels/<dir>/cam.dat, one per line:
    //   eyeX,eyeY,eyeZ,targetX,targetY,targetZ,name      (world units, z up)
    // Lines that don't have 6 numbers and a name are skipped, like the original's fscanf loop.
    // was: level_load_cam_invis_models (0x598bf0); docs/mechanics/camera.md A8
    public class CameraNode
    {
        public int EyeX;
        public int EyeY;
        public int EyeZ;
        public int TargetX;
        public int TargetY;
        public int TargetZ;
        public string Name;

        public static List<CameraNode> Parse(string text)
        {
            List<CameraNode> list = new List<CameraNode>();
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string[] f = lines[i].Trim().Split(',');
                if (f.Length < 7 || f[6].Length == 0)
                    continue;
                int[] v = new int[6];
                bool ok = true;
                for (int k = 0; k < 6; k++)
                {
                    if (!int.TryParse(f[k].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[k]))
                        ok = false;
                }
                if (!ok)
                    continue;
                CameraNode n = new CameraNode();
                n.EyeX = v[0];
                n.EyeY = v[1];
                n.EyeZ = v[2];
                n.TargetX = v[3];
                n.TargetY = v[4];
                n.TargetZ = v[5];
                n.Name = f[6].Trim();
                list.Add(n);
            }
            return list;
        }

        // Case-insensitive lookup like the original's name search; null when missing.
        public static CameraNode Find(List<CameraNode> nodes, string name)
        {
            if (nodes == null)
                return null;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (string.Compare(nodes[i].Name, name, true, CultureInfo.InvariantCulture) == 0)
                    return nodes[i];
            }
            return null;
        }
    }
}
