// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Text.Json;

namespace Soulbringer.WorldData
{
    // The cross-level index (`sbtool dossier` writes it as index.json): which scripts set / clear / read each
    // flag, which cutscenes fire where and when, where each character appears, the quest-log entries.
    public class WorldIndex
    {
        public int Version = LevelDossier.FormatVersion;
        public List<string> Levels = new List<string>();
        public SortedDictionary<string, FlagUse> Flags = new SortedDictionary<string, FlagUse>(System.StringComparer.OrdinalIgnoreCase);
        public List<CutsceneRef> Cutscenes = new List<CutsceneRef>();
        public SortedDictionary<string, List<string>> Characters = new SortedDictionary<string, List<string>>(System.StringComparer.OrdinalIgnoreCase);
        public SortedDictionary<string, string> QuestLog = new SortedDictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        public List<string> FlagsNeverSet = new List<string>();    // tested but never written by any script
        public List<string> FlagsNeverRead = new List<string>();   // written but never tested

        public string ToJson()
        {
            return JsonSerializer.Serialize(this, LevelDossier.JsonOptions());
        }
    }
}
