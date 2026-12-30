// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Save;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/save-provenance.md: original / decompile / rebuild saves stay distinguishable.
    public class SaveProvenanceTests
    {
        static string Meta(string source, string note)
        {
            return "{\"slot\":\"save0\",\"display_name\":\"X\",\"source\":\"" + source + "\",\"note\":\"" + note + "\"}";
        }

        static string FromMeta(string json)
        {
            using (JsonDocument d = JsonDocument.Parse(json)) return SaveProvenance.FromLibraryMeta(d.RootElement);
        }

        [Fact]
        public void LibraryMetaClassifiesOnlyPristineSavesAsOriginal()
        {
            Assert.Equal(SaveProvenance.Original, FromMeta(Meta("/x/build/pristine_save", "pristine-Steam-save")));
            Assert.Equal(SaveProvenance.Decompile, FromMeta(Meta("/x/build/playtest_save", "playtest 2026-10-19")));
            Assert.Equal(SaveProvenance.Decompile, FromMeta(Meta("/x/build/save_watch_snap/save", "playtest 2026-10-17")));
            Assert.Equal(SaveProvenance.Decompile, FromMeta(Meta("/x/build/save_watch_snap/save", "copy of before-x, gold edited")));
            Assert.Equal(SaveProvenance.Decompile, FromMeta("{\"slot\":\"save0\"}"));
        }

        [Fact]
        public void OldEntriesInferAndLabelsAreShort()
        {
            Assert.Equal(SaveProvenance.Decompile, SaveProvenance.Infer(new SaveEntry { Library = true }));
            Assert.Equal(SaveProvenance.Rebuild, SaveProvenance.Infer(new SaveEntry()));
            Assert.Equal(SaveProvenance.Original, SaveProvenance.Infer(new SaveEntry { Library = true, Provenance = "original" }));
            Assert.Equal("Original", SaveProvenance.Label("original"));
            Assert.Equal("Decompile", SaveProvenance.Label("decompile"));
            Assert.Equal("Rebuild", SaveProvenance.Label("rebuild"));
            Assert.NotEqual(SaveLoadMenu.ProvenanceColour("original").R, SaveLoadMenu.ProvenanceColour("rebuild").R);
        }

        [Fact]
        public void ClassifyKeepsLibraryClassOnlyWhileTheFilesAreUnchanged()
        {
            string temp = Path.Combine(Path.GetTempPath(), "sb-provenance-" + Guid.NewGuid().ToString("N"));
            try
            {
                string lib = Path.Combine(temp, "lib"), saves = Path.Combine(temp, "saves");
                string[] names = { "pristine", "playtest" };
                for (int i = 0; i < names.Length; i++)
                {
                    string src = Path.Combine(lib, names[i], "save", "save0");
                    Directory.CreateDirectory(src);
                    File.WriteAllText(Path.Combine(lib, names[i], "meta.json"), i == 0 ? Meta("/x/build/pristine_save", "pristine-Steam-save") : Meta("/x/build/playtest_save", "playtest"));
                    File.WriteAllText(Path.Combine(src, SaveGameFiles.MainName), "main" + i);
                    File.WriteAllText(Path.Combine(src, SaveGameFiles.ScriptName), "script" + i);
                    File.WriteAllText(Path.Combine(src, SaveGameFiles.AiName), "ai" + i);
                    string slot = Path.Combine(saves, "save" + (5 + i));
                    Directory.CreateDirectory(slot);
                    foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(slot, Path.GetFileName(f)));
                    File.WriteAllText(Path.Combine(slot, "entry.json"), "{\"Name\":\"" + names[i] + "\",\"Source\":\"" + names[i] + "\",\"Library\":true}");
                }
                // a library slot the rebuild saved over (old writer kept the library flag) and a plain rebuild save
                string resaved = Path.Combine(saves, "save7");
                Directory.CreateDirectory(resaved);
                foreach (string f in Directory.GetFiles(Path.Combine(lib, "pristine", "save", "save0"))) File.Copy(f, Path.Combine(resaved, Path.GetFileName(f)));
                File.WriteAllText(Path.Combine(resaved, SaveGameFiles.MainName), "changed");
                File.WriteAllText(Path.Combine(resaved, "entry.json"), "{\"Source\":\"pristine\",\"Library\":true}");
                string own = Path.Combine(saves, "save8");
                Directory.CreateDirectory(own);
                File.WriteAllText(Path.Combine(own, SaveGameFiles.MainName), "x");
                File.WriteAllText(Path.Combine(own, "entry.json"), "{\"Name\":\"mine\"}");

                SaveService svc = new SaveService { SaveDir = saves };
                var result = svc.Classify(lib);
                Assert.Equal(4, result.Count);
                Assert.Equal(SaveProvenance.Original, result[0].Proposed);
                Assert.Equal(SaveProvenance.Decompile, result[1].Proposed);
                Assert.Equal(SaveProvenance.Rebuild, result[2].Proposed);
                Assert.Equal(SaveProvenance.Rebuild, result[3].Proposed);
                Assert.Equal(SaveProvenance.Decompile, svc.Classify(Path.Combine(temp, "missing"))[0].Proposed);
                // ReadEntries infers the class of entries written before the field
                var entries = svc.ReadEntries();
                Assert.Equal(SaveProvenance.Decompile, entries[5].Provenance);
                Assert.Equal(SaveProvenance.Rebuild, entries[8].Provenance);
                // and a stored class wins
                result[0].Entry.Provenance = result[0].Proposed;
                SaveService.WriteEntry(result[0].Dir, result[0].Entry);
                Assert.Equal(SaveProvenance.Original, svc.ReadEntries()[5].Provenance);
                Assert.Equal("main0", File.ReadAllText(Path.Combine(saves, "save5", SaveGameFiles.MainName)));
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }
    }
}
