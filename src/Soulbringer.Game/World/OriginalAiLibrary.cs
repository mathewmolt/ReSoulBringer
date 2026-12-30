// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;

namespace Soulbringer.World
{
    // The original-provenance saves (docs/save-provenance.md) parsed for the s_ai.sav writer (docs/formats/savegame.md
    // 5.7): the dead bodies a person killed in the rebuild is written as. Parses are cached per directory until its
    // s_ai.sav changes.
    public static class OriginalAiLibrary
    {
        class Entry
        {
            public DateTime Stamp;
            public long Length;
            public SaveGameFiles Files;
            public AiSaveFile Ai;
            public List<AiDeadBodySample> Bodies;
            public string LevelSlotsKey;
        }

        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>(StringComparer.Ordinal);
        static readonly object gate = new object();

        static Entry Get(string dir)
        {
            string ai = Path.Combine(dir, SaveGameFiles.AiName);
            if (!File.Exists(ai) || !File.Exists(Path.Combine(dir, SaveGameFiles.MainName)) || !File.Exists(Path.Combine(dir, SaveGameFiles.ScriptName)))
                return null;
            FileInfo fi = new FileInfo(ai);
            lock (gate)
            {
                Entry e;
                if (cache.TryGetValue(dir, out e) && e.Stamp == fi.LastWriteTimeUtc && e.Length == fi.Length)
                    return e;
                e = new Entry { Stamp = fi.LastWriteTimeUtc, Length = fi.Length };
                try
                {
                    e.Files = SaveGameFiles.ReadDirectory(dir);
                    e.Ai = OriginalSave.ParseAi(e.Files);
                }
                catch (Exception)
                {
                    e.Ai = null;
                }
                if (e.Ai != null && e.Ai.Actors.Count != AiSaveLayout.ActorsOf(e.Files.Main))
                    e.Ai = null;
                cache[dir] = e;
                return e;
            }
        }

        // Every dead body (no link, no task, s_main hp <= 0) of the original saves, with its name and level.
        public static List<AiDeadBodySample> Bodies(IList<string> dirs, List<string> levelSlots)
        {
            List<AiDeadBodySample> list = new List<AiDeadBodySample>();
            if (dirs == null)
                return list;
            string slotsKey = string.Join("|", levelSlots ?? new List<string>());
            List<string> sorted = new List<string>(dirs);
            sorted.Sort(StringComparer.Ordinal);
            foreach (string d in sorted)
            {
                Entry e = Get(d);
                if (e == null || e.Ai == null)
                    continue;
                lock (gate)
                {
                    if (e.Bodies == null || e.LevelSlotsKey != slotsKey)
                    {
                        SaveMainFile m = e.Files.Main;
                        List<string> names = new List<string>(), levels = new List<string>();
                        List<bool> dead = new List<bool>();
                        foreach (PersonRecord r in m.Persons)
                        {
                            names.Add(r.Name);
                            levels.Add(m.LevelName());
                            dead.Add(r.Hp <= 0);
                        }
                        for (int g = 0; g < m.LevelLimbo.Count; g++)
                            for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                            {
                                LimboPersonRecord r = m.Limbo(g, i);
                                names.Add(r.Name);
                                levels.Add(levelSlots != null && g < levelSlots.Count ? levelSlots[g] : "#" + g);
                                dead.Add(r.Hp <= 0);
                            }
                        e.Bodies = AiDeadBodySample.Collect(e.Ai, names, levels, dead, d);
                        e.LevelSlotsKey = slotsKey;
                    }
                    list.AddRange(e.Bodies);
                }
            }
            return list;
        }
    }
}
