// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Items
{
    // One data/actions.dat entry (0x2c bytes at 0x365ea20): an action/spell, item actions carry their item's name.
    public class ActionDef
    {
        public int Id;                 // +0x0: the spell/action id (spell_use_by_index)
        public string Item;            // +0x4: obj.dat template name, null for "#" (spells, weapon moves)
        public string LabelKey;        // +0x24: objact.uni key of the shown name ("act035" = "Eat")
        public string DescKey;         // +0x8
        public int Cost;               // +0xc
        public uint Flags;             // +0x10: eight 0/1 -> bits 0x2, 0x1, 0x4, 0x8, 0x10, 0x20, 0x40, 0x80; four more -> 0x100..0x800
        public int WeaponClass;        // +0x14: dagger/M1H/F1H 1, M2H 2, MSL 3, else 0
        public int Word16;             // +0x16
        public string Anim;            // +0x18: Special model/animation (MOAL1), null for "#"
        public int Word1C, TargetMode, Word20;   // +0x1c, +0x1e (0 self anim, 1/7 self, 2/8 target, 6 door), +0x20
        public string Group28;         // +0x28
        public int SpecialId;          // rebuild: the item special (400..) this spell action was made from (Magic.ItemSpecials); 0 none
    }

    // data/actions.dat: "START id name label desc n f f f f f f f f class n anim n n n str f f f f END".
    // was: action_list_load (0x40d8d0)
    public class ActionsDat
    {
        public List<ActionDef> All = new List<ActionDef>();
        // Ids 0..0x51 are the item actions (spell_init_def_record_kind2 0x416044 binds them to their template by
        // name); the weapon-move lines with item names (mace, club ...) are other kinds, not listed here.
        public const int ItemActionLimit = 0x52;

        public static ActionsDat Parse(string text)
        {
            ActionsDat a = new ActionsDat();
            string[] t = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int p = 0;
            while (p < t.Length)
            {
                if (t[p] != "START")
                {
                    p++;
                    continue;
                }
                int end = Array.IndexOf(t, "END", p);
                if (end < 0 || end - p < 24)
                    break;
                int q = p + 1;
                ActionDef d = new ActionDef();
                d.Id = Int(t[q++]);
                d.Item = Str(t[q++]);
                d.LabelKey = Str(t[q++]);
                d.DescKey = Str(t[q++]);
                d.Cost = Int(t[q++]);
                uint[] bits = { 0x2, 0x1, 0x4, 0x8, 0x10, 0x20, 0x40, 0x80 };
                for (int i = 0; i < 8; i++)
                {
                    if (Int(t[q++]) != 0)
                        d.Flags |= bits[i];
                }
                string c = t[q++].ToUpperInvariant();
                d.WeaponClass = c == "DAGGER" || c == "M1H" || c == "F1H" ? 1 : c == "M2H" ? 2 : c == "MSL" ? 3 : 0;
                d.Word16 = Int(t[q++]);
                d.Anim = Str(t[q++]);
                d.Word1C = Int(t[q++]);
                d.TargetMode = Int(t[q++]);
                d.Word20 = Int(t[q++]);
                d.Group28 = Str(t[q++]);
                for (int i = 0; i < 4; i++)
                {
                    if (Int(t[q++]) != 0)
                        d.Flags |= 0x100u << i;
                }
                a.All.Add(d);
                p = end + 1;
            }
            return a;
        }

        // The item actions of a template, in file order (the original's per-item list at 0x359f50c is filled by
        // id; matching is by name, so e.g. the five flute lines all land on the flute).
        public List<ActionDef> ForItem(string name)
        {
            List<ActionDef> l = new List<ActionDef>();
            foreach (ActionDef d in All)
            {
                if (d.Id < ItemActionLimit && d.Item != null && string.Equals(d.Item, name, StringComparison.OrdinalIgnoreCase))
                    l.Add(d);
            }
            l.Sort(delegate(ActionDef x, ActionDef y) { return x.Id.CompareTo(y.Id); });
            return l;
        }

        // Ids of the weapons' special moves (spell_init_def_record_kind40, 400..0x19b) and moves (spell_def_init_action_from_table,
        // 0x200..0x2b5), and of the spells (spell_init_def_runtime, 0x100..0x14c, filed by spellbook in +0x28).
        public const int SpecialFirst = 400, SpecialLast = 0x19b, MoveFirst = 0x200, MoveLast = 0x2b5;
        public const int SpellFirst = 0x100, SpellLast = 0x14c;

        // Everything the original lists for a template in its per-item action list (0x359f50c, filled by
        // misc_record_queue_index in init order = id order): item actions, weapon special moves and weapon moves.
        public List<ActionDef> ForItemAll(string name)
        {
            List<ActionDef> l = new List<ActionDef>();
            foreach (ActionDef d in All)
            {
                bool bound = d.Id < ItemActionLimit || (d.Id >= SpecialFirst && d.Id <= SpecialLast) || (d.Id >= MoveFirst && d.Id <= MoveLast);
                if (bound && d.Item != null && string.Equals(d.Item, name, StringComparison.OrdinalIgnoreCase))
                    l.Add(d);
            }
            l.Sort(delegate(ActionDef x, ActionDef y) { return x.Id.CompareTo(y.Id); });
            return l;
        }

        // The spells of one spellbook ("medicines"), in id order. was: spell_register_in_spellbook (0x41a484)
        public List<ActionDef> ForSchool(string school)
        {
            List<ActionDef> l = new List<ActionDef>();
            foreach (ActionDef d in All)
            {
                if (d.Id >= SpellFirst && d.Id <= SpellLast && d.Group28 != null && string.Equals(d.Group28, school, StringComparison.OrdinalIgnoreCase))
                    l.Add(d);
            }
            l.Sort(delegate(ActionDef x, ActionDef y) { return x.Id.CompareTo(y.Id); });
            return l;
        }

        // The order spell_init_all_defs (0x68f430) registers the spells (spell_init_def_runtime 0x416664 ->
        // spell_register_in_spellbook 0x41a484 -> misc_ushort_list_push 0x41a83c appends to the book's list).
        // The HUD action column of a spellbook lists them in this order (ui_build_hovered_item_spell_menu_entries 0x41ea30).
        public static readonly int[] SpellRegistrationOrder = {
            0x12f, 0x104, 0x13e, 0x110, 0x121, 0x11f, 0x102, 0x13b, 0x105, 0x10a, 0x11c, 0x124, 0x10e, 0x115, 0x130, 0x10c,
            0x12b, 0x144, 0x12d, 0x10b, 0x140, 0x122, 0x112, 0x11a, 0x134, 0x147, 0x131, 0x107, 0x103, 0x108, 0x126, 0x132,
            0x111, 0x113, 0x117, 0x129, 0x11e, 0x13c, 0x106, 0x136, 0x109, 0x143, 0x139, 0x146, 0x120, 0x145, 0x142, 0x119,
            0x118, 0x10f, 0x123, 0x141, 0x116, 0x125, 0x13f, 0x12e, 0x114, 0x127, 0x11b, 0x10d, 0x133, 0x128, 0x101, 0x100,
            0x11d, 0x12a, 0x12c, 0x135, 0x137, 0x138, 0x13a, 0x13d, 0x148, 0x149, 0x14a, 0x14b, 0x14c };

        // The spells of one spellbook in the original's per-book list order (SpellRegistrationOrder).
        public List<ActionDef> ForSchoolRegistered(string school)
        {
            List<ActionDef> l = ForSchool(school);
            l.Sort(delegate(ActionDef x, ActionDef y) { return Rank(x.Id).CompareTo(Rank(y.Id)); });
            return l;
        }

        static int Rank(int id)
        {
            int i = Array.IndexOf(SpellRegistrationOrder, id);
            return i >= 0 ? i : SpellRegistrationOrder.Length + id;
        }

        static string Str(string s)
        {
            return s == "#" ? null : s;
        }

        static int Int(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
    }
}
