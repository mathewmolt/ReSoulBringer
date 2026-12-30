// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;
using Soulbringer.Formats.Save;

namespace Soulbringer.Combat
{
    // The ten sequence ("combo") records exactly as the original keeps them (0x365cf3c, 10 x 0x2b0 bytes, saved raw in
    // MACSTART after the 16 action slots). Spec: docs/mechanics/combo-screen.md.
    //   +0x000 wchar name[256]        (the tab's name; HUD sequence slot label)
    //   +0x200 int   loop             (0x6b88f4 on the screen: the marked row, -1 none; passed to the attack renderer)
    //   +0x204 int   count            (0..15)
    //   +0x208 int   id[15]           (actions.dat ids)
    //   +0x244 byte  group[16]        (the source item's obj.dat group)
    //   +0x254 short record[16]       (its record)
    //   +0x274 int   identified[15]   (the source item's +0x49 & 2: which of its two names the row shows)
    // The editing operations reproduce the original's code byte for byte, quirks included (a drag inside the list
    // copies, the removal does not shift the identified flags, it reads one entry past the count).
    // was: ui_slot_list_drop_item (0x62d1e8), ui_drag_release_off_widget (0x62c8d4), ui_sequence_screen_handle_input
    // (0x441580), misc_reset_slot_table (0x664740), ui_create_save_slot_name_label (0x657010)
    public class ComboBook
    {
        public const int Slots = 10, Size = 0x2b0, Rows = 15, NameChars = 0x100;
        public const int OffLoop = 0x200, OffCount = 0x204, OffId = 0x208, OffGroup = 0x244, OffRecord = 0x254, OffFlag = 0x274;
        public const int NameMax = 0x10;   // the name label's character limit (misc_set_field_804(label, 0x10))

        public byte[] Raw = new byte[Slots * Size];
        public List<int>[] Lists;          // the move-id lists CombatSystem.Combos runs (kept equal to the records)

        public ComboBook()
        {
            Reset();
        }

        // misc_reset_slot_table (new game): every name empty, loop -1, count 0, ids and flags 0.
        public void Reset()
        {
            Array.Clear(Raw, 0, Raw.Length);
            for (int k = 0; k < Slots; k++)
                SaveBytes.SetInt(Raw, k * Size + OffLoop, -1);
            Sync();
        }

        public static ComboBook FromMacros(byte[] macros, int offset)
        {
            ComboBook b = new ComboBook();
            if (macros != null && macros.Length >= offset + Slots * Size)
                Array.Copy(macros, offset, b.Raw, 0, Slots * Size);
            return b;
        }

        // A reset book holding these id lists (a world that was never loaded from a save).
        public static ComboBook FromLists(List<int>[] lists)
        {
            ComboBook b = new ComboBook();
            for (int k = 0; lists != null && k < Slots && k < lists.Length; k++)
            {
                if (lists[k] == null)
                    continue;
                int n = Math.Min(lists[k].Count, Rows);
                b.SetI(k, OffCount, n);
                for (int i = 0; i < n; i++)
                    b.SetI(k, OffId + i * 4, lists[k][i]);
            }
            return b;
        }

        // Writes the records that differ from the file's (an unedited book leaves the file byte-identical).
        public void WriteTo(byte[] macros, int offset)
        {
            if (macros == null || macros.Length < offset + Slots * Size)
                return;
            for (int k = 0; k < Slots; k++)
            {
                if (!new ReadOnlySpan<byte>(Raw, k * Size, Size).SequenceEqual(new ReadOnlySpan<byte>(macros, offset + k * Size, Size)))
                    Array.Copy(Raw, k * Size, macros, offset + k * Size, Size);
            }
        }

        int I(int k, int off) { return SaveBytes.GetInt(Raw, k * Size + off); }
        void SetI(int k, int off, int v) { SaveBytes.SetInt(Raw, k * Size + off, v); }

        public int Count(int k) { return I(k, OffCount); }
        public int Loop(int k) { return I(k, OffLoop); }
        public int Id(int k, int i) { return I(k, OffId + i * 4); }
        public int Group(int k, int i) { return Raw[k * Size + OffGroup + i]; }
        public int Record(int k, int i) { return SaveBytes.GetUShort(Raw, k * Size + OffRecord + i * 2); }
        public int Identified(int k, int i) { return I(k, OffFlag + i * 4); }

        // The count the lists and the HUD use (a corrupt record is clamped).
        public int Length(int k)
        {
            return Math.Min(Math.Max(Count(k), 0), Rows);
        }

        public List<int> Ids(int k)
        {
            List<int> l = new List<int>();
            for (int i = 0; i < Length(k); i++)
                l.Add(Id(k, i));
            return l;
        }

        // Copies the records into Lists in place (the combat system holds the same list objects).
        public void Sync()
        {
            if (Lists == null)
                return;
            for (int k = 0; k < Slots && k < Lists.Length; k++)
            {
                if (Lists[k] == null)
                    Lists[k] = new List<int>();
                Lists[k].Clear();
                Lists[k].AddRange(Ids(k));
            }
        }

        public string Name(int k)
        {
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < NameChars; i++)
            {
                char c = (char)SaveBytes.GetUShort(Raw, k * Size + i * 2);
                if (c == 0)
                    break;
                s.Append(c);
            }
            return s.ToString();
        }

        // crt_wcscpy into the record: the characters, a terminator; the rest of the old name stays behind it.
        public void SetName(int k, string name)
        {
            name = name ?? "";
            if (name.Length > NameChars - 1)
                name = name.Substring(0, NameChars - 1);
            for (int i = 0; i < name.Length; i++)
                SaveBytes.SetUShort(Raw, k * Size + i * 2, name[i]);
            SaveBytes.SetUShort(Raw, k * Size + name.Length * 2, 0);
        }

        // The original's title case (0x441580 / 0x43f770): the first letter and every letter after a space upper,
        // the rest lower, over Latin-1 plus oe/OE.
        public static string TitleCase(string s)
        {
            char[] c = s.ToCharArray();
            bool upper = true;
            for (int i = 0; i < c.Length; i++)
            {
                c[i] = upper ? Upper(c[i]) : Lower(c[i]);
                upper = c[i] == ' ';
            }
            return new string(c);
        }

        static char Upper(char c)
        {
            if ((c >= 'a' && c <= 'z') || (c >= 0xe0 && c <= 0xf6) || (c >= 0xf8 && c <= 0xff)) return (char)(c - 0x20);
            if (c == 0x153) return (char)0x152;
            return c;
        }

        static char Lower(char c)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 0xc0 && c <= 0xd6) || (c >= 0xd8 && c <= 0xdf)) return (char)(c + 0x20);
            if (c == 0x152) return (char)0x153;
            return c;
        }

        // "<pan189 title-cased><k+1>" ("Combo1"): an empty tab's name, written into the record when the screen shows it.
        public static string DefaultName(int k, string comboText)
        {
            return TitleCase(comboText ?? "") + (k + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // ui_create_save_slot_name_label / select_slot: a tab with an empty name gets the default one.
        public void EnsureName(int k, string comboText)
        {
            if (SaveBytes.GetUShort(Raw, k * Size) == 0)
                SetName(k, DefaultName(k, comboText));
        }

        // Enter in the name label: the title-cased text, or the default when empty.
        public void CommitName(int k, string typed, string comboText)
        {
            if (!string.IsNullOrEmpty(typed))
                SetName(k, TitleCase(typed));
            else
                SetName(k, DefaultName(k, comboText));
        }

        // A source slot (the item's action entry) dropped on row `row`: written at that row when it is inside the list,
        // else appended. Returns the row written. (ui_slot_list_drop_item, source branch)
        public int DropNew(int k, int row, int id, int group, int record, int identified)
        {
            if (row < 0 || row >= Rows)
                return -1;
            bool inside = true;
            int count = Count(k);
            if (count == -1)
            {
                SetI(k, OffCount, 0);
                inside = false;
                count = 0;
            }
            int idx = row;
            if (idx >= count)
            {
                inside = false;
                idx = count;
            }
            if (idx < 0 || idx >= Rows)
                return -1;
            Raw[k * Size + OffGroup + idx] = (byte)group;
            SaveBytes.SetUShort(Raw, k * Size + OffRecord + idx * 2, (ushort)record);
            SetI(k, OffId + idx * 4, (ushort)id);
            SetI(k, OffFlag + idx * 4, identified & 2);
            if (!inside)
                SetI(k, OffCount, Count(k) + 1);
            Sync();
            return idx;
        }

        // A row dragged onto another row: the entry is copied there (overwriting it), or appended past the end; the
        // source row stays. (ui_slot_list_drop_item, list branch)
        public int DropMove(int k, int dst, int src)
        {
            if (dst == src || dst < 0 || dst >= Rows || src < 0 || src >= Rows)
                return -1;
            int count = Count(k);
            if (count == 0 || src >= count)
                return -1;
            bool inside = true;
            int idx = dst;
            if (idx >= count)
            {
                inside = false;
                idx = count;
            }
            if (idx < 0 || idx >= Rows)
                return -1;
            Raw[k * Size + OffGroup + idx] = Raw[k * Size + OffGroup + src];
            SaveBytes.SetUShort(Raw, k * Size + OffRecord + idx * 2, (ushort)Record(k, src));
            SetI(k, OffId + idx * 4, Id(k, src));
            SetI(k, OffFlag + idx * 4, Identified(k, src));
            if (!inside)
                SetI(k, OffCount, Count(k) + 1);
            Sync();
            return idx;
        }

        // A row dropped off every widget: removed, the later rows move up (reading one entry past the count, as the
        // original), the identified flags are not moved; the loop mark follows. (ui_drag_release_off_widget, mode 0xc)
        public bool Remove(int k, int row)
        {
            int count = Count(k);
            if (row < 0 || row >= count)
                return false;
            int b = k * Size;
            for (int j = row; j < count; j++)
            {
                SaveBytes.SetUShort(Raw, b + OffRecord + j * 2, SaveBytes.GetUShort(Raw, b + OffRecord + (j + 1) * 2));
                Raw[b + OffGroup + j] = Raw[b + OffGroup + j + 1];
                SetI(k, OffId + j * 4, I(k, OffId + (j + 1) * 4));
            }
            SetI(k, OffCount, count - 1);
            if (Count(k) == -1)
                SetI(k, OffLoop, -1);
            int sel = Loop(k);
            if (sel != -1 && sel >= row)
                SetI(k, OffLoop, sel - 1);
            Sync();
            return true;
        }

        // A click on a row's loop cell: marks it, or clears the mark when it is the marked one. Rows past the count
        // do nothing. (ui_sequence_screen_handle_input, SUB buttons)
        public bool ToggleLoop(int k, int row)
        {
            int count = Count(k);
            if (count <= 0 || row < 0 || row >= count)
                return false;
            SetI(k, OffLoop, row == Loop(k) ? -1 : row);
            return true;
        }
    }
}
