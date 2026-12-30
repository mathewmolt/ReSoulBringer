// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Scripting
{
    // The level script interpreter (docs/mechanics/scripting.md). Holds every loaded block in load order, the flag
    // table and the message queue, and runs vignettes:
    // - Level entry (EnterMap): the previous map script's blocks are dropped, data/script/<level>.s is appended,
    //   then the first SETUP block, the first VIG named EnteringMap and the first VIG named TempSetup run.
    // - Every game tick (Tick): the timer words are updated, then every VIG with a trigger condition is tested in
    //   list order; one that holds runs to its END before the scan goes on with the next block.
    // - Blocking commands suspend the running vignette (ScriptWait) while the world keeps ticking; no other
    //   vignette is tested meanwhile, as in the original, whose waits pump game frames without the trigger pass.
    // was: script_update_timers_and_run_triggers (0x58ac70), script_run_node_frame (0x618fe0),
    // script_interp_exec_line (0x619200), script_interp_exec_builtin_command (0x5c9b24),
    // script_load_map_script_and_enter (0x596d04), script_run_map_entry_scripts (0x5f46e0)
    public class ScriptEngine : IScriptAtoms
    {
        public const double WaitUnitsPerMs = 0.0015;        // Wait n: n * 0.0015 game-time units (0x3697690)
        public const string EnteringMap = "EnteringMap";    // 0x3697f88
        public const string TempSetup = "TempSetup";        // 0x3697f7c

        public List<ScriptBlock> Blocks = new List<ScriptBlock>();
        public ScriptFlags Flags = new ScriptFlags();
        public ScriptMessages Messages = new ScriptMessages();
        public ScriptPulses Pulses = new ScriptPulses();
        public ScriptCommandTable Commands = new ScriptCommandTable();
        public IScriptHost Host;
        public string Level;                 // current level directory (THISLEVEL-)
        public string MapScript;             // "<level>.s" while loaded
        public System.Action<ScriptFrame, ScriptLine> BeforeWhile;   // called each time a WHILE condition is tested
        public System.Action<ScriptFile> AfterParse;   // called for each loaded file before its blocks are added
        public double GameTime;              // game clock, 1.5 x real seconds (g_game_time 0x709bf0)
        public int Choice;                   // the last getchoice result (CHOICE in SWITCH, 0x213f3d4)
        public bool Paused;                  // `pause`: no trigger pass (interpreter flag 2)
        public bool Aborted;                 // `abort`: every running block ends (flag 0x100) until `cancelabort`
        public bool Skipping;                // the cutscene skip key: waits end at once (0x355910c)
        public bool Logging = true;          // LogOn / LogOff (flag 8): only gates the original's debug log
        public List<string> Log = new List<string>();
        public int CommandsRun;
        public int Vignettes;                // vignettes started by triggers
        public Soulbringer.Atmosphere.CrtRandom Rand = new Soulbringer.Atmosphere.CrtRandom(1);   // C runtime rand()

        List<ScriptFrame> frames = new List<ScriptFrame>();
        List<ScriptBlock> queued = new List<ScriptBlock>();
        ScriptWait wait;
        double waitSince;                    // GameTime when `wait` began (watchdog)
        bool advanceWait;                    // FastForward: end the current wait on the next pass
        int scanPos = -1;
        double pendingMs;
        bool scannedThisTick;
        Predicate<string[]> accept;          // EnterMap's entryOrders while SETUP runs for them; null = every command
        HashSet<string> logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ScriptEngine(IScriptHost host)
        {
            Host = host;
            BindInterpreter();
            if (host != null)
                host.Bind(this, Commands);
        }

        // A vignette (or the entry blocks) is running or waiting.
        public bool Busy()
        {
            return frames.Count > 0 || queued.Count > 0;
        }

        public ScriptWait CurrentWait()
        {
            return wait;
        }

        public ScriptBlock RunningBlock()
        {
            return frames.Count > 0 ? frames[0].Block : null;
        }

        public void Note(string text)
        {
            Log.Add(text);
        }

        // Logs `text` the first time only.
        public void NoteOnce(string text)
        {
            if (logged.Add(text))
                Log.Add(text);
        }

        // ---- loading ----

        // LoadScript name: appends the file's blocks. was: script_load_file_in_script_dir_body (0x4d9ec4)
        public ScriptFile LoadFile(string name)
        {
            byte[] data = Host != null ? Host.ReadScript(name) : null;
            if (data == null)
            {
                NoteOnce("script: missing " + name);
                return null;
            }
            ScriptFile f = ScriptFile.Parse(data, name);
            foreach (string e in f.Errors)
                Note("script: " + e);
            if (AfterParse != null)
                AfterParse(f);   // run-time original-bug fixes keyed on one file's lines (OB-018)
            Blocks.AddRange(f.Blocks);
            return f;
        }

        public void AddFile(ScriptFile f)
        {
            Blocks.AddRange(f.Blocks);
        }

        // UnloadScript name / map change: drops every block loaded from that file.
        public void Unload(string file)
        {
            for (int i = Blocks.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Blocks[i].File, file, StringComparison.OrdinalIgnoreCase))
                {
                    Blocks.RemoveAt(i);
                    if (scanPos > i)
                        scanPos--;
                }
            }
        }

        // Level entry: swap the map script, then queue SETUP, EnteringMap and TempSetup (the first of each in the
        // list, so a TempSetup of an earlier-loaded file such as demo.s wins on later levels, as in the original).
        // was: script_load_map_script_and_enter (0x596d04), script_run_map_entry_scripts (0x5f46e0)
        public void EnterMap(string level)
        {
            EnterMap(level, true, null);
        }

        // SETUP is running for a loaded save, filtered (EnterMap).
        public bool RunsEntryOrders { get { return accept != null; } }

        // setup false: a loaded save's level. save_read_game_file (0x598190) runs only EnteringMap and TempSetup; what
        // SETUP did is in the save. entryOrders: SETUP runs all the same, but only the commands it accepts take effect.
        public void EnterMap(string level, bool runSetup, Predicate<string[]> entryOrders)
        {
            if (MapScript != null)
                Unload(MapScript);
            Level = level;
            MapScript = level + ".s";
            LoadFile(MapScript);
            ScriptBlock setup = null;
            foreach (ScriptBlock b in Blocks)
            {
                if (b.Kind == ScriptBlockKind.Setup)
                {
                    setup = b;
                    break;
                }
            }
            if (setup != null && !runSetup && entryOrders != null)
            {
                scannedThisTick = true;
                accept = entryOrders;
                queued.Add(setup);
                Run();
                // no accepted command waits, but a loop on a flag it would have set runs into the line budget: what
                // is left of the block must not go on unfiltered
                accept = null;
                frames.Clear();
                queued.Clear();
                wait = null;
            }
            if (setup != null && runSetup)
                queued.Add(setup);
            ScriptBlock entering = FindVig(EnteringMap);
            if (entering != null)
                queued.Add(entering);
            ScriptBlock temp = FindVig(TempSetup);
            if (temp != null)
                queued.Add(temp);
            scannedThisTick = true;   // the first trigger pass comes with the next tick
            Run();
        }

        public ScriptBlock FindVig(string name)
        {
            foreach (ScriptBlock b in Blocks)
            {
                if (b.Kind == ScriptBlockKind.Vig && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
                    return b;
            }
            return null;
        }

        // ---- running ----

        // One game tick: `realSeconds` of wall time (timers), `gameSeconds` of game time (waits).
        public void Tick(double realSeconds, double gameSeconds)
        {
            GameTime += gameSeconds;
            pendingMs += realSeconds * 1000.0;
            scannedThisTick = false;
            Run();
        }

        // Starts `block` now (RunS from outside, console). It runs before any queued or triggered block.
        public void RunBlock(ScriptBlock block)
        {
            Push(block);
            Run();
        }

        // Animation notifications interrupt UUComplete without ending the capture's wait.
        // Otherwise DropCasket is stuck behind the very capture that delivered it.
        public void RunNotification(ScriptBlock block)
        {
            Push(block);
            ScriptFrame f = frames[frames.Count - 1];
            f.SuspendedWait = wait;
            f.SuspendedSince = waitSince;
            f.SuspendedAdvance = advanceWait;
            wait = null;
            advanceWait = false;
            Run();
        }

        // A loaded save: vignettes still running (or queued) from the game left behind end without finishing, so
        // none keeps the input locked in the loaded game (the original rebuilds its script state on the level load,
        // misc_level_load_by_name from save_read_game_file 0x598190).
        public void DropRunning()
        {
            frames.Clear();
            queued.Clear();
            wait = null;
            advanceWait = false;
            Skipping = false;
        }

        public void ResetForWorld()
        {
            DropRunning();
            Messages.Clear();
            Pulses = new ScriptPulses();
            Paused = Aborted = false;
            Choice = 0;
            pendingMs = waitSince = 0;
            scannedThisTick = false;
        }

        // The skip key: every wait of the running vignette ends at once until it finishes.
        public void Skip()
        {
            if (Busy())
                Skipping = true;
        }

        // The speech key outside a speech line (rebuild): the current wait jumps to its end state (walkers arrive,
        // captures finish, fades and camera moves complete, Wait n ends) and the vignette goes on at once. Player
        // menus (getchoice, shop, hex map) are not ended. Returns whether a wait was fast-forwarded.
        public bool FastForward(System.Action finished = null)
        {
            if (wait == null || wait.Interactive)
                return false;
            ScriptWait w = wait;
            w.FastForward(this);
            // a capture the jump ended delivers its outstanding frame notifications before the vignette goes on
            if (finished != null)
                finished();
            if (wait != w)
                return true;
            advanceWait = true;
            Run();
            return true;
        }

        // A vignette wait never hangs: a non-interactive wait still open after this much game time (2 min real; the
        // longest scripted timeout is UUComplete x 100, 150 units) is ended and logged.
        public const double WatchdogUnits = 180.0;

        static string LevelOf(ScriptBlock b)
        {
            return b.File != null ? System.IO.Path.GetFileNameWithoutExtension(b.File) : null;
        }

        void Push(ScriptBlock block)
        {
            ScriptFrame f = new ScriptFrame();
            f.Block = block;
            f.Pc = 0;
            frames.Add(f);
            if (block != null && block.Kind == ScriptBlockKind.Vig)
                Soulbringer.Play.PlayEvents.Emit("vig", block.Name, LevelOf(block));   // playtest log (docs/playlog.md)
        }

        // Cooperative safety limit: preserve the frame and resume next tick, including WHILE/RunS loops
        // without waits. The outer guard alone cannot interrupt StepFrames (script_run_node_frame 0x618fe0).
        public const int LinesPerRun = 10000;

        void Run()
        {
            int linesLeft = LinesPerRun;
            for (int guard = 0; guard < 100000; guard++)
            {
                if (wait != null)
                {
                    if (!Skipping && !advanceWait && !wait.Done(this))
                    {
                        if (wait.Interactive || GameTime - waitSince < WatchdogUnits)
                            return;
                        ScriptBlock rb = RunningBlock();
                        Note("script: watchdog: " + (rb != null ? rb.Name : "?") + " " + wait.Describe() + " ended after "
                            + ((GameTime - waitSince) / 1.5).ToString("F0") + " s");
                        wait.FastForward(this);
                    }
                    wait = null;
                    advanceWait = false;
                }
                if (frames.Count > 0)
                {
                    if (!StepFrames(ref linesLeft))
                        return;
                    continue;
                }
                if (queued.Count > 0)
                {
                    ScriptBlock b = queued[0];
                    queued.RemoveAt(0);
                    Push(b);
                    continue;
                }
                Skipping = false;
                if (scanPos < 0)
                {
                    if (scannedThisTick)
                        return;
                    scannedThisTick = true;
                    Pulses.Advance((int)pendingMs);
                    pendingMs -= (int)pendingMs;
                    scanPos = 0;
                    Messages.BeginPass();
                }
                bool started = false;
                while (!Paused && scanPos < Blocks.Count)
                {
                    ScriptBlock b = Blocks[scanPos++];
                    if (b.Kind != ScriptBlockKind.Vig || b.Trigger == null)
                        continue;
                    if (b.Trigger.Eval(this))
                    {
                        Vignettes++;
                        if (Logging)
                            Note("vig: " + b.Name + " (" + b.File + ")");
                        Push(b);
                        started = true;
                        break;
                    }
                }
                if (started)
                    continue;
                scanPos = -1;
                Pulses.Clear();
                if (!Paused)
                    Messages.EndPass();
                return;
            }
            Note("script: runaway loop stopped");
        }

        // Runs lines of the top frame until a wait starts or every frame has ended.
        bool StepFrames(ref int linesLeft)
        {
            while (frames.Count > 0 && wait == null)
            {
                ScriptFrame f = frames[frames.Count - 1];
                if (Aborted || f.Pc < 0 || f.Pc >= f.Block.Lines.Count)
                {
                    frames.RemoveAt(frames.Count - 1);
                    if (f.Block.Kind == ScriptBlockKind.Vig && !Aborted && f.Pc >= f.Block.Lines.Count)
                        Soulbringer.Play.PlayEvents.Emit("vig_end", f.Block.Name, LevelOf(f.Block));
                    if (f.SuspendedWait != null && !Aborted)
                    {
                        wait = f.SuspendedWait;
                        waitSince = f.SuspendedSince;
                        advanceWait = f.SuspendedAdvance;
                    }
                    continue;
                }
                if (linesLeft-- <= 0)
                {
                    NoteOnce("script: instruction budget reached in " + f.Block.Name + "; resuming next tick");
                    return false;
                }
                ExecLine(f);
            }
            return true;
        }

        bool Is(ScriptBlock b, int i, string keyword)
        {
            return string.Equals(b.Lines[i].Words[0], keyword, StringComparison.OrdinalIgnoreCase);
        }

        bool Cond(ScriptLine line)
        {
            if (!line.ExprParsed)
            {
                line.ExprParsed = true;
                List<string> w = new List<string>(line.Words);
                line.Expr = ScriptExpr.Parse(w, 1, out line.ExprError);
                if (line.Expr == null)
                    Note("script: " + line.Number + ": bad condition: " + line.ExprError);
            }
            return line.Expr != null && line.Expr.Eval(this);
        }

        // Executes the line at f.Pc and moves f.Pc on; a structure error ends the frame.
        // was: script_interp_exec_line (0x619200)
        void ExecLine(ScriptFrame f)
        {
            ScriptBlock b = f.Block;
            List<ScriptLine> lines = b.Lines;
            int pc = f.Pc;
            ScriptLine line = lines[pc];
            int n, depth;
            if (line.Is("IF"))
            {
                if (Cond(line))
                {
                    f.Open.Add(-1);
                    f.Pc = pc + 1;
                    return;
                }
                depth = 0;
                for (n = pc + 1; n < lines.Count; n++)
                {
                    if (Is(b, n, "IF")) depth++;
                    else if (Is(b, n, "ENDIF")) { if (depth == 0) break; depth--; }
                    else if (Is(b, n, "ELSE") && depth == 0) break;
                }
                if (n >= lines.Count) { Fail(f, line, "IF without ENDIF"); return; }
                if (!Is(b, n, "ENDIF"))
                    f.Open.Add(-1);
                f.Pc = n + 1;
                return;
            }
            if (line.Is("WHILE"))
            {
                if (BeforeWhile != null)
                    BeforeWhile(f, line);   // run-time original-bug fixes keyed on one loop (OB-015)
                if (Cond(line))
                {
                    f.Open.Add(pc);
                    f.Pc = pc + 1;
                    return;
                }
                depth = 0;
                for (n = pc + 1; n < lines.Count; n++)
                {
                    if (Is(b, n, "WHILE")) depth++;
                    else if (Is(b, n, "ENDWHILE")) { if (depth == 0) break; depth--; }
                }
                if (n >= lines.Count) { Fail(f, line, "WHILE without ENDWHILE"); return; }
                f.Pc = n + 1;
                return;
            }
            if (line.Is("ENDIF"))
            {
                if (f.Open.Count == 0 || f.Open[f.Open.Count - 1] != -1) { Fail(f, line, "ENDIF without IF"); return; }
                f.Open.RemoveAt(f.Open.Count - 1);
                f.Pc = pc + 1;
                return;
            }
            if (line.Is("ENDWHILE"))
            {
                if (f.Open.Count == 0 || f.Open[f.Open.Count - 1] < 0) { Fail(f, line, "ENDWHILE without WHILE"); return; }
                f.Pc = f.Open[f.Open.Count - 1];
                f.Open.RemoveAt(f.Open.Count - 1);
                return;
            }
            if (line.Is("ELSE"))
            {
                // The end of a taken IF branch: skip to after the matching ENDIF.
                depth = 0;
                for (n = pc + 1; n < lines.Count; n++)
                {
                    if (Is(b, n, "IF")) depth++;
                    else if (Is(b, n, "ENDIF")) { if (depth == 0) break; depth--; }
                }
                if (n >= lines.Count || f.Open.Count == 0 || f.Open[f.Open.Count - 1] != -1) { Fail(f, line, "ELSE without IF/ENDIF"); return; }
                f.Open.RemoveAt(f.Open.Count - 1);
                f.Pc = n + 1;
                return;
            }
            if (line.Is("SWITCH"))
            {
                int value;
                if (line.Words.Length < 2 || !SwitchValue(line.Words[1], out value)) { Fail(f, line, "SWITCH without a value"); return; }
                depth = 0;
                for (n = pc + 1; n < lines.Count; n++)
                {
                    bool found = false;
                    if (Is(b, n, "SWITCH")) depth++;
                    else if (Is(b, n, "ENDSWITCH")) { if (depth == 0) found = true; else depth--; }
                    else if (Is(b, n, "CASE") && depth == 0)
                    {
                        if (lines[n].Words.Length != 2) { Fail(f, line, "CASE needs one value"); return; }
                        if (value == Atoi(lines[n].Words[1])) found = true;
                    }
                    else if (Is(b, n, "DEFAULT") && depth == 0) found = true;
                    if (found)
                    {
                        f.Pc = n + 1;
                        return;
                    }
                }
                f.Pc = lines.Count;   // no case: the original's line pointer runs off the end
                return;
            }
            if (line.Is("CASE") || line.Is("DEFAULT"))
            {
                // The end of the taken case: skip past the matching ENDSWITCH.
                depth = 0;
                for (n = pc + 1; n < lines.Count; n++)
                {
                    if (Is(b, n, "SWITCH")) depth++;
                    else if (Is(b, n, "ENDSWITCH")) { if (depth == 0) break; depth--; }
                }
                f.Pc = n + 1;
                return;
            }
            f.Pc = pc + 1;
            if (line.Is("ENDSWITCH"))
                return;
            Execute(line);
        }

        void Fail(ScriptFrame f, ScriptLine line, string what)
        {
            Note("script: " + f.Block.File + ":" + line.Number + ": " + what + " (" + f.Block.Name + " ends)");
            f.Pc = -1;
        }

        // SWITCH values: RAND-n, CHOICE, FLAG-name. was: script_register_eval_command list at interpreter +0x24
        bool SwitchValue(string arg, out int value)
        {
            value = 0;
            if (arg.StartsWith("RAND-", StringComparison.Ordinal))
            {
                value = RandBelow(Atoi(arg.Substring(5)));
                return true;
            }
            if (string.Equals(arg, "CHOICE", StringComparison.OrdinalIgnoreCase))
            {
                value = Choice;
                return true;
            }
            if (arg.StartsWith("FLAG-", StringComparison.Ordinal))
            {
                value = Flags.Get(arg.Substring(5));
                return true;
            }
            return false;
        }

        // RAND-n: (rand() * n) / 32768, truncated. was: script_query_random_below_n_handler (0x5f3050)
        public int RandBelow(int n)
        {
            return (int)((double)Rand.Next() * n * 3.0517578125e-05);
        }

        // C atoi: leading white space, sign, digits; 0 when none.
        public static int Atoi(string s)
        {
            int i = 0;
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t'))
                i++;
            bool neg = false;
            if (i < s.Length && (s[i] == '-' || s[i] == '+'))
            {
                neg = s[i] == '-';
                i++;
            }
            long v = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9' && v < int.MaxValue)
            {
                v = v * 10 + (s[i] - '0');
                i++;
            }
            return (int)(neg ? -v : v);
        }

        // ---- commands ----

        void Execute(ScriptLine line)
        {
            string[] w = line.Words;
            if (ScriptFile.IsComment(w[0]))
                return;
            if (accept != null && !accept(w))
                return;
            CommandsRun++;
            ScriptCommand c = Commands.Find(w[0], w.Length);
            if (c == null)
            {
                string group = ScriptKeywords.GroupOf(w[0]);
                if (group != null)
                    NoteOnce("script: not implemented: " + w[0] + " (" + w.Length + " words, " + group + ")");
                else
                    NoteOnce("script: unknown command: " + line);
                return;
            }
            ScriptWait wt = c.Handler(w);
            if (wt != null && !wt.Done(this))
                wait = wt;
                waitSince = GameTime;
        }

        // Runs one command line outside any block (console `script` command, tests).
        public void ExecuteNow(string text)
        {
            ScriptLine l = new ScriptLine();
            l.Words = ScriptWords.Split(text).ToArray();
            if (l.Words.Length > 0)
                Execute(l);
        }

        // The interpreter's own commands, flags, Wait and the message queue.
        void BindInterpreter()
        {
            ScriptCommandTable t = Commands;
            t.Add("LoadScript", 2, CmdLoadScript);
            t.Add("UnloadScript", 2, CmdUnloadScript);
            t.Add("RunS", 2, CmdRunS);
            t.Add("TryToRunS", 2, CmdTryToRunS);
            t.Add("RunSetup", 1, CmdRunSetup);
            t.Add("LogOff", 1, CmdLogOff);
            t.Add("LogOn", 1, CmdLogOn);
            t.Add("pause", 1, CmdPause);
            t.Add("unpause", 1, CmdUnpause);
            t.Add("abort", 1, CmdAbort);
            t.Add("cancelabort", 1, CmdCancelAbort);
            // Original WorldFxSound handler 0x5beb90 recognizes this without side effects.
            t.Add("PleaseSteveDontMessWithTheLightingAfterThisVignette", 1, CmdNothing);
            t.Add("stepmode", 2, CmdNothing);
            t.Add("swbp", 1, 99, CmdNothing);
            // was: script_handler_flag_commands (0x5e9540)
            t.Add("Set", 3, CmdSet);
            t.Add("ClearFlags", 1, CmdClearFlags);
            t.Add("AddTo", 3, CmdAddTo);
            t.Add("Add", 2, 3, CmdAdd);
            t.Add("Remove", 2, CmdRemove);
            t.Add("RemoveMany", 2, CmdRemoveMany);
            // was: script_handler_character_dialog_door_commands (0x5eb490)
            t.Add("Wait", 2, CmdWait);
            t.Add("PostMsg", 2, CmdPostMsg);
            t.Add("ClearMessageQueue", 1, CmdClearMessageQueue);
        }

        ScriptWait CmdNothing(string[] w) { return null; }

        ScriptWait CmdLoadScript(string[] w)
        {
            LoadFile(w[1]);
            return null;
        }

        ScriptWait CmdUnloadScript(string[] w)
        {
            Unload(w[1]);
            return null;
        }

        ScriptWait CmdRunS(string[] w)
        {
            ScriptBlock b = FindVig(w[1]);
            if (b != null)
                Push(b);
            return null;
        }

        ScriptWait CmdTryToRunS(string[] w)
        {
            ScriptBlock b = FindVig(w[1]);
            if (b != null && b.Trigger != null && b.Trigger.Eval(this))
                Push(b);
            return null;
        }

        ScriptWait CmdRunSetup(string[] w)
        {
            foreach (ScriptBlock b in Blocks)
            {
                if (b.Kind == ScriptBlockKind.Setup)
                {
                    Push(b);
                    break;
                }
            }
            return null;
        }

        ScriptWait CmdLogOff(string[] w) { Logging = false; return null; }
        ScriptWait CmdLogOn(string[] w) { Logging = true; return null; }
        ScriptWait CmdPause(string[] w) { Paused = true; return null; }
        ScriptWait CmdUnpause(string[] w) { Paused = false; return null; }
        ScriptWait CmdAbort(string[] w) { Aborted = true; return null; }
        ScriptWait CmdCancelAbort(string[] w) { Aborted = false; return null; }

        ScriptWait CmdSet(string[] w)
        {
            Flags.Set(w[1], (short)Atoi(w[2]));
            return null;
        }

        ScriptWait CmdClearFlags(string[] w)
        {
            Flags.Clear();
            return null;
        }

        ScriptWait CmdAddTo(string[] w)
        {
            Flags.AddTo(w[1], (short)Atoi(w[2]));
            return null;
        }

        ScriptWait CmdAdd(string[] w)
        {
            Flags.Add(w[1], w.Length == 3 ? (short)Atoi(w[2]) : (short)0);
            return null;
        }

        ScriptWait CmdRemove(string[] w)
        {
            Flags.Remove(w[1]);
            return null;
        }

        ScriptWait CmdRemoveMany(string[] w)
        {
            Flags.RemoveMany(w[1]);
            return null;
        }

        ScriptWait CmdWait(string[] w)
        {
            return new ScriptTimeWait(GameTime + Atoi(w[1]) * WaitUnitsPerMs);
        }

        ScriptWait CmdPostMsg(string[] w)
        {
            Messages.Post(w[1]);
            return null;
        }

        ScriptWait CmdClearMessageQueue(string[] w)
        {
            Messages.Clear();
            return null;
        }

        // ---- conditions ----

        // One condition word, matched like the original's query list (registration order of
        // script_register_builtin_commands 0x5f3fc0); anything unmatched is a flag test (script_cb_flag_exists).
        public bool Atom(string text)
        {
            if (text.StartsWith("MSG-", StringComparison.Ordinal))
                return Messages.Take(text.Substring(4));
            switch (text.ToUpperInvariant())
            {
                case "ONESEC": return Pulses.OneSec;
                case "HALFSEC": return Pulses.HalfSec;
                case "TENTHSEC": return Pulses.TenthSec;
                case "TENSEC": return Pulses.TenSec;
                case "FIVESEC": return Pulses.FiveSec;
                case "ONEMIN": return Pulses.OneMin;
            }
            int op = text.IndexOfAny(new char[] { '=', '>', '<' });
            if (op > 0 && !IsWorldQuery(text))
            {
                string name = text.Substring(0, op);
                if (!Flags.Has(name))
                    return false;
                short v = Flags.Get(name);
                short want = (short)Atoi(text.Substring(op + 1));
                char c = text[op];
                if (c == '=') return v == want;
                if (c == '>') return v > want;
                return v < want;
            }
            if (text.StartsWith("THISLEVEL-", StringComparison.Ordinal))
                return string.Equals(text.Substring(10), Level, StringComparison.OrdinalIgnoreCase);
            if (IsWorldQuery(text))
            {
                bool known = false;
                bool r = Host != null && Host.Query(text, out known);
                if (!known)
                {
                    int dash = text.IndexOf('-');
                    NoteOnce("script: query not implemented: " + (dash > 0 ? text.Substring(0, dash + 1) : text));
                    return false;
                }
                return r;
            }
            return Flags.Has(text);
        }

        // The world queries of the original's list (prefix words and the exact words other than the timers).
        static readonly string[] WorldPrefixes = {
            "POS-", "CC-", "INAREA-", "FLYING-", "ISDEAD-", "DOORSTILL-", "AFFORD-", "ONMAP-", "GOTORE-",
            "OBJINAREA-", "CARTINAREA-", "CARTXPASTPOSID-", "CARTYPASTPOSID-", "LANG-", "DOOROPEN-",
            "DOORCLOSED-", "DISTFROM-", "DAMAGED-", "INCOMBAT-", "HPLESSTHAN-", "HSACTIVE-", "ISINSHOP-",
            "ISPLAYING-", "ISINVISIBLE-", "ISEQUIPED-", "ISEXAMINED-",
        };
        // The whole-word queries (timers and world words): ScriptCoverage.AtomKind.
        public static readonly string[] ExactWords = {
            "ONESEC", "HALFSEC", "TENTHSEC", "TENSEC", "FIVESEC", "ONEMIN",
            "MENUEXIT", "CREDITSPAUSED", "SPEAKING", "CREDITSSKIP", "EPCHANGED", "HASCRUCIBUSREPAIREDSOMETHING",
        };
        // Atom kinds the engine answers itself (the rest go to IScriptHost.Query).
        public static readonly string[] EngineAtoms = {
            "MSG-", "THISLEVEL-", "ONESEC", "HALFSEC", "TENTHSEC", "TENSEC", "FIVESEC", "ONEMIN", "flag", "flag=", "flag>", "flag<",
        };
        static readonly string[] WorldWords = {
            "MENUEXIT", "CREDITSPAUSED", "SPEAKING", "CREDITSSKIP", "EPCHANGED", "HASCRUCIBUSREPAIREDSOMETHING",
        };

        static bool IsWorldQuery(string text)
        {
            foreach (string p in WorldPrefixes)
            {
                if (text.StartsWith(p, StringComparison.Ordinal))
                    return true;
            }
            foreach (string wd in WorldWords)
            {
                if (string.Equals(text, wd, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string Num(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
