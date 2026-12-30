// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.World
{
    // Additional menu metadata; the original five headers stay in save.dat. Quick marks the rebuild's quicksave slot
    // (F6/F9, docs/formats/savegame.md "Quicksave"): it sorts first in the save/load lists.
    public class SaveEntry : System.IComparable<SaveEntry>
    {
        public int CompareTo(SaveEntry other)
        {
            if (Quick != other.Quick) return Quick ? -1 : 1;
            return Id.CompareTo(other.Id);
        }
        public int Id;
        public string Name = "";
        public string Note = "";
        public string Source = "";
        public short PlayerLevel;
        public long Time;
        public bool Library;
        public bool Quick;
        // "original" | "decompile" | "rebuild" (SaveProvenance; docs/save-provenance.md). "" in entries written
        // before the field: SaveProvenance.Infer.
        public string Provenance = "";
        // NF-032: set (with the reasons) on a rebuild save the original will not load as the rebuild left it (persons
        // without a record, an s_ai.sav that could not be rebuilt, ...); absent = complete (docs/save-provenance.md).
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.List<string> Incomplete;

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsIncomplete { get { return Incomplete != null && Incomplete.Count > 0; } }
    }
}
