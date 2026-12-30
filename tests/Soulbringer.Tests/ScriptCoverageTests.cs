// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Every command and condition the shipped scripts use is bound in the rebuild or listed, with what is missing,
    // in ScriptCoverage.Deferred (docs/mechanics/scripting-coverage.md). A new gap fails here instead of hiding in
    // the run-time "not implemented" log.
    public class ScriptCoverageTests
    {
        readonly ITestOutputHelper output;

        public ScriptCoverageTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static List<ScriptFile> Files(GameFileSystem fs)
        {
            List<ScriptFile> files = new List<ScriptFile>();
            foreach (string name in fs.ListFiles("data/script"))
            {
                if (name.EndsWith(".s", StringComparison.OrdinalIgnoreCase))
                    files.Add(ScriptFile.Parse(fs.ReadAllBytes("data/script/" + name), name));
            }
            return files;
        }

        static ScriptEngine BoundEngine(GameFileSystem fs)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            return new ScriptWorld(s).Engine;
        }

        public static bool QueryImplemented(string kind)
        {
            return ScriptEngine.EngineAtoms.Contains(kind, StringComparer.OrdinalIgnoreCase)
                || ScriptWorld.Queries.Contains(kind, StringComparer.OrdinalIgnoreCase);
        }

        [GameDataFact]
        public void EveryUsedCommandIsBoundOrDeferred()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<ScriptFile> files = Files(fs);
            ScriptEngine engine = BoundEngine(fs);
            List<string> gaps = new List<string>();
            List<string> stale = new List<string>();
            HashSet<string> deferredUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ScriptCoverage.Use u in ScriptCoverage.Commands(files).Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                bool bound = engine.Commands.Find(u.Name, u.Words) != null;
                bool keyword = ScriptKeywords.IsKeyword(u.Name) || engine.Commands.Has(u.Name);
                if (bound)
                    continue;
                if (ScriptCoverage.NotKeywords.ContainsKey(u.Name))
                    continue;
                if (ScriptCoverage.Deferred.ContainsKey(u.Name))
                {
                    deferredUsed.Add(u.Name);
                    continue;
                }
                gaps.Add(string.Format("{0} ({1} words, {2}) x{3} in {4}", u.Name, u.Words,
                    keyword ? ScriptKeywords.GroupOf(u.Name) ?? "bound other count" : "not a keyword", u.Count, string.Join(",", u.Files)));
            }
            foreach (string k in ScriptCoverage.Deferred.Keys)
            {
                if (!ScriptKeywords.IsKeyword(k) && !k.EndsWith("-") && Array.IndexOf(ScriptEngine.ExactWords, k.ToUpperInvariant()) < 0
                    && !ScriptCoverage.NotKeywords.ContainsKey(k))
                    stale.Add(k + " (not a keyword)");
            }
            foreach (string g in gaps)
                output.WriteLine("GAP " + g);
            foreach (string g in stale)
                output.WriteLine("STALE " + g);
            Assert.Empty(gaps);
            Assert.Empty(stale);
        }

        [GameDataFact]
        public void EveryUsedConditionIsImplementedOrDeferred()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> gaps = new List<string>();
            foreach (ScriptCoverage.Use u in ScriptCoverage.Conditions(Files(fs)).Values)
            {
                if (QueryImplemented(u.Name) || ScriptCoverage.Deferred.ContainsKey(u.Name))
                    continue;
                gaps.Add(string.Format("{0} x{1} in {2}", u.Name, u.Count, string.Join(",", u.Files)));
            }
            foreach (string g in gaps)
                output.WriteLine("GAP " + g);
            Assert.Empty(gaps);
        }

        // A deferred command that has since been bound for every word count it is used with must leave the list.
        [GameDataFact]
        public void DeferredListHasNoImplementedEntries()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<ScriptFile> files = Files(fs);
            ScriptEngine engine = BoundEngine(fs);
            Dictionary<string, ScriptCoverage.Use> cmds = ScriptCoverage.Commands(files);
            Dictionary<string, ScriptCoverage.Use> conds = ScriptCoverage.Conditions(files);
            List<string> done = new List<string>();
            foreach (string k in ScriptCoverage.Deferred.Keys)
            {
                if (k.EndsWith("-") || Array.IndexOf(ScriptEngine.ExactWords, k.ToUpperInvariant()) >= 0)
                {
                    if (QueryImplemented(k) || !conds.ContainsKey(k))
                        done.Add(k);
                    continue;
                }
                bool used = false, open = false;
                foreach (ScriptCoverage.Use u in cmds.Values)
                {
                    if (!string.Equals(u.Name, k, StringComparison.OrdinalIgnoreCase))
                        continue;
                    used = true;
                    open |= engine.Commands.Find(u.Name, u.Words) == null;
                }
                if (!used || !open)
                    done.Add(k);
            }
            foreach (string k in ScriptCoverage.Partial.Keys)
            {
                if (!engine.Commands.Has(k) && !QueryImplemented(k))
                    done.Add(k + " (partial but not bound)");
            }
            foreach (string d in done)
                output.WriteLine("DONE " + d);
            Assert.Empty(done);
        }

        // Writes build/script_coverage.tsv (kind, name, words, uses, status, group, files) for the coverage doc.
        [GameDataFact]
        public void WriteCoverageTable()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<ScriptFile> files = Files(fs);
            ScriptEngine engine = BoundEngine(fs);
            List<string> rows = new List<string>();
            rows.Add("kind\tname\twords\tuses\tstatus\tgroup\tfiles");
            foreach (ScriptCoverage.Use u in ScriptCoverage.Commands(files).Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Words))
            {
                string status = engine.Commands.Find(u.Name, u.Words) != null
                    ? (ScriptCoverage.Partial.ContainsKey(u.Name) ? "partial" : "bound")
                    : ScriptCoverage.NotKeywords.ContainsKey(u.Name) ? "ignored" : "deferred";
                rows.Add(string.Join("\t", "command", u.Name, u.Words.ToString(), u.Count.ToString(), status,
                    ScriptKeywords.GroupOf(u.Name) ?? "-", string.Join(",", u.Files)));
            }
            foreach (ScriptCoverage.Use u in ScriptCoverage.Conditions(files).Values.OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                rows.Add(string.Join("\t", "condition", u.Name, "0", u.Count.ToString(),
                    QueryImplemented(u.Name) ? (ScriptCoverage.Partial.ContainsKey(u.Name) ? "partial" : "bound") : "deferred",
                    "-", string.Join(",", u.Files)));
            }
            string dir = Path.Combine(RepoRoot(), "build");
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, "script_coverage.tsv"), rows);
        }

        static string RepoRoot()
        {
            string d = AppContext.BaseDirectory;
            while (d != null && !File.Exists(Path.Combine(d, "Soulbringer.sln")))
                d = Path.GetDirectoryName(d);
            return d ?? ".";
        }
    }
}
