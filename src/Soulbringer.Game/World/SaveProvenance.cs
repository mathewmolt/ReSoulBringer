// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Text.Json;

namespace Soulbringer.World
{
    // Who wrote a save's files (docs/save-provenance.md): the unmodified original exe (the reference every rebuild
    // load must handle), the original exe running the study's hook DLL during a playtest (untrusted), or this
    // rebuild (untrusted until checked in the original). Stored in entry.json as SaveEntry.Provenance.
    public static class SaveProvenance
    {
        public const string Original = "original";
        public const string Decompile = "decompile";
        public const string Rebuild = "rebuild";

        // The note `sb saves import` gives the saves copied from the untouched Steam install (build/pristine_save).
        public const string PristineNote = "pristine-Steam-save";

        // A decompile library save (savelib/<name>/meta.json). Only the pristine Steam saves are known to come from
        // the unmodified exe; every playtest capture (build/playtest_save, build/save_watch_snap) ran with hooks,
        // and anything that cannot be told apart is treated as untrusted.
        public static string FromLibraryMeta(JsonElement root)
        {
            JsonElement value;
            string note = root.TryGetProperty("note", out value) && value.ValueKind == JsonValueKind.String ? value.GetString() : "";
            string source = root.TryGetProperty("source", out value) && value.ValueKind == JsonValueKind.String ? value.GetString() : "";
            if (note == PristineNote) return Original;
            source = source.TrimEnd('/', '\\');
            if (source.EndsWith("pristine_save", StringComparison.Ordinal) && string.IsNullOrEmpty(note)) return Original;
            return Decompile;
        }

        public static string FromLibraryDir(string dir)
        {
            string meta = Path.Combine(dir, "meta.json");
            if (!File.Exists(meta)) return Decompile;
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(meta)))
                return FromLibraryMeta(doc.RootElement);
        }

        // Entries written before the field existed: library imports are untrusted until `sbtool savelib classify`,
        // anything else in the save directory was written by the rebuild.
        public static string Infer(SaveEntry e)
        {
            if (!string.IsNullOrEmpty(e.Provenance)) return e.Provenance;
            return e.Library ? Decompile : Rebuild;
        }

        public static string Label(string provenance)
        {
            if (provenance == Original) return "Original";
            if (provenance == Decompile) return "Decompile";
            if (provenance == Rebuild) return "Rebuild";
            return "";
        }
    }
}
