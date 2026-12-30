// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The original's hit call (renderer vtbl+0xa4 = ai 0x10006e50) plays no clip and does not stop the hero:
    // repeated trap ticks and spell barrages must never lock the hero in a hurt reaction.
    public class HitReactionTests
    {
        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        [GameDataFact]
        public void RepeatedTrapDamageDoesNotLockTheHero()
        {
            PlaySession s = StartEriv();
            Fighter hero = s.Combat.Hero;
            hero.Hp = hero.HpMax = s.World.HpMax = s.World.Hp = 5000;
            for (int i = 0; i < 30; i++)
            {
                s.Combat.ScriptElementDamage(hero, SpellRules.Fire, 5, true);   // a trap ticking every frame
                Assert.False(hero.Reacting);
                Assert.False(hero.Busy());
            }
            Assert.True(hero.Hp < 5000);
        }

        [GameDataFact]
        public void SpellBarrageDoesNotLockTheHero()
        {
            PlaySession s = StartEriv();
            Fighter hero = s.Combat.Hero;
            hero.Hp = hero.HpMax = s.World.HpMax = s.World.Hp = 5000;
            Fighter mage = s.Combat.Spawn("BARRAGE", s.Combat.FindProfile("Mbrigand_Wuss"), hero.Mover.X + 1000, hero.Mover.Y, 0);
            for (int i = 0; i < 30; i++)
            {
                s.Combat.Damage(hero, 10, mage);   // one barrage missile per hit
                Assert.False(hero.Reacting);
                Assert.False(hero.Busy());
            }
            Assert.Equal(5000 - 300, hero.Hp);
        }

        [GameDataFact]
        public void FurtherHitsDoNotRestartAnNpcReaction()
        {
            PlaySession s = StartEriv();
            Fighter f = s.Combat.Spawn("REACT", s.Combat.FindProfile("Mbrigand_Wuss"), s.Combat.Hero.Mover.X + 1000, s.Combat.Hero.Mover.Y, 0);
            f.Hp = f.HpMax = 5000;
            s.Combat.Damage(f, 1, null);
            Assert.True(f.Reacting);
            f.Anim.Player.Time = 7.5f;   // part-way through the reaction
            s.Combat.Damage(f, 1, null);
            Assert.True(f.Reacting);
            Assert.Equal(7.5f, f.Anim.Player.Time);
        }
    }
}
