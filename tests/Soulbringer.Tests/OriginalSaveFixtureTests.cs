// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/save-provenance.md: saves written by the unmodified original exe are the rule. Every ORIGINAL save (the
    // decompile library's pristine Steam saves, plus the install's data/save) must load, enter its level, restore
    // the hero, persons and items, and survive an unchanged load -> save byte-identical. Decompile and rebuild saves
    // are deliberately not used here.
    public class OriginalSaveFixtureTests
    {
        public class OriginalSave_
        {
            public string Name;
            public string Dir;
        }

        public static List<OriginalSave_> OriginalSaves()
        {
            List<OriginalSave_> list = new List<OriginalSave_>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            string lib = SampleSaves.Dir();
            if (Directory.Exists(lib))
            {
                string[] dirs = Directory.GetDirectories(lib);
                Array.Sort(dirs, StringComparer.Ordinal);
                foreach (string d in dirs)
                {
                    string meta = Path.Combine(d, "meta.json");
                    if (!File.Exists(meta) || SaveProvenance.FromLibraryDir(d) != SaveProvenance.Original) continue;
                    string slot;
                    using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(meta)))
                        slot = doc.RootElement.GetProperty("slot").GetString();
                    Add(list, seen, "savelib/" + Path.GetFileName(d), Path.Combine(d, "save", slot));
                }
            }
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (fs != null)
            {
                string install = Path.Combine(fs.GameDir, "data", "save");
                if (Directory.Exists(install))
                {
                    string[] dirs = Directory.GetDirectories(install);
                    Array.Sort(dirs, StringComparer.Ordinal);
                    foreach (string d in dirs)
                        Add(list, seen, "install/" + Path.GetFileName(d), d);
                }
            }
            return list;
        }

        static void Add(List<OriginalSave_> list, HashSet<string> seen, string name, string dir)
        {
            if (!File.Exists(Path.Combine(dir, SaveGameFiles.MainName))) return;
            string key = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.MainName))));
            if (!seen.Add(key)) return;
            list.Add(new OriginalSave_ { Name = name, Dir = dir });
        }

        static ItemCatalog catalog;

        // One save through the whole path; returns the problems found ("" = none).
        public static string Check(GameFileSystem fs, OriginalSave_ save)
        {
            List<string> problems = new List<string>();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-original-fixture-" + Guid.NewGuid().ToString("N"));
            try
            {
                string slot = Path.Combine(tmp, "save5");
                Directory.CreateDirectory(slot);
                foreach (string f in Directory.GetFiles(save.Dir))
                    File.Copy(f, Path.Combine(slot, Path.GetFileName(f)));
                SaveGameFiles files = SaveGameFiles.ReadDirectory(save.Dir);
                PersonRecord p = files.Main.Player();
                if (p == null) return "no player record";
                SaveService svc = new SaveService { SaveDir = tmp };
                if (catalog == null) catalog = ItemCatalog.Load(fs);
                string err;
                WorldState w = svc.Load(fs, catalog, 5, out err);
                if (w == null) return "load: " + err;
                if (string.IsNullOrEmpty(w.Level)) return "no level";
                PlaySession s;
                try
                {
                    s = PlaySession.Start(fs, LevelLoader.Load(fs, w.Level), LevelObjects.Load(fs, w.Level, null));
                    s.LoadWorld(w);
                    if (s.PendingLevel == null) problems.Add("no pending level after LoadWorld");
                    else s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
                    s.PendingLevel = null;
                }
                catch (Exception e)
                {
                    return "enter level " + w.Level + ": " + e.GetType().Name + ": " + e.Message;
                }
                if (!string.Equals(s.World.Level, files.Main.LevelName(), StringComparison.OrdinalIgnoreCase))
                    problems.Add("level " + s.World.Level + " != file " + files.Main.LevelName());
                // hero
                if (s.World.Hp != p.Hp || s.World.HpMax != p.HpMax) problems.Add("hp " + s.World.Hp + "/" + s.World.HpMax + " != " + p.Hp + "/" + p.HpMax);
                if (s.World.Player.Gold != p.Gold) problems.Add("gold " + s.World.Player.Gold + " != " + p.Gold);
                if (s.World.PlayerLevel != p.Level) problems.Add("level " + s.World.PlayerLevel + " != " + p.Level);
                // items: every backpack/equipment record the file names is in the inventory
                int fileItems = 0, liveItems = 0;
                for (int i = 0; i < PersonRecord.BackpackSlots; i++) if (p.Item(i) > 0) fileItems++;
                for (int i = 0; i < PersonRecord.EquipSlots; i++) if (p.Equip(i) > 0) fileItems++;
                foreach (Item it in s.World.Player.Backpack) if (it != null) liveItems++;
                foreach (Item it in s.World.Player.Equip) if (it != null) liveItems++;
                if (fileItems != liveItems) problems.Add("items " + liveItems + " != file " + fileItems);
                // persons: every non-player record of the file is a saved person
                int persons = 0, missing = 0;
                foreach (PersonRecord r in files.Main.Persons)
                {
                    if (r.IsPlayer()) continue;
                    persons++;
                    if (s.World.Persons.Find(files.PersonsLevelName(), r.Name) == null) missing++;
                }
                if (missing > 0) problems.Add(missing + " of " + persons + " persons not restored");
                // unchanged load -> save round trip
                if (!svc.Save(s, 6, "fixture", out err)) problems.Add("save: " + err);
                else
                {
                    string[] names = { SaveGameFiles.MainName, SaveGameFiles.AiName, SaveGameFiles.ScriptName };
                    foreach (string n in names)
                    {
                        byte[] a = File.ReadAllBytes(Path.Combine(save.Dir, n));
                        byte[] b = File.ReadAllBytes(Path.Combine(tmp, "save6", n));
                        if (!a.AsSpan().SequenceEqual(b)) problems.Add(n + " differs (" + Describe(a, b) + ")");
                    }
                    if (File.Exists(Path.Combine(tmp, "save6", Soulbringer.Scripting.ControlSaveFile.Name)))
                        problems.Add("wrote s_rebuild.sav");
                }
            }
            catch (Exception e)
            {
                problems.Add(e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
            return string.Join("; ", problems);
        }

        static string Describe(byte[] a, byte[] b)
        {
            int n = Math.Min(a.Length, b.Length), first = -1, count = 0;
            for (int i = 0; i < n; i++)
                if (a[i] != b[i]) { if (first < 0) first = i; count++; }
            return "size " + a.Length + " -> " + b.Length + ", " + count + " bytes differ, first at 0x" + (first < 0 ? n : first).ToString("x");
        }

        [GameDataFact]
        public void EveryOriginalSaveLoadsEntersAndRoundTrips()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<OriginalSave_> saves = OriginalSaves();
            if (saves.Count == 0) return;   // no original saves on this machine
            List<string> failures = new List<string>();
            foreach (OriginalSave_ save in saves)
            {
                string problem = Check(fs, save);
                if (problem.Length > 0) failures.Add(save.Name + ": " + problem);
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
    }
}
