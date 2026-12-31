// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Play;
using Xunit;

namespace Soulbringer.Tests
{
    // The weapons' own specials, actions.dat 400..411 (docs/mechanics/hud-actions.md A3; handlers 0x40a8f0..0x40aa50).
    public class WeaponSpecialTests
    {
        // The special's weapon comes into the hand and is drawn before its clip.
        static void StartsAfterTheDraw(PlaySession s, ActionDef action)
        {
            Assert.Null(s.Combat.Hero.Casting);
            for (int i = 0; i < 60 * 20 && s.Combat.Hero.Casting == null; i++)
                ComboCastTests.Tick(s);
            Assert.NotNull(s.Combat.Hero.Casting);
            Assert.Equal(action.Item, s.Combat.Hero.Weapon.Def.Name);
            Assert.True(s.Combat.Hero.Drawn);
            Assert.Equal("norm", s.HeroAnim.Stance);
        }

        // The hero with the special's weapon, its clip run up to the release.
        static PlaySession Released(int special, out Fighter brig)
        {
            PlaySession s = ComboCastTests.Session(out brig);
            ActionDef action = ComboCastTests.Action(s, special);
            s.World.Mana = 0;
            s.World.Player.Give(Item.Create(s.Items.Find(action.Item), "", 1));
            Assert.Equal(HudActionKind.Spell, HudItems.KindOf(action));
            Assert.True(s.Combat.HeroUseSpell(action));
            StartsAfterTheDraw(s, action);
            for (int i = 0; i < 60 * 40 && s.Combat.Hero.Casting != null && !s.Combat.Hero.Casting.Released; i++)
                ComboCastTests.Tick(s);
            Assert.NotNull(s.Combat.Hero.Casting);
            Assert.True(s.Combat.Hero.Casting.Released);
            return s;
        }

        [GameDataTheory]
        [InlineData(402, 0x11e)]
        [InlineData(404, 0x13e)]
        [InlineData(409, 0x121)]
        public void AMissileSpecialSendsItsSpellsMissile(int special, int spell)
        {
            Fighter brig;
            PlaySession s = Released(special, out brig);
            Assert.Equal(spell, Assert.Single(s.Combat.MagicProjectiles).ActionId);
        }

        [GameDataTheory]
        [InlineData(403)]
        [InlineData(405)]
        public void AHolySwordStartsPurify(int special)
        {
            Fighter brig;
            PlaySession s = Released(special, out brig);
            Assert.Same(brig, Assert.Single(s.Combat.ScrollBanishEmitters).Target);
        }

        [GameDataFact]
        public void TheLoreStaffHealsItsBearer()
        {
            Fighter brig;
            PlaySession s = Released(408, out brig);
            Assert.Equal(125, s.World.Hp);
        }

        // One row takes its effect from one spell (the Passage scroll) and its sounds from another.
        [GameDataFact]
        public void TheSeekersOfTheStaffSoundLikeFrost()
        {
            Fighter brig;
            PlaySession s = ComboCastTests.Session(out brig);
            ActionDef cast = ItemSpecials.AsSpell(ComboCastTests.Action(s, 407));
            Assert.Equal(0x101, cast.Id);
            Assert.Equal(0x13f, ItemSpecials.SoundId(cast));
            Assert.Equal(0x133, ItemSpecials.SoundId(ItemSpecials.AsSpell(ComboCastTests.Action(s, 406))));
        }

        // After its blow the ball has only the rest of its time to come back: from close by it is caught, from fighting
        // distance (407) the time runs out first.
        [GameDataTheory]
        [InlineData("ebladechain", 410, 100, 200, true)]
        [InlineData("bladechain", 411, 50, 200, true)]
        [InlineData("bladechain", 411, 50, 407, false)]
        public void ABladeChainsBallStrikesOnceAndComesBack(string weapon, int special, int damage, int distance, bool caught)
        {
            Fighter brig;
            PlaySession s = Released(special, out brig);
            Assert.Equal(weapon, ComboCastTests.Action(s, special).Item);
            ThrownChain chain = Assert.Single(s.Combat.ThrownChains);
            Assert.Equal(damage, chain.Damage);
            brig.Mover.Y = s.Hero.Y + distance;
            float farthest = 0;
            int ticks = 0;
            for (; ticks < 60 * 6 && s.Combat.ThrownChains.Count > 0; ticks++)
            {
                ComboCastTests.Tick(s);
                farthest = Math.Max(farthest, chain.Ball.Y - s.Hero.Y);
            }
            Assert.Empty(s.Combat.ThrownChains);
            Assert.True(chain.Returning);
            Assert.InRange(farthest, distance - 60, distance + 60);
            Assert.Equal(caught, ticks < 188);
            float lost = brig.HpMax - brig.Hp;
            Assert.InRange(lost, damage / 4, damage * 2);
            Assert.DoesNotContain(chain.Head, s.Combat.Particles.Particles);
        }

        // As in the original (seen there on 2026-12-30): the ball swings once around the hand while the clip begins, then
        // the throw. No other special has a swing effect.
        [GameDataTheory]
        [InlineData("bladechain", 411, 1)]
        [InlineData("ebladechain", 410, 1)]
        [InlineData("katana", 402, 0)]
        [InlineData("firesword", 400, 0)]
        public void OnlyABladeChainSwingsFirst(string weapon, int special, int balls)
        {
            Fighter brig;
            PlaySession s = ComboCastTests.Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find(weapon), "", 1));
            Assert.True(s.Combat.HeroUseSpell(ComboCastTests.Action(s, special)));
            StartsAfterTheDraw(s, ComboCastTests.Action(s, special));
            Assert.Equal(balls, s.Combat.Particles.BladeChains.Count);
            for (int i = 0; i < 60 * 40 && s.Combat.Hero.Casting != null; i++)
                ComboCastTests.Tick(s);
            Assert.Empty(s.Combat.Particles.BladeChains);
            ComboCastTests.Tick(s);
            Assert.Empty(s.Combat.Trails);
        }

        // With nobody in its way it turns when its time is up: 70 units of 30 ms, 2.1 seconds of real time (game time runs
        // 1.5 times as fast).
        [GameDataFact]
        public void ABallThatMeetsNobodyTurnsBack()
        {
            Fighter brig;
            PlaySession s = Released(411, out brig);
            ThrownChain chain = s.Combat.ThrownChains[0];
            brig.Mover.X += 3000;
            int ticks = 0;
            for (; ticks < 60 * 6 && !chain.Returning; ticks++)
                ComboCastTests.Tick(s);
            Assert.InRange(ticks, 188, 191);
            for (; ticks < 60 * 12 && s.Combat.ThrownChains.Count > 0; ticks++)
                ComboCastTests.Tick(s);
            Assert.Empty(s.Combat.ThrownChains);
            Assert.Equal(brig.HpMax, brig.Hp);
        }

        // Another order while the weapon is being drawn replaces the special.
        [GameDataFact]
        public void WalkingAwayDropsAWaitingSpecial()
        {
            Fighter brig;
            PlaySession s = ComboCastTests.Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("katana"), "", 1));
            Assert.True(s.Combat.HeroUseSpell(ComboCastTests.Action(s, 402)));
            ComboCastTests.Tick(s);
            s.Combat.HeroMoveInterrupt();
            for (int i = 0; i < 60 * 12; i++)
            {
                ComboCastTests.Tick(s);
                Assert.Null(s.Combat.Hero.Casting);
            }
        }

        [GameDataFact]
        public void ABladeChainsSpecialRunsInACombo()
        {
            Fighter brig;
            PlaySession s = ComboCastTests.Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("bladechain"), "", 1));
            ComboCastTests.Rows(s, 411);
            Assert.True(s.Combat.HeroRunCombo(3));
            for (int i = 0; i < 60 * 20 && s.Combat.ThrownChains.Count == 0; i++)
                ComboCastTests.Tick(s);
            Assert.Single(s.Combat.ThrownChains);
            Assert.Equal("bladechain", s.Combat.Hero.Weapon.Def.Name);
        }
    }
}
