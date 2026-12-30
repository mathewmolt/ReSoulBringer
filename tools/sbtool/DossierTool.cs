// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.WorldData;

namespace Soulbringer.Tools
{
    // sbtool dossier [level ...] [--out DIR] [--lang english]   per-level world dossiers + index.json (default build/dossier)
    // sbtool dossier show <level> <ID>                          one character as text (spot checks)
    // sbtool catalog | validate data                            install catalog / parse every known file (docs/formats/data-map.md)
    public static class DossierTool
    {
        public static int Run(IFileSystem fs, string[] args)
        {
            if (args.Length >= 4 && args[1] == "show")
                return Show(fs, args[2], args[3], "english");
            string outDir = Path.Combine("build", "dossier");
            string lang = "english";
            List<string> levels = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out") outDir = args[++i];
                else if (args[i] == "--lang") lang = args[++i];
                else levels.Add(args[i].ToLowerInvariant());
            }
            DossierBuilder b = new DossierBuilder(fs, lang);
            Directory.CreateDirectory(outDir);
            List<LevelDossier> all = new List<LevelDossier>();
            Console.WriteLine("{0,-10} {1,5} {2,5} {3,5} {4,5} {5,5} {6,5} {7,6}", "level", "npcs", "talk", "trig", "cuts", "tele", "items", "unres");
            foreach (MapsDatEntry e in b.Maps)
            {
                if (levels.Count > 0 && !levels.Contains(e.Directory.ToLowerInvariant()))
                    continue;
                if (fs.ResolveDirectory("levels/" + e.Directory) == null)
                    continue;
                LevelDossier d = b.BuildLevel(e);
                all.Add(d);
                File.WriteAllText(Path.Combine(outDir, d.Level + ".json"), d.ToJson());
                int talk = 0, cuts = 0;
                foreach (NpcDossier n in d.Npcs)
                    talk += n.Talk.Count > 0 ? 1 : 0;
                foreach (TriggerDossier t in d.Triggers)
                    cuts += t.Cutscene ? 1 : 0;
                Console.WriteLine("{0,-10} {1,5} {2,5} {3,5} {4,5} {5,5} {6,5} {7,6}", d.Level, d.Npcs.Count, talk, d.Triggers.Count, cuts,
                    d.Teleports.Count, d.Items.Count, d.Unresolved.Count);
            }
            WorldIndex x = b.BuildIndex(all);
            File.WriteAllText(Path.Combine(outDir, "index.json"), x.ToJson());
            Console.WriteLine("index: {0} flags ({1} read but never set, {2} set but never read), {3} cutscenes, {4} placed characters, {5} quest-log entries -> {6}",
                x.Flags.Count, x.FlagsNeverSet.Count, x.FlagsNeverRead.Count, x.Cutscenes.Count, x.Characters.Count, x.QuestLog.Count, outDir);
            return 0;
        }

        static int Show(IFileSystem fs, string level, string id, string lang)
        {
            DossierBuilder b = new DossierBuilder(fs, lang);
            MapsDatEntry e = MapsDat.FindByDirectory(b.Maps, level);
            if (e == null)
            {
                Console.Error.WriteLine("no level " + level);
                return 1;
            }
            LevelDossier d = b.BuildLevel(e);
            NpcDossier n = d.FindNpc(id);
            if (n == null)
            {
                Console.Error.WriteLine("no character " + id + " in " + level);
                return 1;
            }
            Console.WriteLine("{0}: {1} / {2} (profile {3}, model {4}, portrait {5}, hp {6}, held {7})", n.Id, n.Name, n.Title, n.Profile,
                n.Model, n.Portrait, n.Hp, n.Held);
            Console.WriteLine("hostility: " + n.Hostility);
            foreach (string s in n.HostilityWhy) Console.WriteLine("  " + s);
            foreach (NpcAction a in n.Placements)
                Console.WriteLine("placed at {0} {1}  when {2}{3}  ({4})", a.Point, a.Pos == null ? "?" : a.Pos[0] + "," + a.Pos[1], a.Trigger,
                    a.Guard.Length > 0 ? " && " + a.Guard : "", a.Where);
            foreach (NpcAction a in n.Removals)
                Console.WriteLine("removed  when {0}{1}  ({2})", a.Trigger, a.Guard.Length > 0 ? " && " + a.Guard : "", a.Where);
            foreach (NpcRoute r in n.Routes)
            {
                Console.WriteLine("behaviour ({0}) from {1}{2}  [{3}]", r.Mode, r.Trigger, r.Guard.Length > 0 ? " && " + r.Guard : "", r.Where);
                foreach (string s in r.Steps) Console.WriteLine("    " + s);
                if (r.OnSight != null) Console.WriteLine("    on sight of the hero: " + r.OnSight);
            }
            foreach (TalkDossier t in n.Talk)
            {
                Console.WriteLine("talk: VIG {0} ({1}) when {2}", t.Vig, t.Where, t.Trigger);
                foreach (DialogueLine l in t.Lines)
                    Console.WriteLine("    {0}{1}: \"{2}\"{3}", l.Key, l.Portrait.Length > 0 ? " [" + l.Portrait + "]" : "", l.Text,
                        l.Guard.Length > 0 ? "   if " + l.Guard : "");
                foreach (string s in t.Rewards) Console.WriteLine("    reward: " + s);
                foreach (string s in t.Quest) Console.WriteLine("    quest: " + s);
                foreach (string s in t.Shop) Console.WriteLine("    shop: " + s);
                foreach (string s in t.Behaviour) Console.WriteLine("    then: " + s);
            }
            return 0;
        }

        public static int Catalog(IFileSystem fs, bool validate)
        {
            DataCatalog c = DataCatalog.Scan(fs);
            if (validate)
                DataValidator.Run(fs, c);
            string report = DataValidator.Report(c);
            Directory.CreateDirectory("build");
            File.WriteAllText(Path.Combine("build", validate ? "data_validate.txt" : "data_catalog.tsv"), report);
            Console.Write(report);
            int failed = 0;
            foreach (CatalogEntry e in c.Entries)
                failed += e.Failed;
            return c.Unclassified.Count == 0 && failed == 0 ? 0 : 1;
        }
    }
}
