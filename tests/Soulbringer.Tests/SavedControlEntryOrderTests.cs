// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // On a level the hero travels into after a load, the save's controller for a person (s_rebuild.sav,
    // Fighter.SavedControl) does not override an order the level's entry blocks give that person. The original restores
    // the level's persons, their ai controllers included, before it runs the entry blocks (level_finish_load_and_init
    // 0x58f810: obj_restore_saved_person 0x545d88, then script_load_map_script_and_enter 0x596d04). A save made away
    // from nforest before the Hex has ANDRUS on his AndrusActions chores; back in nforest, SETUP's `MeleeAttack ANDRUS`
    // was replaced by the chores, and with walks no longer cut at 20 s he walked off to pAN_WORK1 while Tamaran fought
    // him, so the death of Andrus played far from the seeker and AttackDemo2 NF_HEX_SEEKER never reached the hero.
    public class SavedControlEntryOrderTests
    {
        readonly ITestOutputHelper output;

        public SavedControlEntryOrderTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [GameDataFact]
        public void SetupOrderWinsOverALoadedSavesController()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("nforest", out scripts, "f_PLAYED_INTRO_PUB_VIG");
            PersonControlTests.Settle(s, scripts);
            Fighter andrus = s.Combat.Find("ANDRUS");
            Assert.NotNull(andrus);
            scripts.Engine.RunBlock(scripts.Engine.FindVig("AndrusActions"));
            PersonControlTests.Play(s, scripts, 2);
            Assert.True(andrus.Actor != null && andrus.Actor.Control is SwitchControl, "AndrusActions gives Andrus his chores");
            // As a loaded save leaves a person of a level not yet entered (PlaySession.RestoreFighter): its
            // controller kept for replay when that level is entered.
            andrus.SavedControl = andrus.Actor.SaveControl();
            andrus.FromSave = true;
            Assert.NotNull(andrus.SavedControl);

            // To the Hex and back: nforest's SETUP places Andrus dying and sets him on Tamaran.
            s.RequestLevel("eriv", null);
            s.EnterPendingLevel((Soulbringer.Formats.IO.GameFileSystem)s.Files);
            PersonControlTests.Settle(s, scripts);   // eriv's entry vignettes
            s.World.Flags.Set("mj_BEEN_TO_HEX", 1);
            s.RequestLevel("nforest", null);
            s.EnterPendingLevel((Soulbringer.Formats.IO.GameFileSystem)s.Files);
            PersonControlTests.Play(s, scripts, 2);

            andrus = s.Combat.Find("ANDRUS");
            Assert.NotNull(andrus);
            Assert.Null(andrus.SavedControl);
            output.WriteLine("ANDRUS: " + andrus.Actor.Control.Describe());
            Assert.True(andrus.Actor.Control is AttackControl, "SETUP's MeleeAttack ANDRUS, not the saved chores");
        }
    }
}
