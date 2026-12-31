// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Save
{
    public class SaveFlag
    {
        public string Name;
        public short Value;
    }

    // One CHAR_WOBJ_MAN entry: a nwobj.dat world object (placed item / container) and whether it is enabled and
    // already spawned into its level (CNewWorldObjectManager node +0x24 / +0x28).
    public class SaveWorldObject
    {
        public string Template;
        public string Label;
        public int Enabled;
        public int Placed;
    }

    public class SaveQuest
    {
        public string Id;       // "ql001"
        public string Title;    // qltext key "qlt001"
        public string Body;     // qltext key "qlb001"
        public int State;       // node +0xc (1 when added by QLAdd)
        public int Extra;       // node +0x10
    }

    // data/save/save<N>/s_script.sav: the GREG_LOGIC block (save_write_greg_logic_section 0x59dab4). Flags,
    // world objects and the quest log are decoded; everything else is kept as raw byte runs between them, so an
    // unedited file round-trips byte-identical. Spec: docs/formats/savegame.md 4.
    // One HEX_STONE_START record (misc_load_hex_stone_record_list 0x5fdb20): the hex-stone list of the travel map.
    public class SaveHexStone
    {
        public string Name;     // +0  "FAITH"
        public string Level;    // +4  level directory "faith" (from the arrival point's maps.dat code)
        public int Kind;        // +8  0 earth, 1 elemental
        public short X, Y;      // +0xc/+0xe marker top-left on the 1024x768 map art
        public string Text;     // +0x10 "hs0001" (unused text key)
        public int Active;      // +0x14 ActivateHexStone: shown and clickable on the map
        public string Point;    // +0x18 arrival point "FS_HEXSTONE"
    }

    public class SaveScriptFile
    {
        public byte[] Head;       // GREG_LOGIC_START .. "FLAGS_START\0"
        public List<SaveFlag> Flags = new List<SaveFlag>();
        public byte[] Gap1;       // "FLAGS_END\0" .. "CHAR_WOBJ_MAN_START\0"
        public List<SaveWorldObject> WorldObjects = new List<SaveWorldObject>();
        public byte[] Gap2;       // "CHAR_WOBJ_MAN_END\0" .. "QUESTLOG_START\0" (charsets, charinfo, script names, door keys, profiles, macros)
        public List<SaveQuest> Quests = new List<SaveQuest>();
        public byte[] Gap3;       // "QUESTLOG_END\0" .. "HEX_STONE_START\0" (null: no hex-stone section, all in Tail)
        public List<SaveHexStone> HexStones = new List<SaveHexStone>();   // in file order (the original's list head first)
        public byte[] Tail;       // "HEX_STONE_END\0" (or "QUESTLOG_END\0") .. GREG_LOGIC_END (compass list, message pump, swapped models)

        const string FlagsStart = "FLAGS_START\0";
        const string FlagsEnd = "FLAGS_END\0";
        const string WobjStart = "CHAR_WOBJ_MAN_START\0";
        const string WobjEnd = "CHAR_WOBJ_MAN_END\0";
        const string QuestStart = "QUESTLOG_START\0";
        const string QuestEnd = "QUESTLOG_END\0";
        const string HexStart = "HEX_STONE_START\0";
        const string HexEnd = "HEX_STONE_END\0";

        // Player model stage (g_player_stage_name 0x1e4cfc8) in Head after the tag and 2 + 7 + 6 dwords: u16 strlen
        // (without the NUL), then the name and its NUL; a zero length (no name: pcstage1) has no string.
        // was: save_write_greg_logic_section (0x59dab4) / save_read_greg_logic_section (0x59f424)
        const int StageOffset = 17 + 4 * 15;

        public string StageName()
        {
            if (Head == null || Head.Length < StageOffset + 2)
                return null;
            int len = SaveBytes.GetUShort(Head, StageOffset);
            return len == 0 ? null : Encoding.Latin1.GetString(Head, StageOffset + 2, len);
        }

        // Rewrites the stage name in Head (null or "": none); every other byte stays as it was.
        public void SetStageName(string name)
        {
            if (Head == null || Head.Length < StageOffset + 2)
                return;
            int oldLen = SaveBytes.GetUShort(Head, StageOffset);
            int oldEnd = StageOffset + 2 + (oldLen == 0 ? 0 : oldLen + 1);
            byte[] s = string.IsNullOrEmpty(name) ? new byte[0] : Encoding.Latin1.GetBytes(name);
            int newEnd = StageOffset + 2 + (s.Length == 0 ? 0 : s.Length + 1);
            byte[] h = new byte[newEnd + Head.Length - oldEnd];
            Array.Copy(Head, h, StageOffset);
            SaveBytes.SetUShort(h, StageOffset, s.Length);
            if (s.Length != 0)
            {
                s.CopyTo(h, StageOffset + 2);
                h[newEnd - 1] = 0;
            }
            Array.Copy(Head, oldEnd, h, newEnd, Head.Length - oldEnd);
            Head = h;
        }

        public static SaveScriptFile Read(byte[] data)
        {
            SaveScriptFile f = new SaveScriptFile();
            SaveCursor c = new SaveCursor(data);
            if (!c.Peek("GREG_LOGIC_START\0"))
                throw new FormatException("script save: no GREG_LOGIC_START");
            int at = c.Find(FlagsStart, 0);
            if (at < 0)
                throw new FormatException("script save: no FLAGS_START");
            f.Head = c.Take(at + FlagsStart.Length);
            int n = c.Int32();
            for (int i = 0; i < n; i++)
            {
                SaveFlag fl = new SaveFlag();
                fl.Name = Lp(c);
                fl.Value = (short)c.UInt16();
                f.Flags.Add(fl);
            }
            if (!c.Peek(FlagsEnd))
                throw new FormatException("script save: FLAGS_END expected");
            f.Gap1 = c.Take(c.Find(WobjStart, c.Pos) + WobjStart.Length - c.Pos);
            n = c.Int32();
            for (int i = 0; i < n; i++)
            {
                SaveWorldObject o = new SaveWorldObject();
                o.Template = Lp(c);
                o.Label = Lp(c);
                o.Enabled = c.Int32();
                o.Placed = c.Int32();
                f.WorldObjects.Add(o);
            }
            if (!c.Peek(WobjEnd))
                throw new FormatException("script save: CHAR_WOBJ_MAN_END expected");
            f.Gap2 = c.Take(c.Find(QuestStart, c.Pos) + QuestStart.Length - c.Pos);
            n = c.Int32();
            for (int i = 0; i < n; i++)
            {
                SaveQuest q = new SaveQuest();
                q.Id = Lp(c);
                q.Title = Lp(c);
                q.Body = Lp(c);
                q.State = c.Int32();
                q.Extra = c.Int32();
                f.Quests.Add(q);
            }
            if (!c.Peek(QuestEnd))
                throw new FormatException("script save: QUESTLOG_END expected");
            int hex = c.Find(HexStart, c.Pos);
            if (hex >= 0)
            {
                f.Gap3 = c.Take(hex + HexStart.Length - c.Pos);
                n = c.Int32();
                for (int i = 0; i < n; i++)
                {
                    SaveHexStone h = new SaveHexStone();
                    h.Name = Lp(c);
                    h.Level = Lp(c);
                    h.Kind = c.Int32();
                    h.X = (short)c.UInt16();
                    h.Y = (short)c.UInt16();
                    h.Text = Lp(c);
                    h.Active = c.Int32();
                    h.Point = Lp(c);
                    f.HexStones.Add(h);
                }
                if (!c.Peek(HexEnd))
                    throw new FormatException("script save: HEX_STONE_END expected");
            }
            f.Tail = c.Take(data.Length - c.Pos);
            return f;
        }

        public byte[] Write()
        {
            SaveWriter w = new SaveWriter();
            w.Bytes(Head);
            w.Int32(Flags.Count);
            for (int i = 0; i < Flags.Count; i++)
            {
                WriteLp(w, Flags[i].Name);
                w.UInt16((ushort)Flags[i].Value);
            }
            w.Bytes(Gap1);
            w.Int32(WorldObjects.Count);
            for (int i = 0; i < WorldObjects.Count; i++)
            {
                WriteLp(w, WorldObjects[i].Template);
                WriteLp(w, WorldObjects[i].Label);
                w.Int32(WorldObjects[i].Enabled);
                w.Int32(WorldObjects[i].Placed);
            }
            w.Bytes(Gap2);
            w.Int32(Quests.Count);
            for (int i = 0; i < Quests.Count; i++)
            {
                WriteLp(w, Quests[i].Id);
                WriteLp(w, Quests[i].Title);
                WriteLp(w, Quests[i].Body);
                w.Int32(Quests[i].State);
                w.Int32(Quests[i].Extra);
            }
            if (Gap3 != null)
            {
                w.Bytes(Gap3);
                w.Int32(HexStones.Count);
                for (int i = 0; i < HexStones.Count; i++)
                {
                    SaveHexStone h = HexStones[i];
                    WriteLp(w, h.Name);
                    WriteLp(w, h.Level);
                    w.Int32(h.Kind);
                    w.UInt16((ushort)h.X);
                    w.UInt16((ushort)h.Y);
                    WriteLp(w, h.Text);
                    w.Int32(h.Active);
                    WriteLp(w, h.Point);
                }
            }
            w.Bytes(Tail);
            return w.ToArray();
        }

        // HEXCOMPLIST stays in Tail so unrelated message-pump/model bytes remain unchanged.
        public List<string> CompassNames()
        {
            List<string> names = new List<string>();
            if (Tail == null) return names;
            SaveCursor c = new SaveCursor(Tail);
            int at = c.Find("HEXCOMPLIST_START\0", 0);
            if (at < 0) return names;
            c.Pos = at;
            c.Tag("HEXCOMPLIST_START\0");
            int n = c.Int32();
            for (int k = 0; k < n; k++)
            {
                c.Tag("HEXCOMP_START\0");
                names.Add(Lp(c));
                c.Tag("HEXCOMP_END\0");
            }
            c.Tag("HEXCOMPLIST_END\0");
            return names;
        }

        public void SetCompassNames(List<string> names)
        {
            if (Tail == null) return;
            SaveCursor c = new SaveCursor(Tail);
            int at = c.Find("HEXCOMPLIST_START\0", 0);
            if (at < 0) return;
            int end = c.Find("HEXCOMPLIST_END\0", at);
            if (end < 0) throw new FormatException("script save: no HEXCOMPLIST_END");
            end += "HEXCOMPLIST_END\0".Length;
            SaveWriter w = new SaveWriter();
            w.Bytes(c.Take(at));
            w.Tag("HEXCOMPLIST_START\0");
            w.Int32(names.Count);
            foreach (string name in names)
            {
                w.Tag("HEXCOMP_START\0");
                WriteLp(w, name);
                w.Tag("HEXCOMP_END\0");
            }
            w.Tag("HEXCOMPLIST_END\0");
            c.Pos = end;
            w.Bytes(c.Take(Tail.Length - end));
            Tail = w.ToArray();
        }

        // The scripts every game has loaded since its start (LoadScript in eriv.s and setup.s).
        static readonly string[] SharedScripts =
        {
            "setup.s", "macros.s", "chars.s", "doors.s", "shops.s", "demo.s", "common.s", "hexstns.s", "xp.s", "hcompass.s",
        };

        // The loaded script files inside Gap2: "SCRIPT_START\0", u16 count, the names, "SCRIPT_END\0". A load drops every
        // script and reads these files instead. was: script_write_unique_name_block (0x6029c0),
        // script_read_block_list_from_file (0x602db4)
        public List<string> ScriptNames()
        {
            int start, end;
            return ScriptNames(out start, out end);
        }

        // start / end: the block's body in Gap2, from the count to the last name.
        List<string> ScriptNames(out int start, out int end)
        {
            List<string> names = new List<string>();
            start = end = -1;
            if (Gap2 == null) return names;
            SaveCursor c = new SaveCursor(Gap2);
            int at = c.Find("SCRIPT_START\0", 0);
            if (at < 0) return names;
            c.Pos = start = at + "SCRIPT_START\0".Length;
            int count = c.UInt16();
            for (int i = 0; i < count; i++)
                names.Add(Lp(c));
            end = c.Pos;
            c.Tag("SCRIPT_END\0");
            return names;
        }

        // Puts the script of `level` in the place of the level script the list has (the one that is not shared); a list
        // with none or several of them stays as it is. All 396 sample saves of the original name their own level's.
        // Until 2026-12-30 the rebuild kept the template's eriv.s, and the original ran none of the level's scenes until
        // the hero had left the level and come back.
        public void SetLevelScript(string level)
        {
            int start, end;
            List<string> names = ScriptNames(out start, out end);
            List<int> own = new List<int>();
            for (int i = 0; i < names.Count; i++)
            {
                if (Array.IndexOf(SharedScripts, names[i].ToLowerInvariant()) < 0)
                    own.Add(i);
            }
            string script = level.ToLowerInvariant() + ".s";
            if (own.Count != 1 || names[own[0]] == script)
                return;
            names[own[0]] = script;
            SaveCursor c = new SaveCursor(Gap2);
            SaveWriter w = new SaveWriter();
            w.Bytes(c.Take(start));
            w.UInt16((ushort)names.Count);
            foreach (string name in names)
                WriteLp(w, name);
            c.Pos = end;
            w.Bytes(c.Take(Gap2.Length - end));
            Gap2 = w.ToArray();
        }

        // The CHAR_PROFMAN section inside Gap2: u32 count, per profile lp name, "CHAR_PROF_START\0", u32 +0x10, u16 n +
        // n bytes (+0x1c, n = 0: NULL), u32 +0x28, "CHAR_PROF_END\0". was: char_profile_manager_load (0x602604)
        public List<SaveProfile> Profiles()
        {
            List<int[]> at;
            return Profiles(out at);
        }

        // at[i] = { offset of the +0x10 dword, offset of the +0x28 dword } in Gap2.
        List<SaveProfile> Profiles(out List<int[]> at)
        {
            var result = new List<SaveProfile>();
            at = new List<int[]>();
            if (Gap2 == null) return result;
            var c = new SaveCursor(Gap2);
            int start = c.Find("CHAR_PROFMAN_START\0", 0);
            if (start < 0) return result;
            c.Pos = start;
            c.Tag("CHAR_PROFMAN_START\0");
            int count = c.Int32();
            if (count < 0 || count > Gap2.Length / 4) throw new FormatException("script save: bad profile count");
            for (int i = 0; i < count; i++)
            {
                SaveProfile p = new SaveProfile();
                p.Name = Lp(c);
                if (!c.Peek("CHAR_PROF_START\0"))
                    break;   // the loader skips such an entry; none in the samples
                c.Tag("CHAR_PROF_START\0");
                int known = c.Pos;
                p.Known = c.Int32();
                int n = c.UInt16();
                p.Portrait = n == 0 ? null : Lp0(c.Take(n));
                int destiny = c.Pos;
                p.Destiny = c.Int32();
                c.Tag("CHAR_PROF_END\0");
                result.Add(p);
                at.Add(new[] { known, destiny });
            }
            return result;
        }

        static string Lp0(byte[] b)
        {
            int n = b.Length;
            while (n > 0 && b[n - 1] == 0)
                n--;
            return Encoding.Latin1.GetString(b, 0, n);
        }

        // Writes the portraits (+0x1c, ChangeProfilePortrait) of the named profiles: u16 strlen + 1, then the name and
        // its NUL; null is a zero length with no bytes (char_profile_save_to_file 0x6024a4). Only a portrait that
        // differs is rewritten, so every other byte, and a save whose portraits are unchanged, stays as read.
        public void SetProfilePortraits(IEnumerable<SaveProfile> profiles)
        {
            List<int[]> at;
            List<SaveProfile> have = Profiles(out at);
            bool[] change = new bool[have.Count];
            string[] portrait = new string[have.Count];
            foreach (SaveProfile p in profiles)
            {
                for (int i = 0; i < have.Count; i++)
                {
                    if (!string.Equals(have[i].Name, p.Name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    change[i] = !string.Equals(have[i].Portrait, p.Portrait, StringComparison.Ordinal);
                    portrait[i] = p.Portrait;
                    break;
                }
            }
            // Last record first, so the offsets of the earlier ones stay valid while the section grows or shrinks.
            for (int i = have.Count - 1; i >= 0; i--)
            {
                if (!change[i])
                    continue;
                int start = at[i][0] + 4;   // the u16 length after the +0x10 dword
                int end = at[i][1];         // the +0x28 dword after the string
                byte[] s = portrait[i] == null ? new byte[0] : Encoding.Latin1.GetBytes(portrait[i]);
                int n = portrait[i] == null ? 0 : s.Length + 1;
                byte[] g = new byte[Gap2.Length - (end - start) + 2 + n];
                Array.Copy(Gap2, g, start);
                SaveBytes.SetUShort(g, start, n);
                if (n != 0)
                {
                    s.CopyTo(g, start + 2);
                    g[start + 2 + s.Length] = 0;
                }
                Array.Copy(Gap2, end, g, start + 2 + n, Gap2.Length - end);
                Gap2 = g;
            }
        }

        // Writes the identified and destiny flags of the named profiles in place (the record layout, the portrait
        // strings and the profiles not listed stay as read).
        public void SetProfileFlags(IEnumerable<SaveProfile> profiles)
        {
            List<int[]> at;
            List<SaveProfile> have = Profiles(out at);
            foreach (SaveProfile p in profiles)
            {
                for (int i = 0; i < have.Count; i++)
                {
                    if (!string.Equals(have[i].Name, p.Name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    BitConverter.TryWriteBytes(new Span<byte>(Gap2, at[i][0], 4), p.Known);
                    BitConverter.TryWriteBytes(new Span<byte>(Gap2, at[i][1], 4), p.Destiny);
                    break;
                }
            }
        }

        // The CHARINFO section inside Gap2 (g_npc_info_list 0x35565c4, one node per AddCharacter): "CHARINFO_START\0",
        // u16 count, per node "CHAR_START\0", lp name (+0), lp +4 (0 = NULL), lp archetype (+8), u32 +0xc, +0x10,
        // +0x14 (spawned once), +0x18 (1 good, 0 bad), "CHAR_END\0"; "CHARINFO_END\0". The loader prepends each node,
        // so the list order flips on every load. was: misc_save_charinfo_block (0x673f90), misc_save_char_record
        // (0x6713b0), char_info_list_load_from_file (0x673d50), char_data_load_from_file (0x671150)
        public List<SaveCharInfo> CharInfos()
        {
            List<int> at;
            return CharInfos(out at);
        }

        // at[i] = offset in Gap2 of record i's +0xc dword (the four dwords follow it).
        List<SaveCharInfo> CharInfos(out List<int> at)
        {
            var result = new List<SaveCharInfo>();
            at = new List<int>();
            if (Gap2 == null) return result;
            var c = new SaveCursor(Gap2);
            int start = c.Find("CHARINFO_START\0", 0);
            if (start < 0) return result;
            c.Pos = start;
            c.Tag("CHARINFO_START\0");
            int count = (short)c.UInt16();
            for (int i = 0; i < count; i++)
            {
                if (!c.Peek("CHAR_START\0"))
                    break;   // the loader stops reading the record there; none in the samples
                c.Tag("CHAR_START\0");
                SaveCharInfo r = new SaveCharInfo();
                r.Name = Lp(c);
                r.Mcap = OptLp(c);
                r.Profile = OptLp(c);
                at.Add(c.Pos);
                r.Field0c = c.Int32();
                r.Field10 = c.Int32();
                r.Spawned = c.Int32();
                r.Good = c.Int32();
                c.Tag("CHAR_END\0");
                result.Add(r);
            }
            return result;
        }

        static string OptLp(SaveCursor c)
        {
            int len = c.UInt16();
            if (len == 0)
                return null;
            byte[] b = c.Take(len);
            int n = len;
            while (n > 0 && b[n - 1] == 0)
                n--;
            return Encoding.Latin1.GetString(b, 0, n);
        }

        // Writes the alignment (+0x18) of every CHARINFO node whose name (stricmp, as misc_list_set_node_field18 keys
        // it) is in `good`, in place; only a value that differs is touched, so an unchanged table stays as read.
        // was: npc_set_alignment_by_name (0x5f6588) -> misc_list_set_node_field18
        public void SetCharAlignments(IDictionary<string, bool> good)
        {
            if (good == null || good.Count == 0)
                return;
            List<int> at;
            List<SaveCharInfo> have = CharInfos(out at);
            for (int i = 0; i < have.Count; i++)
            {
                bool g;
                if (have[i].Name == null || !good.TryGetValue(have[i].Name, out g))
                    continue;
                int v = g ? 1 : 0;
                if (have[i].Good == v)
                    continue;
                BitConverter.TryWriteBytes(new Span<byte>(Gap2, at[i] + 12, 4), v);
            }
        }

        // Marks a person as made (+0x14): PlaceC then looks for its record and does not make it, with its kit, once more.
        // was: obj_spawn_npc_from_info (0x613ff0)
        public void SetCharSpawned(ICollection<string> names)
        {
            List<int> at;
            List<SaveCharInfo> have = CharInfos(out at);
            for (int i = 0; i < have.Count; i++)
                if (have[i].Name != null && names.Contains(have[i].Name))
                    BitConverter.TryWriteBytes(new Span<byte>(Gap2, at[i] + 8, 4), 1);
        }

        // was: script_swap_model_list_load (0x5fa890), save_write_cswapmodel_record (0x5fa844).
        public List<SaveModelSwap> ModelSwaps()
        {
            var result = new List<SaveModelSwap>();
            if (Tail == null) return result;
            var c = new SaveCursor(Tail);
            int at = c.Find("CSWAPMODELLIST_START\0", 0);
            if (at < 0) return result;
            c.Pos = at;
            c.Tag("CSWAPMODELLIST_START\0");
            int count = c.Int32();
            if (count < 0 || count > Tail.Length / 4) throw new FormatException("script save: bad model-swap count");
            for (int i = 0; i < count; i++) {
                c.Tag("CSWAPMODEL_START\0");
                result.Add(new SaveModelSwap { Person = ModelString(c), Model = ModelString(c) });
                c.Tag("CSWAPMODEL_END\0");
            }
            c.Tag("CSWAPMODELLIST_END\0");
            return result;
        }

        public void SetModelSwaps(List<SaveModelSwap> swaps)
        {
            if (Tail == null) return;
            var c = new SaveCursor(Tail);
            int at = c.Find("CSWAPMODELLIST_START\0", 0);
            if (at < 0) return;
            int end = c.Find("CSWAPMODELLIST_END\0", at);
            if (end < 0) throw new FormatException("script save: no CSWAPMODELLIST_END");
            end += "CSWAPMODELLIST_END\0".Length;
            var w = new SaveWriter();
            w.Bytes(c.Take(at));
            w.Tag("CSWAPMODELLIST_START\0");
            w.Int32(swaps.Count);
            foreach (SaveModelSwap swap in swaps) {
                w.Tag("CSWAPMODEL_START\0");
                WriteModelString(w, swap.Person);
                WriteModelString(w, swap.Model);
                w.Tag("CSWAPMODEL_END\0");
            }
            w.Tag("CSWAPMODELLIST_END\0");
            c.Pos = end;
            w.Bytes(c.Take(Tail.Length - end));
            Tail = w.ToArray();
        }

        // Unlike HEXCOMP's Lp, save_write_counted_string (0x616c88) excludes the NUL
        // from the count and writes no string bytes at all for a zero count.
        static string ModelString(SaveCursor c)
        {
            int n = c.UInt16();
            if (n == 0) return "";
            byte[] data = c.Take(n + 1);
            if (data[n] != 0) throw new FormatException("script save: unterminated model string");
            return Encoding.Latin1.GetString(data, 0, n);
        }

        static void WriteModelString(SaveWriter w, string value)
        {
            byte[] data = Encoding.Latin1.GetBytes(value ?? "");
            if (data.Length > ushort.MaxValue) throw new FormatException("script save: model string too long");
            w.UInt16((ushort)data.Length);
            if (data.Length == 0) return;
            w.Bytes(data);
            w.Out.Add(0);
        }

        // u16 (strlen + 1), then the string and its NUL.
        static string Lp(SaveCursor c)
        {
            int len = c.UInt16();
            byte[] b = c.Take(len);
            int n = len;
            while (n > 0 && b[n - 1] == 0)
                n--;
            return Encoding.Latin1.GetString(b, 0, n);
        }

        static void WriteLp(SaveWriter w, string s)
        {
            byte[] b = Encoding.Latin1.GetBytes(s);
            w.UInt16((ushort)(b.Length + 1));
            w.Bytes(b);
            w.Out.Add(0);
        }
    }
}
