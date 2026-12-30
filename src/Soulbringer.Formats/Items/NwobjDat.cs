// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Items
{
    // One child line of a nwobj.dat object: an item created inside the (container) parent when it is spawned.
    public class WorldObjectChild
    {
        public string Template;
        public string Label;
        public int Quantity;      // +0x08: written to the item's +0x4a
        public int Condition;     // +0x0c: written raw to the item's +0xe (not a percentage)
    }

    // One nwobj.dat world object (CNewWorldObjectManager node, 0x34 bytes): an item placed on a level at a fixed
    // position, spawned when the level is entered (Auto) or when a script / a searched barrel reveals it.
    public class WorldObjectDef
    {
        public string Template;   // +0x00 obj.dat id
        public string Label;      // +0x04 the label scripts and rtr.dat `c_r_<label>` use
        public string Level;      // +0x0c level directory
        public int Quantity;      // +0x08
        public int X, Y;          // +0x10 / +0x14 map position
        public int ZOffset;       // +0x18 added to the ground height (-1: none)
        public int Auto;          // +0x20, copied to enabled +0x24: 1 = spawned on level entry ("AUTO-PLACE")
        public int Condition;     // +0x1c percent of the template's max condition
        public List<WorldObjectChild> Children = new List<WorldObjectChild>();   // file order
    }

    // data/nwobj.dat: a count, then per object "template label level quantity x y z auto childcount condition"
    // followed by childcount lines "template label quantity condition" (whitespace separated). Kept in file order;
    // the original prepends every node (and every child) to its list, so it walks both in reverse file order:
    // spawning, child insertion into the container and the save's CHAR_WOBJ_MAN list all run last line first.
    // docs/formats/savegame.md 7, docs/mechanics/world-items.md.
    // was: world_obj_list_load_nwobj_dat (0x600120), misc_named_object_collection_read_from_stream (0x600370)
    public static class NwobjDat
    {
        public static List<WorldObjectDef> Parse(string text)
        {
            string[] t = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int p = 0;
            int count = Int(t, ref p);
            List<WorldObjectDef> list = new List<WorldObjectDef>(count);
            for (int i = 0; i < count && p < t.Length; i++)
            {
                WorldObjectDef d = new WorldObjectDef();
                d.Template = t[p++];
                d.Label = t[p++];
                d.Level = t[p++];
                d.Quantity = Int(t, ref p);
                d.X = Int(t, ref p);
                d.Y = Int(t, ref p);
                d.ZOffset = Int(t, ref p);
                d.Auto = Int(t, ref p);
                int children = Int(t, ref p);
                d.Condition = Int(t, ref p);
                for (int k = 0; k < children; k++)
                {
                    WorldObjectChild c = new WorldObjectChild();
                    c.Template = t[p++];
                    c.Label = t[p++];
                    c.Quantity = Int(t, ref p);
                    c.Condition = Int(t, ref p);
                    d.Children.Add(c);
                }
                list.Add(d);
            }
            return list;
        }

        static int Int(string[] t, ref int p)
        {
            if (p >= t.Length)
                throw new FormatException("nwobj.dat: unexpected end");
            return int.Parse(t[p++], NumberStyles.Integer, CultureInfo.InvariantCulture);
        }
    }
}
