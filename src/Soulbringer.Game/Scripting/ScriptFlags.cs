// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // The game's one flag table: name -> 16-bit value. A flag "is set" when it exists, whatever its value
    // (`Add gd_X` adds it with 0; `IF gd_X` is then true). Prefixes are only naming conventions of the script
    // authors (gd_/gt_/gg_/mj_/f_/xp_ ...); every flag is global and survives level changes; ClearFlags empties the
    // table (demo.s). Names compare case-insensitively. Saved with the game (later work).
    // was: g_flags with flags_add / flags_set_value / flags_find / flags_global_remove / flags_remove_by_prefix /
    // flags_clear_global (0x5f7f30)
    public class ScriptFlags
    {
        public const int MaxFlags = 2000;   // "CFlags::Add() - Flag NOT added, out of flag space"
        public SortedDictionary<string, short> Values = new SortedDictionary<string, short>(StringComparer.OrdinalIgnoreCase);

        public bool Has(string name)
        {
            return Values.ContainsKey(name);
        }

        // 0 when missing (flags_find_id_by_name).
        public short Get(string name)
        {
            short v;
            return Values.TryGetValue(name, out v) ? v : (short)0;
        }

        // Add name [value]: creates the flag; an existing flag keeps its value (flags_add).
        public void Add(string name, short value)
        {
            if (!Values.ContainsKey(name) && Values.Count < MaxFlags)
                Values[name] = value;
        }

        // Set name value: creates or overwrites.
        public void Set(string name, short value)
        {
            if (Values.ContainsKey(name))
                Values[name] = value;
            else
                Add(name, value);
        }

        // AddTo name delta: creates with delta when missing.
        public void AddTo(string name, short delta)
        {
            unchecked
            {
                Values[name] = (short)(Get(name) + delta);
            }
        }

        public void Remove(string name)
        {
            Values.Remove(name);
        }

        public void RemoveMany(string prefix)
        {
            List<string> doomed = new List<string>();
            foreach (string k in Values.Keys)
            {
                if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    doomed.Add(k);
            }
            foreach (string k in doomed)
                Values.Remove(k);
        }

        public void Clear()
        {
            Values.Clear();
        }
    }
}
