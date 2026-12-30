// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Text.Json;

namespace Soulbringer.WorldData
{
    // The "world dossier" of one level (`sbtool dossier`): everything the source data says about who is there,
    // what they do and say, which triggers start which cutscenes, dialogue and level changes, the items, and
    // the quest flags touched. Built from the original files only (DossierBuilder).
    public class LevelDossier
    {
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public string Level;
        public string Code;
        public string MapFile;
        public string StartPoint;
        public List<string> Scripts = new List<string>();
        public List<NpcDossier> Npcs = new List<NpcDossier>();
        public List<TriggerDossier> Triggers = new List<TriggerDossier>();
        public List<PointDossier> Teleports = new List<PointDossier>();
        public List<PointDossier> Points = new List<PointDossier>();   // spos / hexstone points the scripts use
        public List<PointDossier> Areas = new List<PointDossier>();
        public List<PointDossier> Cameras = new List<PointDossier>();
        public List<PointDossier> Doors = new List<PointDossier>();
        public List<ItemDossier> Items = new List<ItemDossier>();
        public List<string> FlagsRead = new List<string>();
        public List<string> FlagsSet = new List<string>();
        public List<string> Quest = new List<string>();
        public List<string> Unresolved = new List<string>();   // points, profiles, text keys the data does not resolve

        public static JsonSerializerOptions JsonOptions()
        {
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            o.WriteIndented = true;
            o.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
            return o;
        }

        public string ToJson()
        {
            return JsonSerializer.Serialize(this, JsonOptions());
        }

        public NpcDossier FindNpc(string id)
        {
            foreach (NpcDossier n in Npcs)
            {
                if (string.Equals(n.Id, id, System.StringComparison.OrdinalIgnoreCase))
                    return n;
            }
            return null;
        }
    }
}
