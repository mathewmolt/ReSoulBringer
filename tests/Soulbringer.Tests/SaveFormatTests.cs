// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Text;
using Xunit;

namespace Soulbringer.Tests
{
    // The original save files (docs/formats/savegame.md): every sample parses and writes back byte-identical.
    // Samples: SB_GAME_DIR/data/save/save*/ plus every save*/ under the sample saves (SampleSaves).
    public class SaveFormatTests
    {
        public static List<string> SampleDirs()
        {
            List<string> dirs = new List<string>();
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (fs != null)
                AddSlots(Path.Combine(fs.GameDir, "data", "save"), dirs);
            string lib = SampleSaves.Dir();
            if (Directory.Exists(lib))
            {
                foreach (string d in Directory.GetDirectories(lib))
                    if (!TemporaryEntry(d))
                        AddSlots(Path.Combine(d, "save"), dirs);
            }
            return dirs;
        }

        // savelib is live: agents import scratch saves (built from a temp dir, e.g. "opus-ailevel-*") and remove them again
        // while the suite runs, and such saves may be deliberately unusual. Only the library's real samples count:
        // an entry whose meta.json says it was imported from a temp directory or is marked temp is skipped.
        static bool TemporaryEntry(string entry)
        {
            try
            {
                string meta = Path.Combine(entry, "meta.json");
                if (!File.Exists(meta))
                    return false;
                using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(meta)))
                {
                    System.Text.Json.JsonElement e;
                    string source = doc.RootElement.TryGetProperty("source", out e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : "";
                    string note = doc.RootElement.TryGetProperty("note", out e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : "";
                    string tmp = Path.GetTempPath().TrimEnd('/', '\\');
                    return source.StartsWith("/tmp/", StringComparison.Ordinal) ||
                        (tmp.Length > 1 && source.StartsWith(tmp + "/", StringComparison.Ordinal)) ||
                        note.IndexOf("temp", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch (Exception)
            {
                return true;   // vanished or half-written while being imported/removed
            }
        }

        static void AddSlots(string saveDir, List<string> dirs)
        {
            if (!Directory.Exists(saveDir))
                return;
            foreach (string d in Directory.GetDirectories(saveDir))
            {
                if (File.Exists(Path.Combine(d, SaveGameFiles.MainName)))
                    dirs.Add(d);
            }
        }

        [Fact]
        public void EverySampleSaveRoundTripsByteIdentical()
        {
            List<string> dirs = SampleDirs();
            if (dirs.Count == 0)
                return;   // no samples on this machine
            HashSet<string> seen = new HashSet<string>();
            int files = 0;
            foreach (string d in dirs)
            {
                byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
                byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
                string key = Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(main)) +
                    Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(script));
                if (!seen.Add(key))
                    continue;
                SaveMainFile m = SaveMainFile.Read(main);
                Assert.True(main.AsSpan().SequenceEqual(m.Write()), "s_main " + d);
                SaveScriptFile s = SaveScriptFile.Read(script);
                Assert.True(script.AsSpan().SequenceEqual(s.Write()), "s_script " + d);
                Assert.NotNull(m.Player());
                files++;
            }
            Assert.True(files > 0);
            foreach (string d in dirs)
            {
                string dat = Path.Combine(Path.GetDirectoryName(d), "save.dat");
                if (!File.Exists(dat))
                    continue;
                byte[] b = File.ReadAllBytes(dat);
                Assert.True(b.AsSpan().SequenceEqual(SaveSlotIndex.Read(b).Write()), dat);
            }
        }

        [Fact]
        public void SlotIndexEditsKeepLayout()
        {
            SaveSlotIndex x = new SaveSlotIndex();
            x.Slots[2].Slot = 2;
            x.Slots[2].Name = "Ferry";
            x.Slots[2].PlayerLevel = 1;
            x.Slots[2].Time = 123;
            byte[] b = x.Write();
            Assert.Equal(5 * 0x88, b.Length);
            SaveSlotIndex y = SaveSlotIndex.Read(b);
            Assert.True(y.Slots[0].IsEmpty());
            Assert.Equal("Ferry", y.Slots[2].Name);
            Assert.Equal(123, y.Slots[2].Time);
            Assert.Equal((byte)'F', b[2 * 0x88 + 2]);
        }

        [GameDataFact]
        public void ObjDatAndPlayerProfileMatchTheEarlySaves()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ObjDat od = ObjDat.Parse(fs.ReadAllText("data/obj.dat"));
            Assert.Equal(206, od.Groups[1].Count);
            Assert.Equal(46, od.Groups[5].Count);
            Assert.Equal(58, od.Groups[6].Count);
            ItemDef key = od.Find("allis_key");
            Assert.Equal(1, key.Group);
            Assert.Equal(58, key.Record);
            Assert.Equal("keyrusty", key.Model);
            Assert.Equal(16, od.Find("knife").Record);
            CharacterProfile p = null;
            foreach (CharacterProfile c in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
            {
                if (c.Name == "P")
                    p = c;
            }
            Assert.NotNull(p);
            string[] want = { "gold", "apple", "mad_map", "knife", "bread", "cpass" };
            Assert.Equal(want.Length, p.Items.Count);
            for (int i = 0; i < want.Length; i++)
                Assert.Equal(want[i], p.Items[i].Name);
            Assert.Equal(7, p.Items[0].Count);
            Assert.Equal(2, p.Items[1].Count);
        }
    }
}
