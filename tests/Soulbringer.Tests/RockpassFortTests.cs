// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The pass on the road to Ravenscar (rockpass.s), stage 1 (mj_HEX_COMPASS): HR_Brig_04_Nasty. The brigand
    // HR_BRIG_04 threatens the townswoman HR_FARMER_5, `MeleeAttack HR_BRIG_04`, `SetHP HR_FARMER_5 1`, then
    // `WHILE !ISDEAD-HR_FARMER_5 ... Wait 250`, then LookAtTurn / Capture cM_COME_HERE (UUComplete each) and
    // AttackDemo2 on the hero. The cutscene locked (playtest after save "faith 23:20"): SetHP / NormalDamageNA were
    // unbound and the brigand's attack only ever went for the hero, so the farmer never died and the WHILE spun for
    // ever. After that, the brigand kept fighting under LookAtTurn / Capture (each UUComplete ran to its 30 s timeout).
    public class RockpassFortTests
    {
        readonly ITestOutputHelper output;

        public RockpassFortTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [GameDataFact]
        public void BrigandStabsFarmerSceneCompletesAndHeroMoves()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("rockpass", out scripts, "mj_HEX_COMPASS");
            PersonControlTests.Settle(s, scripts);
            Fighter brig = s.Combat.Find("HR_BRIG_04");
            Fighter farmer = s.Combat.Find("HR_FARMER_5");
            Assert.NotNull(brig);
            Assert.NotNull(farmer);
            s.Teleport(brig.Mover.X + 600, brig.Mover.Y, 0);
            bool started = false;
            int done = -1;
            for (int i = 0; i < 60 * 60 && done < 0; i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                ScriptBlock b = scripts.Engine.RunningBlock();
                if (b != null && b.Name == "HR_Brig_04_Nasty")
                    started = true;
                else if (started)
                    done = i;
            }
            ScriptWait w = scripts.Engine.CurrentWait();
            output.WriteLine("done at tick " + done + ", wait " + (w == null ? "-" : w.Describe()));
            Assert.True(started, "HR_Brig_04_Nasty started");
            Assert.True(done >= 0, "HR_Brig_04_Nasty ended");
            // no UUComplete ran to its 30 s timeout: the whole scene is well under 20 s
            Assert.True(done < 60 * 20, "scene took " + done + " ticks");
            Assert.True(farmer.Dead, "the brigand killed the townswoman");
            Assert.Equal(FighterAi.Attack, brig.Ai);   // AttackDemo2 on the hero at the end
            s.Invulnerable = true;
            AfterCutsceneControlTests.AssertKeysWalk(s, scripts, "after HR_Brig_04_Nasty");
        }
    }
}
