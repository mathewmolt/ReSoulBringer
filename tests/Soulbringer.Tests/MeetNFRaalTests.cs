// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // nforest.s, Uncle Andrus's cabin. MeetNFRaal: the Raal placed outside the empty shack (EnterEmptyShack,
    // gt_PLACED_RAAL) mind-controls the hero (QuickSay Hx028j, Say ra0001 RAAL, QuickSay Hx0030, Say ra0002 RAAL,
    // QuickSay Hx0029), runs off (gt_D_RAAL_WALKING) and D_RaalArrived removes him at D_RAAL2. DeathOfAndrus (after
    // mj_BEEN_TO_HEX; SETUP places ANDRUS at pANDRUS_DYING fighting NF_HEX_SEEKER, Andrus_v_Tamaran keeps both alive):
    // Hx0238, SetHP ANDRUS 1, WHILE !ISDEAD-ANDRUS, xs0001 / Hx242b / xs0003, AttackDemo2 NF_HEX_SEEKER.
    // Each vignette must run to its END with and without the cutscene skip, its NPC lines queued.
    public class MeetNFRaalTests
    {
        readonly ITestOutputHelper output;

        public MeetNFRaalTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static void StandIn(PlaySession s, string area)
        {
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, area, StringComparison.OrdinalIgnoreCase))
                {
                    int[] q = r.Rects[0];
                    s.Teleport((q[0] + q[2]) * 0.5f, (q[1] + q[3]) * 0.5f, 0);
                    return;
                }
            }
            Assert.Fail("no area " + area);
        }

        static void Tick(PlaySession s, ScriptWorld scripts)
        {
            scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
            s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        // Logs each command as it runs; collects the speech lines that started.
        bool attackDemo2Ran;

        List<string> Trace(ScriptWorld scripts, bool log)
        {
            List<string> lines = new List<string>();
            foreach (List<ScriptCommand> list in scripts.Engine.Commands.Commands.Values)
            {
                foreach (ScriptCommand c in list)
                {
                    ScriptHandler h = c.Handler;
                    c.Handler = w =>
                    {
                        if (w.Length > 0 && string.Equals(w[0], "AttackDemo2", StringComparison.OrdinalIgnoreCase))
                            attackDemo2Ran = true;
                        ScriptWait r = h(w);
                        if (log)
                            output.WriteLine(string.Format("  t={0:F2} {1} -> {2}", scripts.Engine.GameTime, string.Join(" ", w),
                            r == null ? "-" : r.GetType().Name));
                        if (scripts.Dialogue.Speaking && (lines.Count == 0 || lines[lines.Count - 1] != scripts.Dialogue.LineId))
                            lines.Add(scripts.Dialogue.LineId);
                        return r;
                    };
                }
            }
            return lines;
        }

        // Ticks until `done` with the vignette idle; with skip, presses the skip key while it runs.
        int RunUntil(PlaySession s, ScriptWorld scripts, Func<bool> done, bool skip, int max)
        {
            for (int i = 0; i < max; i++)
            {
                Tick(s, scripts);
                if (skip && scripts.Engine.Busy() && i % 20 == 5)
                    scripts.Skip();
                if (i > 5 && done() && !scripts.Engine.Busy())
                    return i;
            }
            ScriptWait w = scripts.Engine.CurrentWait();
            Assert.Fail("stalled in " + scripts.Engine.RunningBlock()?.Name + " on " + (w == null ? "-" : w.Describe()));
            return max;
        }

        void MeetRaal(bool skip)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            for (int i = 0; i < 300; i++)
                Tick(s, scripts);
            StandIn(s, "ANDRUS-SHACK");
            RunUntil(s, scripts, () => s.World.Flags.Has("gt_PLACED_RAAL"), false, 20000);
            Assert.NotNull(s.Combat.Find("RAAL"));

            List<string> lines = Trace(scripts, !skip);
            StandIn(s, "NEAR_NF_RAAL");
            int t = RunUntil(s, scripts, () => s.World.Flags.Has("ce_RAAL"), skip, 20000);
            output.WriteLine("MeetNFRaal ended after " + t + " ticks; lines " + string.Join(",", lines));
            Assert.True(s.World.Flags.Has("gt_D_RAAL_WALKING"));
            Assert.False(scripts.Widescreen);
            if (!skip)
                Assert.Equal(new[] { "Hx028j", "ra0001", "Hx0030", "ra0002", "Hx0029" }, lines.ToArray());

            // D_RaalArrived: the Raal reaches D_RAAL2 and is removed.
            t = RunUntil(s, scripts, () => !s.World.Flags.Has("gt_D_RAAL_WALKING"), false, 20000);
            output.WriteLine("D_RaalArrived after " + t + " ticks");
            Soulbringer.Combat.Fighter raal = s.Combat.Find("RAAL");
            Assert.True(raal == null || !raal.Alive());
        }

        [GameDataFact]
        public void MeetingTheRaalRunsToTheEnd() { MeetRaal(false); }

        [GameDataFact]
        public void SkippingTheRaalMeetingEnds() { MeetRaal(true); }

        // From a saved game in nforest (Raal met, slept at Andrus's), back from the Hex with the hero far off: the
        // fight goes on, the hero walks into DISTFROM-P-ANDRUS-15 / NEAR_ANDRUS_BODY.
        PlaySession AtAndrusFight()
        {
            string root = AppContext.BaseDirectory;
            while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "Soulbringer.sln")))
                root = System.IO.Path.GetDirectoryName(root.TrimEnd(System.IO.Path.DirectorySeparatorChar));
            string dir = root == null ? null : System.IO.Path.Combine(root, "build/saves/user-nforest-88");
            if (dir == null || !System.IO.Directory.Exists(dir))
                return null;   // the saved game is not in this checkout
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            Assert.True(w.Flags.Has("ce_RAAL"));
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            scripts = s.Script;
            scripts.Dialogue = scripts.Dialogue ?? new DialogueSystem();
            // Back from the Hex as in the game: mj_BEEN_TO_HEX comes from faith (festival's end) and the hero travels
            // back into nforest, whose SETUP then places Andrus dying and gives him and Tamaran MeleeAttack over
            // whatever they were doing. A load runs no SETUP (save_read_game_file 0x598190: EnteringMap and
            // TempSetup only), so the flag must not be added to the loaded save itself: there the saved
            // AndrusActions chores rightly win and Andrus walks off to pAN_WORK1.
            s.World.Flags.Add("mj_BEEN_TO_HEX", 1);
            s.RequestLevel("newhex", null);
            s.EnterPendingLevel(fs);
            PersonControlTests.Settle(s, scripts);
            s.RequestLevel("nforest", null);
            s.EnterPendingLevel(fs);
            Assert.True(s.Combat.Find("ANDRUS").Actor.Control is AttackControl, "SETUP's MeleeAttack ANDRUS");
            Assert.NotNull(s.Combat.Find("ANDRUS"));
            Assert.NotNull(s.Combat.Find("NF_HEX_SEEKER"));
            s.Teleport(6291, 13791, 0);
            for (int i = 0; i < 1800; i++)
                Tick(s, scripts);
            Assert.True(s.Combat.Find("ANDRUS").Alive());
            Assert.True(s.Combat.Find("NF_HEX_SEEKER").Alive());

            return s;
        }

        void DeathOfAndrus(bool skip)
        {
            PlaySession s = AtAndrusFight();
            if (s == null)
                return;
            ScriptWorld scripts = s.Script;
            Soulbringer.Combat.Fighter andrus = s.Combat.Find("ANDRUS");
            double hpOneAt = -1, deadAt = -1;
            List<string> lines = Trace(scripts, !skip);
            StandIn(s, "NEAR_ANDRUS_BODY");
            // After ANDRUS dies the seeker (MeleeAttack, its foe locked on ANDRUS) waits through xs0001 / Hx242b /
            // xs0003: no attack and no damage to the hero until AttackDemo2 NF_HEX_SEEKER.
            Soulbringer.Combat.Fighter seeker = s.Combat.Find("NF_HEX_SEEKER"), hero = s.Combat.Hero;
            int heroHp = -1, quietTicks = 0;
            object swingAtDeath = null;   // the killing swing may play out
            int t = RunUntil(s, scripts, () =>
            {
                if (hpOneAt < 0 && andrus.Hp == 1) hpOneAt = scripts.Engine.GameTime;
                if (deadAt < 0 && !andrus.Alive()) deadAt = scripts.Engine.GameTime;
                if (!s.Combat.Find("ANDRUS").Alive() && !attackDemo2Ran)
                {
                    if (heroHp < 0)
                    {
                        heroHp = hero.Hp;
                        swingAtDeath = seeker.Current;
                    }
                    Assert.True(hero.Hp >= heroHp, "the hero was hurt during the dialogue after Andrus' death");
                    Assert.True((seeker.Current == null || seeker.Current == swingAtDeath) && seeker.Queue.Count <= 1, "the seeker attacked during the dialogue");
                    quietTicks++;
                }
                return s.World.Flags.Has("f_ANDRUS_DEAD");
            }, skip, 20000);
            output.WriteLine("DeathOfAndrus ended after " + t + " ticks; quiet " + quietTicks + "; lines " + string.Join(",", lines));
            output.WriteLine("Tamaran's kill took " + (deadAt - hpOneAt).ToString("F2") + " game-time units after SetHP ANDRUS 1");
            Assert.False(s.Combat.Find("ANDRUS").Alive());
            // OB-015 must not have stepped in: the seeker struck the killing blow well inside the timeout.
            Assert.Same(seeker, andrus.LastHitBy);
            if (hpOneAt >= 0)
                Assert.True(deadAt - hpOneAt < ScriptWorld.AndrusDeathTimeout);
            Assert.False(scripts.Widescreen);
            Assert.True(attackDemo2Ran);
            Assert.True(quietTicks > 0);
            if (!skip)
                Assert.Equal(new[] { "Hx0238", "xs0001", "Hx242b", "xs0003" }, lines.ToArray());

            // AttackDemo2: now he goes for the hero.
            bool attacked = false;
            for (int i = 0; i < 3000 && !attacked; i++)
            {
                Tick(s, scripts);
                attacked = seeker.Current != null || seeker.Queue.Count > 0;
            }
            Assert.True(attacked, "the seeker never attacked after AttackDemo2");
            Assert.Same(hero, seeker.Target);
        }

        // OB-015: Tamaran dead, absent or unable to strike leaves `WHILE !ISDEAD-ANDRUS` waiting forever. "dead": the
        // seeker is killed before the scene; "frozen": FreezeC-style suspended, so the kill never comes.
        void AndrusWithoutTamaran(string how, bool fixOff)
        {
            PlaySession s = AtAndrusFight();
            if (s == null)
                return;
            ScriptWorld scripts = s.Script;
            s.OriginalAndrusDeathWait = fixOff;
            Soulbringer.Combat.Fighter andrus = s.Combat.Find("ANDRUS"), seeker = s.Combat.Find("NF_HEX_SEEKER");
            if (how == "dead")
                s.Combat.Damage(seeker, seeker.Hp, null);
            else
                seeker.Frozen = true;
            Assert.True(andrus.Alive());
            Trace(scripts, false);
            StandIn(s, "NEAR_ANDRUS_BODY");
            double hpOneAt = -1;
            if (fixOff)
            {
                for (int i = 0; i < 6000; i++)
                {
                    Tick(s, scripts);
                    if (hpOneAt < 0 && andrus.Hp == 1) hpOneAt = scripts.Engine.GameTime;
                }
                Assert.True(hpOneAt >= 0, "the scene never reached SetHP ANDRUS 1");
                Assert.True(andrus.Alive());
                Assert.True(scripts.Widescreen);
                Assert.Equal("DeathOfAndrus", scripts.Engine.RunningBlock()?.Name);
                Assert.False(attackDemo2Ran);
                return;
            }
            double deadAt = -1, startAt = -1;
            int t = RunUntil(s, scripts, () =>
            {
                if (how == "frozen")
                    seeker.Hp = seeker.HpMax;   // Andrus goes on striking him: he must not die before the timeout
                if (startAt < 0 && scripts.Widescreen) startAt = scripts.Engine.GameTime;
                if (deadAt < 0 && !andrus.Alive()) deadAt = scripts.Engine.GameTime;
                return attackDemo2Ran;
            }, false, 20000);
            output.WriteLine(how + ": DeathOfAndrus ended after " + t + " ticks; Andrus died " + (deadAt - startAt).ToString("F2") + " units after the scene began");
            Assert.False(andrus.Alive());
            Assert.True(andrus.Dead || andrus.Hp == 0);
            Assert.False(scripts.Widescreen);
            if (how == "dead")
                Assert.True(deadAt - startAt < ScriptWorld.AndrusDeathTimeout / 2, "a dead seeker should not wait for the timeout");
            else
                Assert.True(deadAt - startAt >= ScriptWorld.AndrusDeathTimeout, "a stuck seeker waits the timeout");
        }

        [GameDataFact]
        public void OB015DeadTamaranStillEndsDeathOfAndrus() { AndrusWithoutTamaran("dead", false); }

        [GameDataFact]
        public void OB015StuckTamaranEndsDeathOfAndrusAfterTimeout() { AndrusWithoutTamaran("frozen", false); }

        [GameDataFact]
        public void OB015OffDeathOfAndrusWaitsForever() { AndrusWithoutTamaran("dead", true); }

        [GameDataFact]
        public void DeathOfAndrusRunsToTheEnd() { DeathOfAndrus(false); }

        [GameDataFact]
        public void SkippingDeathOfAndrusEnds() { DeathOfAndrus(true); }
    }
}
