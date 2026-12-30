// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // rtr.dat: gives a placed object (found by x, y and model name) its script id and message. Three lines per record:
    //   14480,23829,cratey      x, y of the placement, model name
    //   none                    id      (xform +0x30; "none" = no id)
    //   c_r_empty;              message (xform +0x2c; "none;" = no message), e.g. container contents "c_r_er_knife;"
    // was: xform_set_message_and_id_by_pos_and_model_name (0x49ea2c), loop FUN_0049e8d0, writer xform_save_rtr_dat (0x49eaf0)
    public class RtrRecord
    {
        public int X;
        public int Y;
        public string Model;
        public string Id;
        public string Message;

        public static List<RtrRecord> Parse(string text)
        {
            List<RtrRecord> list = new List<RtrRecord>();
            string[] lines = text.Replace("\r", "").Split('\n');
            int i = 0;
            while (i + 2 < lines.Length)
            {
                string[] n = lines[i].Split(',');
                if (n.Length < 3)
                {
                    i++;
                    continue;
                }
                RtrRecord r = new RtrRecord();
                r.X = int.Parse(n[0].Trim(), CultureInfo.InvariantCulture);
                r.Y = int.Parse(n[1].Trim(), CultureInfo.InvariantCulture);
                r.Model = n[2].Trim();
                r.Id = lines[i + 1].Trim();
                r.Message = lines[i + 2].Trim();
                list.Add(r);
                i += 3;
            }
            return list;
        }
    }
}
