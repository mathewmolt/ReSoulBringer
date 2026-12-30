// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Scripting;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // sbtool saves audit [dir]: read only. Loads every slot of the save folder (SB_SAVE_DIR, else the user's) as the
    // load menu does (SaveService.LoadDirectory) and sorts it: BROKEN (does not load, or persons come back without a
    // position: neither s_ai.sav nor the sidecar gives it, e.g. a new game written over an aistale template, playtest
    // 2026-12-10), HERO (loads with every person placed, but the hero has no position: camera focus on another person
    // and no sidecar hero line, saves from before 2026-11-03; he comes back at the level's entry), INCOMPLETE (marked
    // incomplete / aistale, but everyone is placed), OK. Broken slots are for the user to remove
    // (docs/save-provenance.md); nothing is written, moved or deleted here.
    public static class SaveAudit
    {
        public static int Run(GameFileSystem fs, string[] args)
        {
            SaveService saves = SaveService.FromEnvironment(fs);
            string dir = args.Length >= 3 ? args[2] : saves.SaveDir;
            if (!Directory.Exists(dir))
            {
                Console.Error.WriteLine("no save folder " + dir);
                return 1;
            }
            ItemCatalog items = ItemCatalog.Load(fs);
            List<string> slots = new List<string>();
            foreach (string d in Directory.GetDirectories(dir, "save*"))
                if (File.Exists(Path.Combine(d, SaveGameFiles.MainName)))
                    slots.Add(d);
            slots.Sort(CompareSlots);
            Console.WriteLine("save folder " + dir + " (read only)");
            Console.WriteLine("verdict\tslot\tprovenance\tname\ttime\tlevel\twhy");
            int broken = 0, hero = 0, incomplete = 0, ok = 0;
            foreach (string d in slots)
            {
                SaveEntry e = SaveService.ReadEntry(d);
                string provenance = e != null ? SaveProvenance.Infer(e) : "-";
                string name = e != null ? e.Name : "(no entry.json)";
                string time = e != null && e.Time > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(e.Time).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "-";
                string side = Path.Combine(d, ControlSaveFile.Name);
                string sideText = File.Exists(side) ? File.ReadAllText(side) : "";
                bool aiStale = ControlSaveFile.ReadAiStale(sideText);
                List<string> why = new List<string>();
                string level = "-";
                bool heroLost = false;
                string error;
                WorldState w = SaveService.LoadDirectory(fs, items, d, out error);
                if (w == null)
                    why.Add(error);
                else
                {
                    level = w.Level;
                    heroLost = !w.HasPosition;
                    List<string> lost = new List<string>();
                    foreach (SavedPerson p in w.Persons.Persons)
                        if (!p.HasPosition && !p.Removed)
                            lost.Add(p.Level + "/" + p.Name + (p.Dead ? " (dead)" : ""));
                    if (lost.Count > 0)
                    {
                        SaveGameFiles files = SaveGameFiles.ReadDirectory(d);
                        why.Add(lost.Count + " persons without a position (s_ai.sav " + (OriginalSave.AiHoldsPersons(files) ? "holds" : "does not hold")
                            + " them, sidecar " + (aiStale ? "aistale" : "not aistale") + ", " + ControlSaveFile.ReadBodies(sideText).Count
                            + " body lines): " + string.Join(", ", lost));
                    }
                }
                bool marked = (e != null && e.IsIncomplete) || aiStale;
                string verdict;
                if (why.Count > 0)
                {
                    verdict = "BROKEN";
                    broken++;
                }
                else if (heroLost)
                {
                    verdict = "HERO";
                    hero++;
                }
                else if (marked)
                {
                    verdict = "INCOMPLETE";
                    incomplete++;
                }
                else
                {
                    verdict = "OK";
                    ok++;
                }
                if (heroLost)
                    why.Add("the hero has no position (camera focus on another person, no sidecar hero line): he comes back at the level's entry");
                if (aiStale)
                    why.Add("aistale");
                if (e != null && e.IsIncomplete)
                    why.AddRange(e.Incomplete);
                Console.WriteLine(verdict + "\t" + Path.GetFileName(d) + "\t" + provenance + "\t" + name + "\t" + time + "\t" + level + "\t" + string.Join("; ", why));
            }
            Console.WriteLine("broken " + broken + ", hero without a position " + hero + ", incomplete but loading " + incomplete + ", ok " + ok);
            return 0;
        }

        static int CompareSlots(string a, string b)
        {
            int x, y;
            bool ax = int.TryParse(Path.GetFileName(a).Substring(4), out x), by = int.TryParse(Path.GetFileName(b).Substring(4), out y);
            if (ax && by)
                return x.CompareTo(y);
            return string.CompareOrdinal(a, b);
        }
    }
}
