// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Lord Crux's Manor (manorint.s): Laen Chant fights beside the hero in ConfrontCrux (MeleeAttack LAEN) and talks
    // to him in CruxDead (EngageAndFace LAEN P, "We have done a good thing here, blood of Andrus.").
    // Playtest 2026-12-17: Chant killed the hero during CruxDead instead.
    public class CruxManorTests
    {
        readonly ITestOutputHelper output;

        public CruxManorTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // The hero's blade touched Chant: after Chant's own foe was dead but with others still fighting (he takes his
        // striker as the next foe), or with a swing that lands while he already walks up to talk.
        [GameDataTheory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ChantTalksAfterCruxDiesThoughTheHeroStruckHim(bool struckInFight, bool struckOnWalk)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("manorint", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.World.Flags.Set("gt_HEAR_CRUX_BART", 1);
            scripts.Engine.Messages.Post("od_dMEETING");
            for (int i = 0; i < 6000 && !s.World.Flags.Has("gt_FIGHTING_CRUX"); i++)
            {
                if (scripts.Engine.Busy())
                    scripts.Skip();
                PersonControlTests.Play(s, scripts, 1);
            }
            Assert.True(s.World.Flags.Has("gt_FIGHTING_CRUX"), "ConfrontCrux ran");
            CombatSystem c = s.Combat;
            Fighter laen = c.Find("LAEN");
            Assert.NotNull(laen);
            Assert.True(laen.Good);
            laen.Hp = laen.HpMax = 5000;
            c.Hero.Hp = c.Hero.HpMax = 5000;
            PersonControlTests.Play(s, scripts, 30);
            Assert.True(laen.FightsPeople, "Chant fights");
            for (int i = 0; i < 600 && laen.MeleeFoe == null; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.NotNull(laen.MeleeFoe);   // his foe is locked
            c.Hero.Hp = c.Hero.HpMax;        // (the fight so far does not matter)
            Assert.True(c.Hero.Alive());

            if (struckInFight)
            {
                c.Damage(laen.MeleeFoe, 100000, c.Hero);
                PersonControlTests.Play(s, scripts, 5);
                Assert.True(laen.MeleeFoeDown);
                c.Damage(laen, 1, c.Hero);
                PersonControlTests.Play(s, scripts, 5);
                Assert.Same(c.Hero, laen.MeleeFoe);
                c.Hero.Hp = c.Hero.HpMax;
            }
            foreach (string name in new[] { "LORDCRUX", "MANOR_ASS_1", "MANOR_ASS_2", "MANOR_ASS_3" })
                c.Damage(c.Find(name), 100000, c.Hero);
            for (int i = 0; i < 300 && !s.World.Flags.Has("f_CRUX_DEAD"); i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.True(s.World.Flags.Has("f_CRUX_DEAD"), "CruxDead started");
            PersonControlTests.Play(s, scripts, 5);
            if (struckOnWalk)
            {
                Assert.Equal(ScriptTask.Move, laen.Actor.Task);
                c.Damage(laen, 1, c.Hero);
            }

            int hp = c.Hero.Hp;
            List<string> said = PersonControlTests.Play(s, scripts, 60 * 25);
            output.WriteLine("said " + string.Join(" ", said) + "; hero " + c.Hero.Hp + " of " + hp + "; Chant " + laen.Ai);
            Assert.Contains("dacm16", said);
            Assert.False(laen.Hostile);
            Assert.DoesNotContain(c.Log, l => l.StartsWith("LAEN ", System.StringComparison.Ordinal) && l.Contains(" hits P"));
            Assert.NotSame(c.Hero, laen.Target);
        }

        // SETUP ends with `QLRemove ql022`. A load runs no SETUP, as in the original (save_read_game_file 0x598190): it
        // announces nothing and leaves the quest as the save has it; entering by travel runs it.
        [GameDataTheory]
        [InlineData(true, 0, false)]
        [InlineData(true, 1, false)]
        [InlineData(false, 0, true)]
        public void LoadingDoesNotAnnounceAFinishedQuestAgain(bool load, int active, bool announced)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("manorint", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.World.Quests.Add("ql022", "qlt022", "qlb022");
            s.World.Quests.Find("ql022").Active = active;
            s.World.Flags.Set("gd_RUN_STARTUP", 1);   // a game that has started (eriv's SETUP), not a new one
            if (load)
                s.LoadWorld(s.World);
            s.Messages.Entries.Clear();
            s.EnterLevel(s.Level, s.Objects, null);
            string done = s.PanelString("pan222") ?? "A quest has been completed.";
            Assert.Equal(announced, s.Messages.Entries.Exists(e => e.Text == done));
            Assert.Equal(load ? active : 0, s.World.Quests.Find("ql022").Active);
        }
    }
}
