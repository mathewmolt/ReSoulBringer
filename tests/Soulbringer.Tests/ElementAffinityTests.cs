// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // The five affinities of a cinfo.dat row are earth, air, fire, water, spirit. Read in another order, Gargos
    // (water 0, fire 1) took 4 instead of 112..150 hp from the freeze floor of Horath's barrow, which is how he is
    // meant to be beaten.
    public class ElementAffinityTests
    {
        static CharacterProfile Profile(string name)
        {
            List<CharacterProfile> all = CharacterInfoFile.Read(GameFileSystem.FromEnvironment().ReadAllText("data/cinfo.dat"));
            return all.Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        static int Hit(string profile, int element)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("eriv", out scripts);
            CharacterProfile p = Profile(profile);
            p.Numbers[2] = p.Numbers[3] = 500;
            Fighter f = s.Combat.Spawn("AFFINITY", p, s.Hero.X + 450, s.Hero.Y, 0);
            f.HpMax = 1000;
            f.Hp = 500;
            s.Combat.ScriptElementDamage(f, element, 50, false);
            return 500 - (int)f.Hp;
        }

        [GameDataTheory]
        [InlineData("Gdemon_Warlock_Earth", SpellRules.Earth)]
        [InlineData("Gdemon_Warlock_Air", SpellRules.Air)]
        [InlineData("Gdemon_Warlock_Fire", SpellRules.Fire)]
        [InlineData("Gdemon_Warlock_Water", SpellRules.Water)]
        [InlineData("Gdemon_Warlock_Spirit", SpellRules.Spirit)]
        public void AWarlockAbsorbsOnlyItsOwnElement(string profile, int own)
        {
            for (int element = 0; element < 5; element++)
            {
                if (element == own)
                    Assert.True(Hit(profile, element) < 0);
                else
                    Assert.True(Hit(profile, element) > 0);
            }
        }

        [GameDataFact]
        public void TheFreezeFloorHurtsGargosAndTheBurnFloorDoesNot()
        {
            Assert.InRange(Hit("Erev_Gargos1", SpellRules.Water), 112, 150);
            Assert.True(Hit("Erev_Gargos1", SpellRules.Fire) < 0);
        }
    }
}
