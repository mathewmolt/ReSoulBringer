// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.World
{
    // One hex stone of the travel network (script AddHexStone, saved in s_script.sav HEX_STONE_START).
    public class HexStone
    {
        public string Name;       // "FAITH"
        public string Level;      // level directory of the arrival point ("faith")
        public int Kind;          // Earth / Elemental: which map art shows it
        public int X, Y;          // marker top-left on the 1024x768 map art (a 30x30 marker; the art's triangle is under it)
        public string Text;       // "hs0001" (unused by the game)
        public bool Active;       // ActivateHexStone: drawn and clickable
        public string Point;      // arrival point "FS_HEXSTONE" (tele.dat/hexstone.dat; tnames.dat gives its name)

        public const int Earth = 0, Elemental = 1;
    }

    // g_hex_stone_record_list (0x1e786a4). The original pushes each AddHexStone at the list head, so the list (and the
    // save) is in reverse script order; Stones keeps that order. was: misc_hex_stone_record_list_add (0x5f3260),
    // misc_named_list_mark_by_name (ActivateHexStone), script_cb_cond_hsactive_hex_stone_record_field_0x14 (HSACTIVE-)
    public class HexStoneList
    {
        public List<HexStone> Stones = new List<HexStone>();

        public HexStone Find(string name)
        {
            for (int i = 0; i < Stones.Count; i++)
            {
                if (string.Equals(Stones[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return Stones[i];
            }
            return null;
        }

        // AddHexStone name kind x y text point: refused (false) when the name exists or the kind is not
        // earth/elemental. level: the arrival point's level directory (maps.dat code = first two letters).
        public bool Add(string name, string kind, int x, int y, string text, string point, string level)
        {
            if (Find(name) != null)
                return false;
            int k;
            if (string.Equals(kind, "earth", StringComparison.OrdinalIgnoreCase))
                k = HexStone.Earth;
            else if (string.Equals(kind, "elemental", StringComparison.OrdinalIgnoreCase))
                k = HexStone.Elemental;
            else
                return false;
            HexStone s = new HexStone();
            s.Name = name;
            s.Kind = k;
            s.X = x;
            s.Y = y;
            s.Text = text;
            s.Point = point;
            s.Level = level;
            Stones.Insert(0, s);
            return true;
        }

        public bool Activate(string name)
        {
            HexStone s = Find(name);
            if (s == null)
                return false;
            s.Active = true;
            return true;
        }

        public bool IsActive(string name)
        {
            HexStone s = Find(name);
            return s != null && s.Active;
        }

        // The stone whose arrival point lies on level `dir` (null: none).
        public HexStone OnLevel(string dir)
        {
            for (int i = 0; i < Stones.Count; i++)
            {
                if (string.Equals(Stones[i].Level, dir, StringComparison.OrdinalIgnoreCase))
                    return Stones[i];
            }
            return null;
        }
    }
}
