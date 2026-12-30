// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The script language: parser, conditions, flags, scheduler (docs/formats/scripts.md, docs/mechanics/scripting.md).
    public class ScriptTests
    {
        readonly ITestOutputHelper output;

        public ScriptTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // A host with scripts in memory and no world.
        class MemoryHost : IScriptHost
        {
            public Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<string> Calls = new List<string>();

            public void Bind(ScriptEngine engine, ScriptCommandTable table)
            {
                table.Add("Note", 2, Note);
            }

            ScriptWait Note(string[] w)
            {
                Calls.Add(w[1]);
                return null;
            }

            public bool Query(string atom, out bool known)
            {
                known = false;
                return false;
            }

            public byte[] ReadScript(string name)
            {
                string t;
                return Files.TryGetValue(name, out t) ? System.Text.Encoding.Latin1.GetBytes(t.Replace("\n", "\r\n")) : null;
            }
        }

        [Fact]
        public void WordsSplitOnWhiteSpaceAndKeepQuotedText()
        {
            List<string> w = ScriptWords.Split("\tAwardOb ER_BRIG_2 brignote \"comoro letter\"  ");
            Assert.Equal(new string[] { "AwardOb", "ER_BRIG_2", "brignote", "comoro letter" }, w.ToArray());
            Assert.Empty(ScriptWords.Split("  \t "));
        }

        [Fact]
        public void BlocksAndTheLineAfterTheLastCrIsDropped()
        {
            ScriptFile f = ScriptFile.Parse("// c\r\nSETUP\r\n  Add a\r\n// x\r\nEND\r\nVIG V1 !a && (b || c)\r\nWait 1\r\nEND\r\nVIG Tail FALSE", "t.s");
            Assert.Empty(f.Errors);
            Assert.Equal(2, f.Blocks.Count);
            Assert.Equal(ScriptBlockKind.Setup, f.Blocks[0].Kind);
            Assert.Equal(2, f.Blocks[0].Lines.Count);   // the comment stays in the block
            Assert.Equal("V1", f.Blocks[1].Name);
            Assert.NotNull(f.Blocks[1].Trigger);
        }

        [Fact]
        public void CommandOutsideABlockStopsLoading()
        {
            ScriptFile f = ScriptFile.Parse("VIG A FALSE\r\nEND\r\nAdd x\r\nVIG B FALSE\r\nEND\r\n", "t.s");
            Assert.Single(f.Blocks);
            Assert.Single(f.Errors);
        }

        class Atoms : IScriptAtoms
        {
            public HashSet<string> True = new HashSet<string>();
            public List<string> Asked = new List<string>();

            public bool Atom(string text)
            {
                Asked.Add(text);
                return True.Contains(text);
            }
        }

        [Fact]
        public void ConditionsUsePrecedenceAndShortCircuit()
        {
            string error;
            Atoms a = new Atoms();
            a.True.Add("x");
            ScriptExpr e = ScriptExpr.Parse(new List<string> { "x", "||", "y&&z" }, 0, out error);
            Assert.Null(error);
            Assert.True(e.Eval(a));
            Assert.Equal(new string[] { "x" }, a.Asked.ToArray());
            a.Asked.Clear();
            e = ScriptExpr.Parse(new List<string> { "!x", "&&", "(y", "||", "z)" }, 0, out error);
            Assert.False(e.Eval(a));
            Assert.Equal(new string[] { "x" }, a.Asked.ToArray());
            Assert.Null(ScriptExpr.Parse(new List<string> { "a", "&", "b" }, 0, out error));
            Assert.NotNull(error);
        }

        [Fact]
        public void FlagsExistOrNotAndCompareValues()
        {
            MemoryHost h = new MemoryHost();
            ScriptEngine e = new ScriptEngine(h);
            e.ExecuteNow("Add gd_X");
            Assert.True(e.Atom("gd_x"));
            Assert.True(e.Atom("gd_X=0"));
            e.ExecuteNow("Set gt_N 3");
            Assert.True(e.Atom("gt_N>2"));
            Assert.False(e.Atom("gt_N<3"));
            Assert.False(e.Atom("missing<3"));
            e.ExecuteNow("Add gt_N 9");                 // Add keeps an existing value
            Assert.Equal(3, e.Flags.Get("gt_N"));
            e.ExecuteNow("RemoveMany gt_");
            Assert.False(e.Atom("gt_N"));
        }

        [Fact]
        public void MessagesAreConsumedByTheConditionThatReadsThem()
        {
            ScriptEngine e = new ScriptEngine(new MemoryHost());
            e.ExecuteNow("PostMsg iALLIS");
            Assert.True(e.Atom("MSG-iALLIS"));
            Assert.False(e.Atom("MSG-iALLIS"));
            e.ExecuteNow("PostMsg ALLIS");
            Assert.True(e.Atom("MSG-iALLIS"));          // matches without the first letter too
        }

        // Clicks on people with no talk vignette (moon: BANE_GUARD1..4, WMC_BLOODKIN1..10) must not stay queued: the
        // original empties g_misc_strtab every idle frame (misc_strtab_process_pending_commands 0x5468d0). Kept, they
        // filled the 16 slots and every later talk click was dropped (playtest 2026-11-03, save 30 "hero cant talk").
        [Fact]
        public void UnreadMessagesDoNotFillTheQueue()
        {
            MemoryHost h = new MemoryHost();
            h.Files["lev.s"] = "VIG TalkToBane MSG-iLORDBANE\n Note bane\nEND\n";
            ScriptEngine e = new ScriptEngine(h);
            e.EnterMap("lev");
            for (int i = 0; i < 40; i++)
            {
                e.Messages.Post("iBANE_GUARD" + (i % 4 + 1));
                e.Tick(1.0 / 60, 1.5 / 60);
            }
            Assert.Empty(e.Messages.Queue);
            e.Messages.Post("iLORDBANE");
            e.Tick(1.0 / 60, 1.5 / 60);
            Assert.Equal(new string[] { "bane" }, h.Calls.ToArray());
            // a posted command waits for RunPendingCommands, not for a trigger
            e.Messages.Post("t_SS_EXIT");
            e.Tick(1.0 / 60, 1.5 / 60);
            Assert.Contains("t_SS_EXIT", e.Messages.Queue);
        }

        [Fact]
        public void EntryRunsSetupThenTriggersWaitAndIfElseSwitch()
        {
            MemoryHost h = new MemoryHost();
            h.Files["lev.s"] =
                "SETUP\n IF !gd_RUN\n  Add gd_RUN\n  Note setup\n ENDIF\nEND\n" +
                "VIG TempSetup FALSE\n Note temp\nEND\n" +
                "VIG Intro gd_RUN && !gd_DONE\n Add gd_DONE\n Note intro1\n Wait 500\n Note intro2\n" +
                " IF gd_DONE=1\n  Note no\n ELSE\n  Note else\n ENDIF\n" +
                " Set n 2\n SWITCH FLAG-n\n  CASE 1\n   Note c1\n  CASE 2\n   Note c2\n  DEFAULT\n   Note d\n ENDSWITCH\n RunS Sub\n Note end\nEND\n" +
                "VIG Sub FALSE\n Note sub\nEND\n" +
                "VIG Every ONESEC\n Note sec\nEND\n";
            ScriptEngine e = new ScriptEngine(h);
            e.EnterMap("lev");
            Assert.Equal(new string[] { "setup", "temp" }, h.Calls.ToArray());
            e.Tick(1.0 / 60, 1.5 / 60);
            Assert.Equal("intro1", h.Calls[h.Calls.Count - 1]);
            Assert.True(e.Busy());
            for (int i = 0; i < 20; i++)
                e.Tick(1.0 / 60, 1.5 / 60);              // 0.33 s: Wait 500 not yet over
            Assert.Equal("intro1", h.Calls[h.Calls.Count - 1]);
            for (int i = 0; i < 20; i++)
                e.Tick(1.0 / 60, 1.5 / 60);
            Assert.Equal(new string[] { "setup", "temp", "intro1", "intro2", "else", "c2", "sub", "end" }, h.Calls.ToArray());
            Assert.False(e.Busy());
            for (int i = 0; i < 70; i++)
                e.Tick(1.0 / 60, 1.5 / 60);
            Assert.Contains("sec", h.Calls);
        }

        [Fact]
        public void CaptureNotificationInterruptsThenResumesTheOriginalWait()
        {
            MemoryHost host = new MemoryHost();
            host.Files["lev.s"] = "VIG Main FALSE\n Note start\n Wait 1000\n Note end\nEND\n" +
                "VIG Drop FALSE\n Note drop\n Wait 100\n Note notified\nEND\n";
            ScriptEngine engine = new ScriptEngine(host);
            engine.EnterMap("lev");
            engine.RunBlock(engine.FindVig("Main"));
            ScriptWait original = engine.CurrentWait();
            engine.RunNotification(engine.FindVig("Drop"));
            Assert.Equal(new string[] { "start", "drop" }, host.Calls.ToArray());
            for (int i = 0; i < 12; i++) engine.Tick(1.0 / 60, 1.5 / 60);
            Assert.Equal(new string[] { "start", "drop", "notified" }, host.Calls.ToArray());
            Assert.Same(original, engine.CurrentWait());
            for (int i = 0; i < 55; i++) engine.Tick(1.0 / 60, 1.5 / 60);
            Assert.Equal(new string[] { "start", "drop", "notified", "end" }, host.Calls.ToArray());
            Assert.False(engine.Busy());
        }

        [Fact]
        public void SkipEndsWaits()
        {
            MemoryHost h = new MemoryHost();
            h.Files["lev.s"] = "VIG Cut TRUE\n Remove x\n Note a\n Wait 100000\n Note b\n Add y\nEND\nVIG Never FALSE\nEND\n";
            ScriptEngine e = new ScriptEngine(h);
            e.EnterMap("lev");
            e.Flags.Add("y", 0);
            e.Tick(0.016, 0.024);
            Assert.Equal(new string[] { "a" }, h.Calls.ToArray());
            e.Skip();
            e.Tick(0.016, 0.024);
            Assert.Equal(new string[] { "a", "b" }, h.Calls.ToArray());
            Assert.False(e.Skipping);
        }

        [Fact]
        public void RandBelowUsesTheTopBitsOfRand()
        {
            ScriptEngine e = new ScriptEngine(null);
            for (int i = 0; i < 100; i++)
            {
                int r = e.RandBelow(8);
                Assert.InRange(r, 0, 7);
            }
        }

        [Fact]
        public void WaitlessLoopYieldsAndCanResumeWithoutLosingItsFrame()
        {
            ScriptEngine engine = new ScriptEngine(null);
            ScriptFile file = ScriptFile.Parse("VIG Loop TRUE\r\nWHILE !stop\r\nAdd visited\r\nENDWHILE\r\nAdd finished\r\nEND\r\n", "loop.s");
            engine.RunBlock(file.Blocks[0]);
            Assert.True(engine.Busy());
            Assert.True(engine.Flags.Has("visited"));
            Assert.False(engine.Flags.Has("finished"));
            engine.Flags.Set("stop", 1);
            engine.Tick(0.01, 0.015);
            Assert.False(engine.Busy());
            Assert.True(engine.Flags.Has("finished"));
        }

        // Every shipped .s file parses; the counts go into docs/formats/scripts.md.
        [GameDataFact]
        public void EveryShippedScriptParses()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int files = 0, blocks = 0, vigs = 0, commands = 0, triggered = 0;
            Dictionary<string, int> used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> errors = new List<string>();
            foreach (string name in fs.ListFiles("data/script"))
            {
                if (!name.EndsWith(".s", StringComparison.OrdinalIgnoreCase))
                    continue;
                ScriptFile f = ScriptFile.Parse(fs.ReadAllBytes("data/script/" + name), name);
                files++;
                blocks += f.Blocks.Count;
                commands += f.CommandCount;
                errors.AddRange(f.Errors);
                foreach (ScriptBlock b in f.Blocks)
                {
                    if (b.Kind == ScriptBlockKind.Vig) vigs++;
                    if (b.Trigger != null) triggered++;
                    foreach (ScriptLine l in b.Lines)
                    {
                        if (ScriptFile.IsComment(l.Words[0]))
                            continue;
                        int c;
                        used.TryGetValue(l.Words[0], out c);
                        used[l.Words[0]] = c + 1;
                    }
                }
            }
            output.WriteLine("files {0}, blocks {1} (VIG {2}, with trigger {3}), command lines {4}, distinct words {5}",
                files, blocks, vigs, triggered, commands, used.Count);
            foreach (string e in errors)
                output.WriteLine(e);
            Assert.Equal(69, files);
            Assert.True(blocks > 1000);
            // Words used as commands that the original has no keyword for (typos the original also ignores).
            ScriptEngine engine = new ScriptEngine(null);
            int keywords = 0, unknown = 0;
            foreach (KeyValuePair<string, int> kv in used)
            {
                string w = kv.Key.ToUpperInvariant();
                if (w == "IF" || w == "ELSE" || w == "ENDIF" || w == "WHILE" || w == "ENDWHILE" || w == "SWITCH"
                    || w == "CASE" || w == "DEFAULT" || w == "ENDSWITCH")
                    continue;
                if (ScriptKeywords.IsKeyword(kv.Key) || engine.Commands.Has(kv.Key)) keywords++;
                else
                {
                    unknown++;
                    output.WriteLine("not a keyword: {0} x{1}", kv.Key, kv.Value);
                }
            }
            output.WriteLine("keywords used {0}, not keywords {1}", keywords, unknown);
        }
    }
}
