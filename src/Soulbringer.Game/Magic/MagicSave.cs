// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.Progress;
using Soulbringer.World;

namespace Soulbringer.Magic
{
    public static class MagicSave
    {
        public const int Limit = 32;

        // MISCSTART's stat modifier list (u32 count at +10, 0x4c-byte records from +14: g_obj_stat_modifier_count
        // 0x3556324, records 0x35559a4; save_write_misc 0x59bc70) from the live lists: the hero's ("P") and the
        // current level's persons' (WorldState.NpcModifiers). Each old record's place takes the next live record of
        // the same owner, so an unchanged list writes back byte for byte; new records follow. A record whose owner
        // has no live list stays while the file's level is still the one being played and the owner is one of its
        // persons (PSTART, the level's object table), and is dropped once a level was left (level_unload_objects_to_limbo
        // 0x58eec0 keeps only "P" records). A record whose owner is not on the level at all is dropped too: the
        // original's obj_stat_modifiers_tick_and_apply 0x46aa80 removes a record whose name matches no object on the
        // first frame after the load. NpcModifiers null (never synced) keeps every other object's record as it is.
        public static void Apply(WorldState world, SaveMainFile save)
        {
            if (save.Misc == null || save.Misc.Length < 14)
                return;
            int count = SaveBytes.GetInt(save.Misc, 10);
            int tail = 14 + count * StatModifier.Size;
            if (count < 0 || tail > save.Misc.Length)
                return;
            List<StatModifier> old = OriginalSave.Modifiers(save);
            // live records by owner, in their list order
            Dictionary<string, List<StatModifier>> live = new Dictionary<string, List<StatModifier>>(StringComparer.OrdinalIgnoreCase);
            List<string> owners = new List<string>();
            if (world.NpcModifiers != null)
            {
                foreach (StatModifier mod in world.NpcModifiers)
                {
                    List<StatModifier> l;
                    if (!live.TryGetValue(mod.Name, out l))
                    {
                        l = new List<StatModifier>();
                        live[mod.Name] = l;
                        owners.Add(mod.Name);
                    }
                    l.Add(mod);
                }
            }
            bool keepOthers = world.NpcModifiers == null || !world.LeftLevelSinceBase;
            // the level's objects as the file has them (0x46aa80 matches records against g_obj_table by stricmp)
            HashSet<string> onLevel = null;
            if (world.NpcModifiers != null)
            {
                onLevel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PersonRecord p in save.Persons)
                    onLevel.Add(p.Name);
            }
            Dictionary<string, int> used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<StatModifier> merged = new List<StatModifier>();
            int hero = 0;
            foreach (StatModifier modifier in old)
            {
                string name = modifier.Name;
                if (string.Equals(name, "P", StringComparison.OrdinalIgnoreCase))
                {
                    if (hero < world.Player.Stats.Modifiers.Count)
                        merged.Add(world.Player.Stats.Modifiers[hero++]);
                    continue;
                }
                List<StatModifier> mine;
                if (live.TryGetValue(name, out mine))
                {
                    int k;
                    used.TryGetValue(name, out k);
                    if (k < mine.Count)
                    {
                        merged.Add(mine[k]);
                        used[name] = k + 1;
                    }
                    continue;
                }
                if (keepOthers && (onLevel == null || onLevel.Contains(name)))
                    merged.Add(modifier);
            }
            while (hero < world.Player.Stats.Modifiers.Count)
                merged.Add(world.Player.Stats.Modifiers[hero++]);
            foreach (string owner in owners)
            {
                int k;
                used.TryGetValue(owner, out k);
                List<StatModifier> mine = live[owner];
                for (; k < mine.Count; k++)
                    merged.Add(mine[k]);
            }
            // the original's array holds 32 records (every add path refuses a 33rd); never write more
            if (merged.Count > Limit)
                merged.RemoveRange(Limit, merged.Count - Limit);
            byte[] data = new byte[14 + merged.Count * StatModifier.Size + save.Misc.Length - tail];
            Array.Copy(save.Misc, data, 14);
            SaveBytes.SetInt(data, 10, merged.Count);
            for (int i = 0; i < merged.Count; i++)
                Array.Copy(merged[i].Raw, 0, data, 14 + i * StatModifier.Size, StatModifier.Size);
            Array.Copy(save.Misc, tail, data, 14 + merged.Count * StatModifier.Size, save.Misc.Length - tail);
            save.Misc = data;
        }
    }
}
