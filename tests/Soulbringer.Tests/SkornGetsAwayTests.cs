// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Camera;
using Soulbringer.Combat;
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
    // OB-031 (docs/original-bug-fixes.md): Skorn gets away alive from the Dark Hex and the Palace of Souls,
    // also when a blow would have killed him. His shipped run in the Dark Hex: SkornEscapeTests.
    public class SkornGetsAwayTests
    {
        readonly ITestOutputHelper output;

        public SkornGetsAwayTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        sealed class Game
        {
            public PlaySession S;
            public ScriptWorld W;
            public bool SceneSeen, BarsSeen, KneelSeen;
            public int VanishTicks;   // ticks the scene goes on with him unseen and the camera still on his spot

            public Fighter Skorn { get { return S.Combat.Find("SKORN"); } }
            public bool Has(string flag) { return W.Engine.Flags.Has(flag); }

            public void Play(int ticks)
            {
                for (int i = 0; i < ticks; i++)
                {
                    S.World.Hp = S.World.HpMax;
                    S.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
                    W.Dialogue.StopSpeech();
                    ScriptBlock b = W.Engine.RunningBlock();
                    if (b == null || b.Name != OriginalBugFixes.SkornSlipsVig) continue;
                    SceneSeen = true;
                    BarsSeen |= W.Widescreen;
                    Fighter f = Skorn;
                    if (f != null && !S.PersonDrawn(f) && Math.Abs(S.Camera.Target.X - f.Mover.X) + Math.Abs(S.Camera.Target.Y - f.Mover.Y) < 50)
                        VanishTicks++;
                    KneelSeen |= Skorn != null && Skorn.Actor != null && Skorn.Actor.Task == ScriptTask.Capture;
                }
            }

            public int Until(string flag, int ticks)
            {
                int n = 0;
                while (n < ticks && !Has(flag)) { Play(1); n++; }
                return n;
            }

            public void Strike(int loss) { S.Combat.Damage(Skorn, loss, S.Combat.Hero); }
        }

        static Game Enter(string level, bool original, params string[] flags)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Game g = new Game();
            g.S = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            g.S.OriginalSkornEscape = original;
            g.S.World.Flags.Set("hp_SKORN_HEX", 2000);
            g.S.World.Flags.Set("hp_SKORN_WELL", 1000);
            foreach (string f in flags) g.S.World.Flags.Set(f, 1);
            g.W = new ScriptWorld(g.S);
            g.W.Dialogue = new DialogueSystem();
            g.W.EnterLevel();
            return g;
        }

        // The Palace, his talk over and the fight on.
        static Game Palace(bool original)
        {
            Game g = Enter("wsoul1", original, "gt_PURSUE_SKORN_TO_UPPERWELL");
            g.Until("gt_P_WS1_FIGHT", 3600);
            Assert.True(g.Has("gt_P_WS1_FIGHT"));
            g.Play(30);
            return g;
        }

        static Game DarkHex(bool original)
        {
            Game g = Enter("dhex2", original, "f_JALASTOR_DEAD", "f_MAHORAZ_DEAD", "f_KALDARATH_DEAD", "f_TAMARAN_DEAD", "f_BART_DEAD");
            g.Play(60);
            g.S.Teleport(g.Skorn.Mover.X + 300, g.Skorn.Mover.Y, 0);
            g.Until("gt_CHASING_SKORN", 3000);
            g.Play(300);
            return g;
        }

        [GameDataFact]
        public void AKillingBlowInThePalaceEndsInHisEscape()
        {
            Game g = Palace(false);
            Fighter skorn = g.Skorn;
            g.Strike(skorn.Hp + 500);
            Assert.True(skorn.Alive());
            g.Until("gt_PURSUE_SKORN_TO_WSOUL", 900);
            Assert.True(g.SceneSeen && g.BarsSeen && g.KneelSeen);
            Assert.InRange(g.VanishTicks, 60, 120);
            Assert.Null(g.Skorn);
            g.Play(300);
            Assert.False(g.W.Widescreen);
            Assert.False(g.W.Engine.Busy());
            Assert.False(g.Has("gt_P_WS1_FIGHT"));
            Assert.False(g.Has("gt_SKORN_FLEES_WS1"));
            g.S.RequestLevel("wsoul", null);
            g.S.EnterPendingLevel(GameFileSystem.FromEnvironment());
            g.Play(30);
            Assert.True(g.Skorn.Alive());
            Assert.Equal(g.Skorn.HpMax, g.Skorn.Hp);       // NF-044; 1000 without it
            Assert.False(g.Skorn.SuppressDamageNumbers);   // seen again
        }

        [GameDataFact]
        public void AKillingBlowWhileHeRunsEndsInHisEscape()
        {
            Game g = Palace(false);
            g.Strike(g.Skorn.Hp - 900);
            g.Until("gt_SKORN_FLEES_WS1", 120);
            g.Play(120);
            g.Strike(5000);
            g.Strike(5000);   // and nothing more hurts him while the scene waits
            Assert.True(g.Skorn.Alive());
            g.Until("gt_PURSUE_SKORN_TO_WSOUL", 900);
            Assert.True(g.SceneSeen);
        }

        [GameDataTheory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void AKillInTheDarkHexDoesNotStopTheStory(bool original, bool goesOn)
        {
            Game g = DarkHex(original);
            g.Strike(g.Skorn.Hp - 1500);
            g.Until("gt_P_V_SEEKERS", 600);
            g.Play(60);
            g.Strike(5000);
            g.Until("gt_PURSUE_SKORN_TO_UPPERWELL", 3600);
            Assert.Equal(goesOn, g.Has("gt_PURSUE_SKORN_TO_UPPERWELL"));
            Assert.Equal(goesOn, g.SceneSeen);
        }

        // One blow takes all his health before his allies have come: they still come, and he runs for the way out.
        [GameDataFact]
        public void OneBlowInTheDarkHexStillBringsHisAllies()
        {
            Game g = DarkHex(false);
            g.Strike(g.Skorn.Hp);
            g.Until("gt_P_V_SEEKERS", 600);
            Assert.True(g.Has("gt_P_V_SEEKERS"));
            g.Until("gt_PURSUE_SKORN_TO_UPPERWELL", 3600);
            Assert.True(g.Has("gt_PURSUE_SKORN_TO_UPPERWELL"));
            Assert.False(g.SceneSeen);
        }

        [GameDataFact]
        public void HeRunsFromThePalaceSooner()
        {
            int fixedTicks = 0, originalTicks = 0;
            foreach (bool original in new[] { false, true })
            {
                Game g = Palace(original);
                g.Strike(g.Skorn.Hp - 1200);
                g.Play(90);
                Assert.Equal(!original, g.Has("gt_SKORN_FLEES_WS1"));   // below 1250, not yet below 1000
                g.Strike(g.Skorn.Hp - 900);
                g.Until("gt_SKORN_FLEES_WS1", 120);
                int n = g.Until("gt_PURSUE_SKORN_TO_WSOUL", 3600);
                if (original) originalTicks = n; else fixedTicks = n + 90;
                Assert.False(g.SceneSeen);
            }
            output.WriteLine("fixed " + fixedTicks + ", original " + originalTicks);
            Assert.True(fixedTicks < originalTicks);
        }

        // Rebuild parity, no OB: the original's hit call does nothing to a go-to task (slot +0x34, ai 0x1000d220).
        [GameDataFact]
        public void HitsDoNotHoldUpAScriptedWalk()
        {
            int[] ticks = new int[2];
            for (int run = 0; run < 2; run++)
            {
                Game g = Palace(true);
                g.Strike(g.Skorn.Hp - 900);
                g.Until("gt_SKORN_FLEES_WS1", 120);
                g.Play(60);
                while (ticks[run] < 3600 && !g.Has("gt_PURSUE_SKORN_TO_WSOUL"))
                {
                    if (run == 1 && ticks[run] % 60 == 0) g.Strike(5);
                    g.Play(1);
                    ticks[run]++;
                }
            }
            output.WriteLine(ticks[0] + " unhurt, " + ticks[1] + " struck every second");
            Assert.InRange(ticks[1], 1, ticks[0] + 120);
        }

        [GameDataFact]
        public void OnlyTheTwoShippedScriptsArePatched()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string name in new[] { "wsoul1.s", "dhex2.s", "wsoul.s" })
            {
                byte[] data = fs.ReadAllBytes("data/script/" + name);
                Assert.False(OriginalBugFixes.SkornGetsAway(true, ScriptFile.Parse(data, name)));
                ScriptFile f = ScriptFile.Parse(data, name);
                Assert.Equal(name != "wsoul.s", OriginalBugFixes.SkornGetsAway(false, f));
                Assert.False(OriginalBugFixes.SkornGetsAway(false, f));   // not twice
            }
            Assert.Equal(1250, OriginalBugFixes.SkornFleeHealth(false, "hp_SKORN_WELL", 1000));
            Assert.Equal(1000, OriginalBugFixes.SkornFleeHealth(true, "hp_SKORN_WELL", 1000));
            Assert.Equal(2000, OriginalBugFixes.SkornFleeHealth(false, "hp_SKORN_HEX", 2000));
        }
    }
}
