// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Scripting;

namespace Soulbringer.WorldData
{
    // The scripts live while a level is loaded: the level's own <dir>.s plus everything LoadScript pulls in,
    // transitively, starting from the new-game chain (eriv.s SETUP -> setup.s InitialSetup -> chars, doors,
    // shops, macros, demo, common, hexstns, xp, hcompass). Those shared files stay loaded across level changes
    // (docs/mechanics/scripting.md A), so every level sees them. RunS finds the first block of that name in
    // list order (shared files first, as after a level change).
    public class ScriptSet
    {
        public const int MaxRunDepth = 6;

        public List<ScriptFile> Files = new List<ScriptFile>();
        public ScriptFile LevelFile;   // null when the level has no script

        public static ScriptSet ForLevel(IFileSystem fs, string levelDir, Dictionary<string, ScriptFile> cache)
        {
            ScriptSet s = new ScriptSet();
            s.AddWithLoads(fs, "setup.s", cache);
            ScriptFile own = Get(fs, levelDir + ".s", cache);
            if (own != null)
            {
                s.LevelFile = own;
                s.AddWithLoads(fs, own.Name, cache);
            }
            return s;
        }

        void AddWithLoads(IFileSystem fs, string name, Dictionary<string, ScriptFile> cache)
        {
            ScriptFile f = Get(fs, name, cache);
            if (f == null || Files.Contains(f))
                return;
            Files.Add(f);
            foreach (ScriptBlock b in f.Blocks)
            {
                foreach (ScriptLine l in b.Lines)
                {
                    if (l.Words.Length == 2 && l.Is("LoadScript"))
                        AddWithLoads(fs, l.Words[1], cache);
                }
            }
        }

        public static ScriptFile Get(IFileSystem fs, string name, Dictionary<string, ScriptFile> cache)
        {
            string key = name.ToLowerInvariant();
            ScriptFile f;
            if (cache.TryGetValue(key, out f))
                return f;
            string path = "data/script/" + name;
            f = fs.Exists(path) ? ScriptFile.Parse(fs.ReadAllBytes(path), key) : null;
            cache[key] = f;
            return f;
        }

        public ScriptBlock FindBlock(string name)
        {
            foreach (ScriptFile f in Files)
            {
                ScriptBlock b = f.Find(name);
                if (b != null)
                    return b;
            }
            return null;
        }

        // Every command line reached from a block: its own lines, then (in place) the lines of blocks it runs
        // with RunS / TryToRunS, up to MaxRunDepth deep and never re-entering a block already on the chain.
        // IF / ELSE / ENDIF and SWITCH / CASE build the guard text instead of becoming steps.
        public List<ScriptStep> Walk(ScriptBlock block)
        {
            List<ScriptStep> steps = new List<ScriptStep>();
            List<ScriptBlock> chain = new List<ScriptBlock>();
            WalkInto(block, "", "", chain, steps);
            return steps;
        }

        void WalkInto(ScriptBlock block, string outerGuard, string via, List<ScriptBlock> chain, List<ScriptStep> steps)
        {
            chain.Add(block);
            List<string> guards = new List<string>();
            string switchValue = null;
            foreach (ScriptLine l in block.Lines)
            {
                string w = l.Word0();
                if (ScriptFile.IsComment(w))
                    continue;
                string rest = l.Words.Length > 1 ? string.Join(" ", l.Words, 1, l.Words.Length - 1) : "";
                if (l.Is("IF") || l.Is("WHILE"))
                {
                    guards.Add(rest);
                    continue;
                }
                if (l.Is("ELSE"))
                {
                    if (guards.Count > 0)
                        guards[guards.Count - 1] = "!(" + guards[guards.Count - 1] + ")";
                    continue;
                }
                if (l.Is("ENDIF") || l.Is("ENDWHILE"))
                {
                    if (guards.Count > 0)
                        guards.RemoveAt(guards.Count - 1);
                    continue;
                }
                if (l.Is("SWITCH"))
                {
                    switchValue = rest;
                    guards.Add(switchValue + " (switch)");
                    continue;
                }
                if (l.Is("CASE") || l.Is("DEFAULT"))
                {
                    if (guards.Count > 0)
                        guards[guards.Count - 1] = (switchValue ?? "?") + (l.Is("CASE") ? " = " + rest : " default");
                    continue;
                }
                if (l.Is("ENDSWITCH"))
                {
                    if (guards.Count > 0)
                        guards.RemoveAt(guards.Count - 1);
                    switchValue = null;
                    continue;
                }
                string guard = Join(outerGuard, guards);
                ScriptStep s = new ScriptStep();
                s.Block = block;
                s.Line = l;
                s.Guard = guard;
                s.Via = via;
                steps.Add(s);
                if (l.Words.Length == 2 && (l.Is("RunS") || l.Is("TryToRunS")) && chain.Count < MaxRunDepth)
                {
                    ScriptBlock target = FindBlock(l.Words[1]);
                    if (target != null && !chain.Contains(target))
                        WalkInto(target, guard, via.Length == 0 ? "RunS " + target.Name : via + " > " + target.Name, chain, steps);
                }
            }
            chain.RemoveAt(chain.Count - 1);
        }

        static string Join(string outer, List<string> guards)
        {
            string g = outer;
            foreach (string s in guards)
                g = g.Length == 0 ? s : g + " && " + s;
            return g;
        }

        // The blocks that belong to this level: every block of the level file, plus triggered VIGs of the shared
        // files whose condition names this level (THISLEVEL-dir).
        public List<ScriptBlock> LevelBlocks(string levelDir)
        {
            List<ScriptBlock> list = new List<ScriptBlock>();
            if (LevelFile != null)
                list.AddRange(LevelFile.Blocks);
            foreach (ScriptFile f in Files)
            {
                if (f == LevelFile)
                    continue;
                foreach (ScriptBlock b in f.Blocks)
                {
                    if (b.Condition == null)
                        continue;
                    foreach (string atom in ScriptFacts.Atoms(b.Condition))
                    {
                        if (string.Equals(atom, "THISLEVEL-" + levelDir, StringComparison.OrdinalIgnoreCase))
                        {
                            list.Add(b);
                            break;
                        }
                    }
                }
            }
            return list;
        }
    }
}
