// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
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
    // The rat siege of the Madrigal inn (market1.s): PubInvasion arms Will (AwardOb shortsword), PubInvasionPart2 sends
    // rats 1 and 2 and Will at each other (MeleeAttack), makes Will mortal (ChangeProfileToNotDestiny, SetHP 500) and
    // sets rat 3 on the hero; PubInvasionWillDeath adds f_WILL_DEAD once ISDEAD-WILL. After Bart's defeat, SETUP takes
    // Will away and, with OB-018, puts him back behind the bar unless he died (docs/original-bug-fixes.md OB-018).
    public class WillSiegeTests
    {
        readonly ITestOutputHelper output;

        public WillSiegeTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static readonly string[] SiegeFlags = { "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG", "mj_BARTS_ASSAULT" };
        static readonly string[] Rats = { "PB_RAT_1", "PB_RAT_2", "PB_RAT_3" };

        static PlaySession Enter(string level, bool originalWillGone, out ScriptWorld scripts, params string[] flags)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            s.OriginalWillGone = originalWillGone;
            foreach (string f in flags)
                s.World.Flags.Set(f, 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            return s;
        }

        static void Travel(PlaySession s, ScriptWorld scripts, string level)
        {
            GameFileSystem fs = (GameFileSystem)s.Files;
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
            PersonControlTests.Play(s, scripts, 2);
            PersonControlTests.Settle(s, scripts);
        }

        static void StandIn(PlaySession s, string area)
        {
            foreach (AreaRecord a in s.ScriptAreas())
            {
                if (!string.Equals(a.Name, area, StringComparison.OrdinalIgnoreCase))
                    continue;
                int[] r = a.Rects[0];
                s.Teleport((r[0] + r[2]) / 2, (r[1] + r[3]) / 2, 0);
                return;
            }
            Assert.Fail("no area " + area);
        }

        static float Dist(Fighter f, PointRecord p)
        {
            float dx = f.Mover.X - (p.X + p.W * 0.5f), dy = f.Mover.Y - (p.Y + p.H * 0.5f);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // Siege entry, then the hero at the inn door (PubInvasion) and in the cellar (PubInvasionPart2). The hero is
        // invulnerable so rat 3 cannot end the test; he never strikes.
        static Fighter StartCellarFight(PlaySession s, ScriptWorld scripts)
        {
            Assert.True(s.World.Flags.Has("gd_INN_PLACED_RATS"));
            StandIn(s, "INN_DOORWAY");
            PersonControlTests.Play(s, scripts, 5);
            PersonControlTests.Settle(s, scripts);
            Assert.True(s.World.Flags.Has("gd_PLAYED_PUB_INVASION_VIG"));
            s.Invulnerable = true;
            StandIn(s, "INN_CELLAR");
            for (int i = 0; i < 120 && !s.World.Flags.Has("gt_PUB_INV_2"); i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.True(s.World.Flags.Has("gt_PUB_INV_2"));
            Fighter will = s.Combat.Find("WILL");
            Assert.Equal(500, will.Hp);                                         // SetHP WILL 500
            Assert.Equal(0, s.Combat.FindProfile("mcitizen_will").Ints[2]);     // ChangeProfileToNotDestiny
            bool sword = false;
            foreach (Soulbringer.Items.Item it in will.Carried)
                sword |= it.Def.Name == "shortsword";
            Assert.True(sword, "PubInvasion's AwardOb WILL shortsword");
            return will;
        }

        // The fight goes on with the hero idle: rats 1 and 2 go for Will, Will for rat 1. Returns Will's HP losses.
        int Fight(PlaySession s, ScriptWorld scripts, Fighter will, int ticks, bool untilDead)
        {
            int hits = 0, hp = will.Hp;
            for (int i = 0; i < ticks && (!untilDead || will.Alive()); i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                if (will.Hp < hp)
                {
                    hits++;
                    Assert.NotNull(will.LastHitBy);
                    Assert.StartsWith("PB_RAT_", will.LastHitBy.Name);
                    output.WriteLine("tick " + i + ": Will " + hp + " -> " + will.Hp + " (" + will.LastHitBy.Name + ")");
                    hp = will.Hp;
                }
            }
            return hits;
        }

        static int WillSwings(PlaySession s)
        {
            int n = 0;
            foreach (string l in s.Combat.Log)
                if (l.StartsWith("WILL 52", StringComparison.Ordinal) && l.Contains("PB_RAT_"))
                    n++;
            return n;
        }

        // TalkToEmma after Bart's defeat (and before the gateway): ema407 when f_WILL_DEAD, else ema408.
        static List<string> TalkToEmma(PlaySession s, ScriptWorld scripts)
        {
            foreach (string f in new[] { "mj_BEEN_TO_HEX", "mj_DEFEAT_GARGOS_2", "mj_RECOVER_CROWN" })
                s.World.Flags.Set(f, 1);
            scripts.Engine.Messages.Post("iEMMA");
            return PersonControlTests.Play(s, scripts, 3000, 0, true);
        }

        [GameDataFact]
        public void WillFightsTheRatsTakesTheirBlowsAndSurvivesWhenTheHeroIsQuick()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", false, out scripts, SiegeFlags);
            Fighter will = StartCellarFight(s, scripts);
            int hits = Fight(s, scripts, will, 60 * 10, false);
            Assert.True(will.Alive());
            Assert.True(hits >= 2, "the rats' blows cost Will HP");
            Assert.True(will.Hp < 500);
            Assert.True(WillSwings(s) >= 1, "Will swings at the rats");
            Assert.NotNull(will.Weapon);
            Assert.Equal("club", will.Weapon.Def.Name);   // his macro M_CLUB (525..527) takes the club, as in the original
            // the hero ends the fight
            foreach (string r in Rats)
            {
                Fighter rat = s.Combat.Find(r);
                s.Combat.Damage(rat, rat.Hp, s.Combat.Hero);
            }
            PersonControlTests.Play(s, scripts, 120);
            Assert.True(will.Alive());
            Assert.False(s.World.Flags.Has("f_WILL_DEAD"));
        }

        // OB-018: Will survived the cellar, so after Bart's defeat the inn's SETUP puts him back behind the bar running
        // WillActions, as a character of destiny again; f_WILL_DEAD stays unset, so Emma has ema408 (and wsoul eplog4).
        [GameDataFact]
        public void OB018WillWhoSurvivedTheCellarIsBackBehindTheBar()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", false, out scripts, SiegeFlags);
            Fighter will = StartCellarFight(s, scripts);
            Fight(s, scripts, will, 60 * 5, false);
            foreach (string r in Rats)
            {
                Fighter rat = s.Combat.Find(r);
                s.Combat.Damage(rat, rat.Hp, s.Combat.Hero);
            }
            PersonControlTests.Play(s, scripts, 60);
            Assert.True(will.Alive());

            Travel(s, scripts, "market");
            s.World.Flags.Set("mj_DEFEAT_BART", 1);
            Travel(s, scripts, "market1");
            Assert.Contains("OB-018: market1 SETUP puts Will back behind the bar unless f_WILL_DEAD", scripts.Engine.Log);
            PersonControlTests.Play(s, scripts, 60 * 10);
            Fighter back = s.Combat.Find("WILL");
            Assert.NotNull(back);
            Assert.True(back.Alive());
            Assert.True(Dist(back, s.FindPoint("pWILL_BAR")) < 300, "Will behind the bar");
            Assert.IsType<SequenceControl>(back.Actor.Control);   // WillActions: SequenceRandomlySelects
            Assert.False(back.Hostile);
            Assert.Equal(1, s.Combat.FindProfile("mcitizen_will").Ints[2]);   // ChangeProfileToDestiny
            Assert.False(s.World.Flags.Has("f_WILL_DEAD"));
            Assert.True(s.Combat.Find("EMMA").Alive());   // EmmaActions (she works between pEM_WORK1..4)
            foreach (string r in Rats)
                Assert.Null(s.Combat.Find(r));   // KillC

            List<string> said = TalkToEmma(s, scripts);
            output.WriteLine("Emma: " + string.Join(" ", said));
            Assert.Contains("ema408", said);
            Assert.DoesNotContain("ema407", said);
            Assert.False(s.World.Flags.Has("f_WILL_DEAD"));
        }

        // Killed in the cellar: he falls (fall clip), stays as a body with his club and shortsword dropped beside him,
        // PubInvasionWillDeath sets f_WILL_DEAD, and after Bart's defeat he is not placed at the bar; Emma has ema407.
        [GameDataFact]
        public void WillKilledInTheCellarFallsAndStaysDead()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", false, out scripts, SiegeFlags);
            Fighter will = StartCellarFight(s, scripts);
            int hits = Fight(s, scripts, will, 60 * 120, true);
            Assert.False(will.Alive(), "two rats kill Will within two minutes");
            Assert.True(hits >= 5);
            Assert.True(WillSwings(s) >= 1, "Will fought back");
            Assert.True(will.Dead);
            Assert.NotNull(will.Anim.Action);
            Assert.Contains("fall", will.Anim.Action.Name);
            Assert.Same(will, s.Combat.Find("WILL"));   // the body stays on the level
            Assert.Contains("WILL dies (fall", string.Join("\n", s.Combat.Log));
            int dropped = 0;
            foreach (Soulbringer.Items.Item it in s.World.MapItems)
                if ((it.Def.Name == "club" || it.Def.Name == "shortsword") && it.Level == "market1"
                    && Math.Abs(it.X - will.Mover.X) < 50 && Math.Abs(it.Y - will.Mover.Y) < 50)
                    dropped++;
            Assert.Equal(2, dropped);
            PersonControlTests.Play(s, scripts, 2);
            Assert.True(s.World.Flags.Has("f_WILL_DEAD"));
            Assert.Contains("vig: PubInvasionWillDeath (market1.s)", scripts.Engine.Log);

            Travel(s, scripts, "market");
            s.World.Flags.Set("mj_DEFEAT_BART", 1);
            Travel(s, scripts, "market1");
            PersonControlTests.Play(s, scripts, 60 * 5);
            Fighter gone = s.Combat.Find("WILL");
            Assert.True(gone == null || !gone.Alive(), "no living Will after the siege");
            Assert.True(s.World.Flags.Has("f_WILL_DEAD"));
            List<string> said = TalkToEmma(s, scripts);
            output.WriteLine("Emma: " + string.Join(" ", said));
            Assert.Contains("ema407", said);
        }

        // OB-018 off: the original. Will survived, but SETUP removes him for good and PubInvasionWillDeath, seeing him
        // missing (ISDEAD- of a person not on the level), sets f_WILL_DEAD.
        [GameDataFact]
        public void OB018OffWillIsGoneAfterTheSiegeEvenIfHeSurvived()
        {
            ScriptWorld scripts;
            PlaySession s = Enter("market1", true, out scripts, SiegeFlags);
            Fighter will = StartCellarFight(s, scripts);
            foreach (string r in Rats)
            {
                Fighter rat = s.Combat.Find(r);
                s.Combat.Damage(rat, rat.Hp, s.Combat.Hero);
            }
            PersonControlTests.Play(s, scripts, 60);
            Assert.True(will.Alive());
            Assert.False(s.World.Flags.Has("f_WILL_DEAD"));

            Travel(s, scripts, "market");
            s.World.Flags.Set("mj_DEFEAT_BART", 1);
            Travel(s, scripts, "market1");
            Assert.DoesNotContain("OB-018: market1 SETUP puts Will back behind the bar unless f_WILL_DEAD", scripts.Engine.Log);
            PersonControlTests.Play(s, scripts, 10);
            Assert.Null(s.Combat.Find("WILL"));
            Assert.True(s.World.Flags.Has("f_WILL_DEAD"));
            List<string> said = TalkToEmma(s, scripts);
            Assert.Contains("ema407", said);
        }

        // No inn visit during the siege: gd_INN_PLACED_RATS was never set, so SETUP never moved or removed Will; he is
        // behind the bar after Bart's defeat with or without OB-018, and f_WILL_DEAD stays unset.
        [GameDataFact]
        public void WithoutAnInnVisitDuringTheSiegeWillNeverLeavesTheBar()
        {
            foreach (bool original in new[] { false, true })
            {
                ScriptWorld scripts;
                PlaySession s = Enter("market1", original, out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG", "mj_BARTS_ASSAULT",
                    "mj_DEFEAT_BART");
                PersonControlTests.Settle(s, scripts);
                PersonControlTests.Play(s, scripts, 60 * 5);
                Assert.False(s.World.Flags.Has("gd_INN_PLACED_RATS"));
                Fighter will = s.Combat.Find("WILL");
                Assert.NotNull(will);
                Assert.True(will.Alive());
                Assert.True(Dist(will, s.FindPoint("pWILL_BAR")) < 300);
                Assert.Null(s.Combat.Find("PB_RAT_1"));
                Assert.False(s.World.Flags.Has("f_WILL_DEAD"));
            }
        }

        // The patch itself: only market1.s's shipped SETUP block gets the five lines live, at their own line numbers.
        [GameDataFact]
        public void OB018MakesExactlyTheCommentedBlockLive()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            byte[] data = fs.ReadAllBytes("data/script/market1.s");
            ScriptFile shipped = ScriptFile.Parse(data, "market1.s");
            Assert.False(OriginalBugFixes.WillBackBehindTheBar(true, shipped));          // switch off
            Assert.False(OriginalBugFixes.WillBackBehindTheBar(false, ScriptFile.Parse(data, "market.s")));
            ScriptFile f = ScriptFile.Parse(data, "market1.s");
            Assert.True(OriginalBugFixes.WillBackBehindTheBar(false, f));
            ScriptBlock setup = f.Blocks[0];
            Assert.Equal(ScriptBlockKind.Setup, setup.Kind);
            Assert.Equal(shipped.Blocks[0].Lines.Count, setup.Lines.Count);
            int changed = 0;
            for (int i = 0; i < setup.Lines.Count; i++)
            {
                ScriptLine a = shipped.Blocks[0].Lines[i], b = setup.Lines[i];
                Assert.Equal(a.Number, b.Number);
                if (a.ToString() == b.ToString())
                    continue;
                Assert.Equal(OriginalBugFixes.WillBarLive[changed], b.Words);
                Assert.Equal(89 + changed, b.Number);
                changed++;
            }
            Assert.Equal(5, changed);
            Assert.False(OriginalBugFixes.WillBackBehindTheBar(false, f));   // already live: not patched twice
            // a changed block (e.g. a mod) is left alone
            string text = System.Text.Encoding.Latin1.GetString(data).Replace("RunS EmmaActions\r\n\r\n\t\t\t\t\t//IF", "RunS EmmaActions\r\n\r\n\t\t\t\t\t//IFX");
            Assert.False(OriginalBugFixes.WillBackBehindTheBar(false, ScriptFile.Parse(text, "market1.s")));
        }

        // wsoul's epilogue, Will and Emma: eplog4 while f_WILL_DEAD is unset (the OB-018 survivor), eplog3 once it is set.
        [GameDataFact]
        public void TheEpilogueFollowsWillsFate()
        {
            foreach (bool dead in new[] { false, true })
            {
                GameFileSystem fs = GameFileSystem.FromEnvironment();
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "wsoul"), LevelObjects.Load(fs, "wsoul", null));
                if (dead)
                    s.World.Flags.Set("f_WILL_DEAD", 1);
                ScriptWorld w = new ScriptWorld(s);
                w.Dialogue = new DialogueSystem();
                w.EnterLevel();
                w.Engine.RunBlock(w.Engine.FindVig("epi"));
                string text = null;
                for (int i = 0; i < 60 * 60 * 5 && w.Engine.Busy() && text == null; i++)
                {
                    s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                    Epilogue e = w.Epilogue;
                    if (e.ShowLeft && e.LeftPortrait == "willfars" && w.Dialogue.SubtitleShown)
                        text = w.Dialogue.SubtitlePage;
                }
                Assert.NotNull(text);
                string want = s.PanelString(dead ? "eplog3" : "eplog4"), other = s.PanelString(dead ? "eplog4" : "eplog3");
                Assert.NotEqual(want, other);
                output.WriteLine((dead ? "dead: " : "alive: ") + text);
                Assert.StartsWith(text.Trim().Substring(0, Math.Min(20, text.Trim().Length)), want.Trim());
            }
        }
    }
}
