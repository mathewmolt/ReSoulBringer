// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Items
{
    // data/obj.dat: whitespace separated "START <group> ... END" records, three ';'-terminated number lists near
    // the end. Records are numbered per group in file order (the save files store group + record).
    // was: objmgr_load_objects_table (0x5e37a0), objmgr_record_read_from_stream (0x5e3c50)
    public class ObjDat
    {
        public const int GroupCount = 8;
        public List<ItemDef>[] Groups = new List<ItemDef>[GroupCount];
        public List<ItemDef> All = new List<ItemDef>();
        Dictionary<string, ItemDef> byName = new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase);

        public ObjDat()
        {
            for (int i = 0; i < GroupCount; i++)
                Groups[i] = new List<ItemDef>();
        }

        // First template with this name over groups 0..7 (misc_find_name_in_groups), or null.
        public ItemDef Find(string name)
        {
            ItemDef d;
            return byName.TryGetValue(name, out d) ? d : null;
        }

        public ItemDef Get(int group, int record)
        {
            if (group < 0 || group >= GroupCount || record < 0 || record >= Groups[group].Count)
                return null;
            return Groups[group][record];
        }

        // Item records in a save name their model by its place in data/iobjs.dat ("MODELS=n", then one .ob file a line, one
        // model each), a list read once for the whole game; a model that is not in it is record 0.
        // was: map_entity_models_load_iobjs_dat (0x540e40), the lookup of map_entity_models_reset_and_relink (0x4c71e0)
        public void IndexModels(string iobjs)
        {
            Dictionary<string, int> at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] lines = iobjs.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int n = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                string name = lines[i].Trim();
                if (name.Length > 0)
                    at.TryAdd(name, n++);
            }
            foreach (ItemDef d in All)
            {
                int k;
                d.ModelIndex = at.TryGetValue(d.Model + ".ob", out k) ? k : 0;
            }
        }

        public static ObjDat Parse(string text)
        {
            ObjDat o = new ObjDat();
            List<string> tok = Tokens(text);
            int p = 0;
            while (p < tok.Count && tok[p] == "START")
            {
                int group = Int(tok[p + 1]);
                p += 2;
                ItemDef d = new ItemDef();
                // One shipped record (mscroll_firefly) is a number short; the original's stream reads drift over it
                // (its fields come out shifted). Here every field reads leniently and the record ends at its END.
                int end = tok.IndexOf("END", p);
                if (end < 0)
                    throw new FormatException("obj.dat: END missing");
                List<string> rec = tok.GetRange(p, end - p);
                while (rec.Count < 128)
                    rec.Add("0");
                ReadRecord(d, rec, 0);
                p = end + 1;
                if (group < 0 || group >= GroupCount)
                    continue;
                d.Group = group;
                d.Record = o.Groups[group].Count;
                o.Groups[group].Add(d);
            }
            // byName keeps the first match in group order 0..7, like the lookups.
            for (int g = 0; g < GroupCount; g++)
            {
                foreach (ItemDef d in o.Groups[g])
                {
                    o.All.Add(d);
                    if (!o.byName.ContainsKey(d.Name))
                        o.byName[d.Name] = d;
                }
            }
            return o;
        }

        static int ReadRecord(ItemDef d, List<string> t, int p)
        {
            d.TextId = t[p++];
            d.AltTextId = t[p++];
            if (Int(t[p++]) != 0) d.Flags |= 0x2000;
            if (Int(t[p++]) != 0) d.Flags |= 0x100000;
            d.Kind = Int(t[p++]) & 0xff;
            d.Name = t[p++];
            d.Image2D = t[p++];
            d.Model = t[p++];
            d.UnidTextId = t[p++];
            d.UnidDescId = t[p++];
            uint[] five = { 0x1, 0x2, 0x10, 0x8, 0x4 };
            for (int i = 0; i < 5; i++)
            {
                if (Int(t[p++]) != 0) d.Flags |= five[i];
            }
            int sel = Int(t[p++]);
            if (sel >= 0 && sel <= 5)
                d.Flags |= 0x4000u << sel;
            d.MaxCondition = Int(t[p++]);
            for (int i = 0; i < 7; i++)
            {
                if (Int(t[p++]) != 0) d.Flags |= 0x20u << i;
            }
            d.Weight = Int(t[p++]);
            d.Value = Int(t[p++]);
            d.MaxStack = Int(t[p++]) & 0xff;
            if (Int(t[p++]) != 0) d.Flags |= 0x1000;
            d.Byte51 = Int(t[p++]) & 0xff;
            d.ContainerSlots = Int(t[p++]) & 0xff;
            d.BodySlot = Int(t[p++]) & 0xff;
            d.Depth = Int(t[p++]) & 0xff;
            d.Kind56 = Int(t[p++]) & 0xff;
            d.Word58 = Int(t[p++]);
            d.Armour = Int(t[p++]);
            for (int i = 0; i < 3; i++)
                d.Resist[i] = Float(t[p++]);
            d.MaxCharges = Int(t[p++]);
            for (int row = 0; row < 20; row++)
            {
                for (int col = 0; col < 4; col++)
                {
                    if (Int(t[p++]) != 0) d.UseFlags[col] |= 1u << row;
                }
            }
            d.IntE4 = Int(t[p++]);
            d.IntE8 = Int(t[p++]);
            if (CountSemis(t, p) < 3)
                return p;
            d.ListA = List(t, ref p);
            d.ListB = List(t, ref p);
            d.ListC = List(t, ref p);
            d.IntEC = Int(At(t, p++));
            d.FloatF0 = Float(At(t, p++));
            d.FloatF4 = Float(At(t, p++));
            return p;
        }

        // Numbers up to the ';' token (at most 15 kept, like the original).
        static short[] List(List<string> t, ref int p)
        {
            List<short> v = new List<short>();
            while (p < t.Count && t[p] != ";")
            {
                if (v.Count < 15)
                    v.Add((short)Int(t[p]));
                p++;
            }
            p++;
            return v.ToArray();
        }

        // ';' is its own token (the lists are read with getline up to ';').
        static List<string> Tokens(string text)
        {
            List<string> list = new List<string>();
            string[] parts = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string s in parts)
            {
                string rest = s;
                while (rest.Length > 0)
                {
                    int k = rest.IndexOf(';');
                    if (k < 0)
                    {
                        list.Add(rest);
                        break;
                    }
                    if (k > 0)
                        list.Add(rest.Substring(0, k));
                    list.Add(";");
                    rest = rest.Substring(k + 1);
                }
            }
            return list;
        }

        static string At(List<string> t, int p)
        {
            return p < t.Count ? t[p] : "0";
        }

        static int CountSemis(List<string> t, int p)
        {
            int n = 0;
            for (int i = p; i < t.Count; i++)
            {
                if (t[i] == ";")
                    n++;
            }
            return n;
        }

        // istream >> int: the leading integer of the token (0 when none).
        static int Int(string s)
        {
            int i = 0, v = 0;
            bool neg = false;
            if (i < s.Length && (s[i] == '-' || s[i] == '+'))
            {
                neg = s[i] == '-';
                i++;
            }
            while (i < s.Length && s[i] >= '0' && s[i] <= '9')
            {
                v = v * 10 + (s[i] - '0');
                i++;
            }
            return neg ? -v : v;
        }

        static float Float(string s)
        {
            float f;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : 0.0f;
        }
    }
}
