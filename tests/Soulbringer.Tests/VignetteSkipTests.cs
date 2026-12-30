// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Cutscene skipping (docs/mechanics/scripting.md "Skip"): the player taps Space or Esc through the eriv ferry
    // intro (ErivFerryVig) and Allis's first talk (TalkToAllis), the nforest Andrus meeting and night, and the
    // market1 pub intro. Each run must reach player control within a tick budget, with the same flags, items,
    // quests and positions as a run where nobody presses anything, for several random seeds and key timings (the
    // stall the player saw was intermittent).
    public class VignetteSkipTests
    {
        public enum Keys { None, Space, Esc, Period }

        readonly ITestOutputHelper output;

        public VignetteSkipTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static string Assets()
        {
            string d = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && d != null; i++, d = System.IO.Path.GetDirectoryName(d))
            {
                string a = System.IO.Path.Combine(d, "assets");
                if (System.IO.Directory.Exists(System.IO.Path.Combine(a, "dialogue")))
                    return a;
            }
            return null;
        }

        static PlaySession Start(string level, int seed, Action<PlaySession> before, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            if (before != null)
                before(s);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            string a = Assets();
            if (a != null)
            {
                // Real page texts and voice-clip lengths: speech lines last as long as in the game.
                scripts.Dialogue.Text = DialogueText.Load(System.IO.Path.Combine(a, "dialogue"), "english");
                scripts.Dialogue.Speakers = SpeakerTable.Load(System.IO.Path.Combine(a, "dialogue"));
                scripts.Dialogue.AudioFiles = Soulbringer.Audio.AudioIndex.Load(System.IO.Path.Combine(a, "audio"));
            }
            scripts.Engine.Rand = new Soulbringer.Atmosphere.CrtRandom((uint)seed);
            scripts.EnterLevel();
            return s;
        }

        // Ticks as the host does (TerrainViewer): Esc skips a letterboxed vignette; Space advances the speech line, or
        // with no line up fast-forwards the current wait. The key goes down every few ticks (jittered by the seed),
        // for one tick. Menus are answered with the next of `picks` (0 = leave). Returns the ticks used until no
        // vignette runs and the player has control, or -1 when the budget ran out.
        static int Play(PlaySession s, ScriptWorld scripts, Keys keys, int seed, int budget, Queue<int> picks, StringBuilder trace)
        {
            Random r = new Random(seed);
            int next = 1 + r.Next(6);
            string last = null;
            int picked = -10;
            for (int i = 0; i < budget; i++)
            {
                if (i > 2 && !scripts.Engine.Busy() && scripts.PlayerControl)
                    return i;
                if (scripts.Dialogue.Choosing)
                {
                    List<int> tags = scripts.Dialogue.Choices.ConvertAll(c => c.Tag);
                    int want = picks != null && picks.Count > 0 ? picks.Dequeue() : 0;
                    scripts.Dialogue.Pick(tags.IndexOf(want));
                    picked = i;
                }
                bool down = false;
                if (keys != Keys.None && i == next)
                {
                    down = true;
                    next = i + 2 + r.Next(1 + seed % 7);
                }
                // Esc also answers a talk menu "leave" (the original's choice loop returns 0 on the skip flag), so it
                // waits until the wanted menu answers have been given.
                if (keys == Keys.Esc && down && scripts.CutsceneActive() && i > picked + 2
                    && (picks == null || picks.Count == 0 || picks.Peek() == 0))
                    scripts.Skip();
                // '.' is read while held (0x202f560): the vignette runs out unrendered; one Update is one drawn frame.
                if (keys == Keys.Period && down)
                    scripts.StartFastSkip();
                if (scripts.FastSkip)
                {
                    s.Update(PlaySession.TickSeconds, new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                    Assert.False(scripts.Dialogue.Speaking);
                    Assert.Empty(s.Sounds);
                    continue;
                }
                bool space = keys == Keys.Space && down;
                if (space && !scripts.Dialogue.Speaking && !scripts.Dialogue.Choosing && scripts.CutsceneActive())
                    scripts.FastForward();
                scripts.Dialogue.Update(PlaySession.TickSeconds, space, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (trace != null)
                {
                    ScriptWait w = scripts.Engine.CurrentWait();
                    ScriptBlock b = scripts.Engine.RunningBlock();
                    string now = (b != null ? b.Name : "-") + " " + (w != null ? w.Describe() : "-");
                    if (now != last)
                        trace.AppendLine(i + " " + now);
                    last = now;
                }
            }
            return -1;
        }

        // Ten-second timers (TENSEC vignettes) run before the snapshot, so a skipped run is not compared earlier
        // than a played one's timer vignettes.
        static void Settle(PlaySession s, ScriptWorld scripts)
        {
            for (int i = 0; i < 900; i++)
            {
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
            Assert.True(Play(s, scripts, Keys.None, 1, 20000, null, null) > 0);
        }

        // What must not depend on skipping: every flag, the inventory, the quest log, gold, experience, where the hero
        // and the named persons stand (in steps of two arrival distances), and the fade/letterbox state.
        static string Snapshot(PlaySession s, ScriptWorld scripts, params string[] persons)
        {
            StringBuilder b = new StringBuilder();
            foreach (KeyValuePair<string, short> f in s.World.Flags.Values)
                b.Append("flag ").Append(f.Key).Append('=').Append(f.Value).AppendLine();
            foreach (Soulbringer.Items.Item it in s.World.Player.Backpack)
            {
                if (it != null)
                    b.Append("item ").AppendLine(it.Label);
            }
            b.Append("gold ").Append(s.World.Player.Gold).AppendLine();
            foreach (QuestEntry q in s.World.Quests.Entries)
                b.Append("quest ").Append(q.Id).Append(' ').Append(q.Active).AppendLine();
            b.Append("xp ").Append(s.World.Experience).AppendLine();
            b.Append("fade to ").Append(scripts.FadeTarget.ToString("F2")).Append(" widescreen ").Append(scripts.Widescreen).AppendLine();
            Place(b, "P", scripts.Hero);
            foreach (string p in persons)
                Place(b, p, scripts.Actor(p));
            return b.ToString();
        }

        // Positions to the unit; Compare accepts a walk that stops up to a step short of where the played one did
        // (arrival counts within ArriveDistance; a blocked walk ends next to the body in the way).
        static void Place(StringBuilder b, string name, ScriptActor a)
        {
            if (a == null)
            {
                b.Append("pos ").Append(name).AppendLine(" absent");
                return;
            }
            b.Append("pos ").Append(name).Append(' ').Append((int)a.Mover.X).Append(' ').Append((int)a.Mover.Y)
                .Append(" task ").Append(a.Task).AppendLine();
        }

        public const float PlaceTolerance = 3 * ScriptActor.ArriveDistance;

        static bool Near(string a, string b)
        {
            string[] x = a.Split(' '), y = b.Split(' ');
            if (x.Length != 6 || y.Length != 6 || x[1] != y[1] || x[5] != y[5])
                return false;
            float dx = float.Parse(x[2]) - float.Parse(y[2]), dy = float.Parse(x[3]) - float.Parse(y[3]);
            return dx * dx + dy * dy <= PlaceTolerance * PlaceTolerance;
        }

        void Compare(string want, string got, string what)
        {
            string[] w = want.Split('\n'), g = got.Split('\n');
            if (w.Length == g.Length)
            {
                bool same = true;
                for (int i = 0; i < w.Length && same; i++)
                    same = w[i] == g[i] || (w[i].StartsWith("pos ") && Near(w[i], g[i]));
                if (same)
                    return;
            }
            HashSet<string> a = new HashSet<string>(want.Split('\n')), b = new HashSet<string>(got.Split('\n'));
            foreach (string l in want.Split('\n'))
                if (!b.Contains(l)) output.WriteLine(what + " - " + l);
            foreach (string l in got.Split('\n'))
                if (!a.Contains(l)) output.WriteLine(what + " + " + l);
            Assert.Equal(want, got);
        }

        // ---- eriv: the ferry and Allis's first talk ----

        string Ferry(Keys keys, int seed, out int ferryTicks, out int talkTicks, StringBuilder trace)
        {
            ScriptWorld scripts;
            PlaySession s = Start("eriv", seed, null, out scripts);
            ferryTicks = Play(s, scripts, keys, seed, 20000, null, trace);
            Assert.True(ferryTicks > 0, "ferry: no player control (" + keys + ", seed " + seed + ")\n" + trace);
            Assert.True(s.World.Flags.Has("gd_PLAYED_INTRO"));
            Settle(s, scripts);
            string after = Snapshot(s, scripts, "ALLIS");
            // Clicking Allis from beside her (she is home in her hut after the ferry).
            ScriptActor allis = scripts.Actor("ALLIS");
            Assert.NotNull(allis);
            s.Teleport(allis.Mover.X + 100, allis.Mover.Y, 0);
            scripts.Engine.Messages.Post("iALLIS");
            talkTicks = Play(s, scripts, keys, seed, 20000, new Queue<int>(new[] { 0 }), trace);
            Assert.True(talkTicks > 0, "TalkToAllis: no player control (" + keys + ", seed " + seed + ")\n" + trace);
            Settle(s, scripts);
            return after + "--- after TalkToAllis\n" + Snapshot(s, scripts, "ALLIS");
        }

        [GameDataFact]
        public void FerryAndAllisSkipToTheSameState()
        {
            int fNone, tNone;
            string want = Ferry(Keys.None, 1, out fNone, out tNone, null);
            output.WriteLine("no keys: ferry " + fNone + " ticks, talk " + tNone);
            Assert.Contains("item key-to-allis-hut", want);
            foreach (Keys k in new[] { Keys.Space, Keys.Esc, Keys.Period })
            {
                for (int seed = 1; seed <= 6; seed++)
                {
                    StringBuilder trace = new StringBuilder();
                    int f, t;
                    string got = Ferry(k, seed, out f, out t, trace);
                    output.WriteLine(k + " seed " + seed + ": ferry " + f + " ticks, talk " + t);
                    Compare(want, got, k + " seed " + seed);
                    // Tapping a key gets through the ferry in a fraction of its played length (3000+ ticks); with
                    // '.' each counted step is a whole unrendered frame of up to 1200 ticks.
                    Assert.True(f < (k == Keys.Space ? 900 : 120), k + " seed " + seed + ": ferry took " + f + " ticks\n" + trace);
                }
            }
        }

        // Space alone never meets a wait it cannot get past: while it is tapped, no ferry wait lasts long.
        [GameDataFact]
        public void SpaceNeverStallsOnAFerryWait()
        {
            for (int seed = 1; seed <= 6; seed++)
            {
                StringBuilder trace = new StringBuilder();
                ScriptWorld scripts;
                PlaySession s = Start("eriv", seed, null, out scripts);
                Assert.True(Play(s, scripts, Keys.Space, seed, 20000, null, trace) > 0);
                int prev = 0, worst = 0;
                foreach (string line in trace.ToString().Split('\n'))
                {
                    int sp = line.IndexOf(' ');
                    if (sp <= 0)
                        continue;
                    int tick = int.Parse(line.Substring(0, sp));
                    worst = Math.Max(worst, tick - prev);
                    prev = tick;
                }
                output.WriteLine("seed " + seed + ": longest single wait " + worst + " ticks");
                Assert.True(worst < 200, "seed " + seed + ": a wait held " + worst + " ticks\n" + trace);
            }
        }

        // A driver that only runs the game ticks (no Dialogue.Update of its own, as a headless new game started like
        // BrigandPopulationTests): the speech lines still end, since the game tick steps the dialogue as the original's
        // frame does (game_run_frame 0x5edbd4 -> ui_portrait_speech_advance 0x454e34). Before, every Say of the
        // ferry held until the 2-minute watchdog and the intro took ~17 min. Played, skipped from the engine (the
        // level-exit skip) and skipped with the key, with and without the real text and voice lengths.
        [GameDataFact]
        public void FerryEndsWhenOnlyTheGameTicks()
        {
            foreach (bool texts in new[] { false, true })
            {
                foreach (int how in new[] { 0, 1, 2 })
                {
                    ScriptWorld scripts;
                    PlaySession s = Start("eriv", 1, null, out scripts);
                    if (!texts)
                        scripts.Dialogue = new DialogueSystem();
                    int i;
                    for (i = 0; i < 12000; i++)
                    {
                        if (i > 2 && !scripts.Engine.Busy() && scripts.PlayerControl)
                            break;
                        if (how == 1 && i % 15 == 0)
                            scripts.Engine.Skip();
                        if (how == 2 && i % 15 == 0 && scripts.CutsceneActive())
                            scripts.Skip();
                        s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                    }
                    output.WriteLine("texts " + texts + " skip " + how + ": " + i + " ticks");
                    Assert.True(i < 12000, "texts " + texts + " skip " + how + ": no player control");
                    Assert.True(s.World.Flags.Has("gd_PLAYED_INTRO"));
                    Assert.DoesNotContain(scripts.Engine.Log, l => l.StartsWith("script: watchdog"));
                    if (how > 0)
                        Assert.True(i < 200, "skip " + how + " took " + i + " ticks");
                }
            }
        }

        // ---- nforest: MeetAndrus, then the Sleep scene ----

        static void InAndrusDoorway(PlaySession s)
        {
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, "IN_ANDRUS_DOORWAY", StringComparison.OrdinalIgnoreCase))
                {
                    int[] q = r.Rects[0];
                    s.Teleport((q[0] + q[2]) * 0.5f, (q[1] + q[3]) * 0.5f, 0);
                    return;
                }
            }
            Assert.Fail("no area IN_ANDRUS_DOORWAY");
        }

        string Andrus(Keys keys, int seed, out int ticks)
        {
            ScriptWorld scripts;
            PlaySession s = Start("nforest", seed, p => p.World.Flags.Add("f_PLAYED_INTRO_PUB_VIG", 1), out scripts);
            Assert.True(Play(s, scripts, Keys.None, seed, 600, null, null) > 0);
            InAndrusDoorway(s);
            StringBuilder trace = new StringBuilder();
            int meet = Play(s, scripts, keys, seed, 40000, new Queue<int>(new[] { 0 }), trace);
            Assert.True(meet > 0, "MeetAndrus: no player control (" + keys + ")\n" + trace);
            Assert.True(s.World.Flags.Has("ce_ANDRUS"));
            scripts.Engine.Messages.Post("iANDRUS");
            int sleep = Play(s, scripts, keys, seed, 40000, new Queue<int>(new[] { 5 }), trace);
            Assert.True(sleep > 0, "Sleep: no player control (" + keys + ")\n" + trace);
            Assert.True(s.World.Flags.Has("mj_SLEPT_AT_ANDRUS"));
            ticks = meet + sleep;
            Settle(s, scripts);
            // Andrus goes about his day (an ambient walk) after the night: where he is depends on the time since.
            return Snapshot(s, scripts) + "ANDRUS present " + (scripts.Actor("ANDRUS") != null) + "\n";
        }

        [GameDataFact]
        public void AndrusMeetingAndNightSkipToTheSameState()
        {
            int tNone;
            string want = Andrus(Keys.None, 1, out tNone);
            output.WriteLine("no keys: " + tNone + " ticks");
            foreach (Keys k in new[] { Keys.Space, Keys.Esc })
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    int t;
                    string got = Andrus(k, seed, out t);
                    output.WriteLine(k + " seed " + seed + ": " + t + " ticks");
                    Compare(want, got, "Andrus " + k + " seed " + seed);
                    Assert.True(t < tNone, k + ": skipping was not faster");
                }
            }
        }

        // ---- market1: the pub intro ----

        string Pub(Keys keys, int seed, out int ticks)
        {
            ScriptWorld scripts;
            PlaySession s = Start("market1", seed, null, out scripts);
            StringBuilder trace = new StringBuilder();
            ticks = Play(s, scripts, keys, seed, 40000, new Queue<int>(), trace);
            Assert.True(ticks > 0, "market1: no player control (" + keys + ")\n" + trace);
            Settle(s, scripts);
            return Snapshot(s, scripts);
        }

        [GameDataFact]
        public void PubIntroSkipsToTheSameState()
        {
            int tNone;
            string want = Pub(Keys.None, 1, out tNone);
            output.WriteLine("no keys: " + tNone + " ticks");
            foreach (Keys k in new[] { Keys.Space, Keys.Esc })
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    int t;
                    string got = Pub(k, seed, out t);
                    output.WriteLine(k + " seed " + seed + ": " + t + " ticks");
                    Compare(want, got, "pub " + k + " seed " + seed);
                }
            }
        }

        // The watchdog: a wait that cannot end in time (UUComplete on a person whose controller never completes,
        // with a 1000 s timeout) is ended and logged instead of holding the vignette.
        [GameDataFact]
        public void WatchdogEndsAWaitThatNeverEnds()
        {
            ScriptWorld scripts;
            PlaySession s = Start("eriv", 1, p => p.World.Flags.Add("gd_PLAYED_INTRO", 1), out scripts);
            Assert.True(Play(s, scripts, Keys.None, 1, 2000, null, null) > 0);
            ScriptFile f = ScriptFile.Parse("VIG Hang FALSE\r\n LookAtTurnFollow ALLIS P\r\n UUComplete ALLIS 1000\r\n Add gt_HANG_DONE\r\nEND\r\n", "test.s");
            scripts.Engine.AddFile(f);
            scripts.Engine.RunBlock(scripts.Engine.FindVig("Hang"));
            int ticks = Play(s, scripts, Keys.None, 1, 20000, null, null);
            Assert.True(ticks > 0);
            Assert.True(s.World.Flags.Has("gt_HANG_DONE"));
            Assert.Contains(scripts.Engine.Log, l => l.StartsWith("script: watchdog: Hang"));
        }
    }
}
