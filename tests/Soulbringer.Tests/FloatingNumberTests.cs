// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class FloatingNumberTests
    {
        static readonly Vec3 Eye = new Vec3(0, 1000, 200);
        static readonly Vec3 Target = new Vec3(0, 0, 200);
        static readonly Vec3 Hit = new Vec3(0, 0, 200);

        [Theory]
        [InlineData(-37, "-37", "numr")]
        [InlineData(0, "0", "numg")]
        [InlineData(25, "25", "numg")]
        public void SignedValuesChooseOriginalFontWithoutSpecialCriticalOrMissText(int delta, string text, string font)
        {
            FloatingNumbers numbers = new FloatingNumbers();
            Assert.True(numbers.Spawn(Hit, delta, Eye, Target, 11, false));
            Assert.Equal(text, numbers.Active[0].Text());
            Assert.Equal(font, numbers.Active[0].FontName());
        }

        [Fact]
        public void SpawnTestsRangeNearAndSuppressionButAllowsOffscreenPoints()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            Assert.False(numbers.Spawn(Hit, -5, Eye, Target, 11, true));
            Assert.False(numbers.Spawn(new Vec3(0, 991, 200), -5, Eye, Target, 11, false));
            Assert.True(numbers.Spawn(new Vec3(0, 990, 200), -5, Eye, Target, 11, false));
            Assert.False(numbers.Spawn(new Vec3(5633, 0, 200), -5, Eye, Target, 11, false));
            Assert.True(numbers.Spawn(new Vec3(5632, 0, 200), -5, Eye, Target, 11, false));
            Assert.False(numbers.Spawn(new Vec3(513, 0, 200), -5, Eye, Target, 1, false));
        }

        [Fact]
        public void SixteenIndependentHitsOverlapAndDropOverflowThenReuseFirstFreeSlot()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            for (int i = 0; i < 16; i++)
            {
                Assert.True(numbers.Spawn(Hit, -i, Eye, Target, 11, false));
                Assert.Equal(i, numbers.Active[i].Slot);
                Assert.Equal(Hit, numbers.Active[i].Position);
            }
            Assert.False(numbers.Spawn(Hit, -999, Eye, Target, 11, false));
            numbers.Update(0, Eye, Target); // consume birth flags
            numbers.Active[3].Life = -1;
            numbers.Update(0, Eye, Target);
            Assert.True(numbers.Spawn(Hit, 7, Eye, Target, 11, false));
            Assert.Equal(3, numbers.Active[15].Slot);
            Assert.Equal(7, numbers.Active[15].Value);
        }

        [Fact]
        public void BirthSkipExplicitEulerRiseNoDriftAndStrictLifetime()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            numbers.Spawn(Hit, -50, Eye, Target, 11, false);
            FloatingNumber number = numbers.Active[0];
            numbers.Update(0.03f, Eye, Target);
            Assert.Equal(33, number.Life);
            Assert.Equal(Hit, number.Position);
            numbers.Update(0.03f, Eye, Target);
            Assert.Equal(200, number.Position.Z);
            Assert.Equal(1, number.RiseVelocity, 5);
            numbers.Update(0.06f, Eye, Target);
            Assert.Equal(202, number.Position.Z, 4);
            Assert.Equal(3, number.RiseVelocity, 5);
            Assert.Equal(30, number.Life, 4);
            Assert.Equal(Hit.X, number.Position.X);
            Assert.Equal(Hit.Y, number.Position.Y);
            number.Life = 0;
            numbers.Update(0, Eye, Target);
            Assert.Single(numbers.Active);
            numbers.Update(0.001f, Eye, Target);
            Assert.Empty(numbers.Active);
        }

        [Fact]
        public void CameraReprojectionDoesNotFollowVictimAndNearCrossingReleasesSlot()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            numbers.Spawn(Hit, -1, Eye, Target, 11, false);
            numbers.Update(0, Eye, Target);
            // Range is checked only at birth; moving the camera far sideways does not kill a label.
            numbers.Update(0, new Vec3(20000, 1000, 200), new Vec3(20000, 0, 200));
            Assert.Equal(Hit, numbers.Active[0].Position);
            numbers.Update(0, new Vec3(0, -1000, 200), new Vec3(0, -2000, 200));
            Assert.Empty(numbers.Active);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void SharedDamagePathShowsZeroInBothHeroDirectionsAndNpcVersusNpc(bool attackerHero, bool targetHero)
        {
            PlaySession play = new PlaySession();
            play.Camera.Eye = Eye;
            play.Camera.Target = Target;
            CombatSystem combat = new CombatSystem { Play = play };
            Fighter attacker = new Fighter { IsHero = attackerHero };
            Fighter target = new Fighter { IsHero = targetHero, Mover = new PlayerMover() };
            combat.Damage(target, 0, attacker);
            Assert.Equal(0, Assert.Single(combat.Numbers.Active).Value);
            Assert.Equal(Hit, combat.Numbers.Active[0].Position);
            play.Invulnerable = true;
            combat.Numbers.Active.Clear();
            combat.Damage(target, 0, attacker);
            Assert.Single(combat.Numbers.Active); // cheat is separate from the original object's flag 2
            target.SuppressDamageNumbers = true;
            combat.Numbers.Active.Clear();
            combat.Damage(target, 0, attacker);
            Assert.Empty(combat.Numbers.Active);
            target.SuppressDamageNumbers = false;
            target.Dead = true;
            combat.Numbers.Active.Clear();
            combat.Damage(target, 0, attacker);
            Assert.Empty(combat.Numbers.Active);
        }

        [Fact]
        public void RebuildInvulnerabilityStillShowsCalculatedDamage()
        {
            PlaySession play = new PlaySession { Invulnerable = true };
            play.Camera.Eye = Eye;
            play.Camera.Target = Target;
            CombatSystem combat = new CombatSystem { Play = play };
            Fighter hero = new Fighter { IsHero = true, Mover = new PlayerMover() };
            combat.Damage(hero, 37, null);
            Assert.Equal(-37, Assert.Single(combat.Numbers.Active).Value);
            Assert.Equal(100, hero.Hp);
        }

        [Fact]
        public void ThirtyThreeTicksRise528UnitsThenExpireWithoutDrifting()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            numbers.Spawn(Hit, -1, Eye, Target, 11, false);
            numbers.Update(0, Eye, Target);
            for (int i = 0; i < 33; i++) numbers.Update(0.03f, Eye, Target);
            FloatingNumber number = Assert.Single(numbers.Active);
            Assert.Equal(728, number.Position.Z, 3); // 200 + 0 + 1 + ... + 32
            Assert.Equal(33, number.RiseVelocity, 4);
            numbers.Update(0.03f, Eye, Target);
            Assert.Empty(numbers.Active);
        }

        [Fact]
        public void PoolBoundaryCheckRunsAfterBirthAndKeepsInclusiveMapEdges()
        {
            FloatingNumbers numbers = new FloatingNumbers();
            Vec3 eye = new Vec3(1000, 3000, 500), target = new Vec3(1000, 1000, 0);
            numbers.Spawn(new Vec3(255, 1000, 200), -1, eye, target, 11, false);
            numbers.Spawn(new Vec3(256, 256, 200), -1, eye, target, 11, false);
            numbers.Spawn(new Vec3(2048, 2048, 200), -1, eye, target, 11, false);
            numbers.Spawn(new Vec3(2049, 1000, 200), -1, eye, target, 11, false);
            numbers.Update(0, eye, target, 10, 10);
            Assert.Equal(4, numbers.Active.Count); // birth skip precedes the boundary check
            numbers.Update(0, eye, target, 10, 10);
            Assert.Equal(2, numbers.Active.Count);
            Assert.Equal(256, numbers.Active[0].Position.X);
            Assert.Equal(2048, numbers.Active[1].Position.X);
        }

        [Fact]
        public void FrozenActorAndImmuneArchetypeDoNotSuppressTheNumber()
        {
            PlaySession s = new PlaySession();
            s.Camera.Eye = Eye;
            s.Camera.Target = Target;
            CombatSystem c = new CombatSystem { Play = s };
            Fighter f = new Fighter { Mover = new PlayerMover(), Frozen = true,
                Profile = new Soulbringer.Formats.Text.CharacterProfile() };
            f.Profile.Ints[0] = 3;
            c.Damage(f, 20, null);
            Assert.Equal(-20, Assert.Single(c.Numbers.Active).Value);
            Assert.Equal(100, f.Hp); // archetype return happens inside HP application, after the spawn
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            s.Combat.Hero.Target = null;
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Hero.Z = 0;
            s.World.Hp = s.Combat.Hero.Hp = 500;
            s.World.HpMax = s.Combat.Hero.HpMax = 500;
            s.Camera.Eye = new Vec3(2000, 3000, 500);
            s.Camera.Target = new Vec3(2000, 2000, 0);
            return s;
        }

        static Fighter Victim(PlaySession s)
        {
            Fighter f = s.Combat.Spawn("NUMBER_TEST", s.Combat.FindProfile("Mbrigand_Wuss"), 2400, 2000, 0);
            f.Hp = f.HpMax = 500;
            f.Ai = FighterAi.None;
            f.Hostile = false;
            return f;
        }

        [GameDataFact]
        public void ArrowCollisionSpawnsExactlyOneNumberAtImpact()
        {
            PlaySession s = Session();
            Fighter victim = Victim(s);
            s.Combat.BypassArmour = true;
            Projectile p = new Projectile { Owner = s.Combat.Hero, Ammo = s.Items.Find("arrow"),
                ActionId = 220, X = 2410, Y = 2010, Height = 180 };
            s.Combat.Projectiles.Add(p);
            s.Combat.Think(0);
            FloatingNumber number = Assert.Single(s.Combat.Numbers.Active);
            Assert.Equal(victim.Hp - 500, number.Value);
            Assert.True(number.Value < 0);
            Assert.Equal(new Vec3(2410, 2010, 180), number.Position);
            s.Combat.Think(0);
            Assert.Single(s.Combat.Numbers.Active); // resting arrow cannot hit twice
        }

        [GameDataFact]
        public void SpellAndSpiderCollisionsUseImpactAndGroundPositionsIncludingAbsorptionAndZero()
        {
            PlaySession s = Session();
            Fighter victim = Victim(s);
            // Water's profile slot is 3. No jitter can change the sign in these bands.
            float[] resistance = { 0, 0.4f, 1 };
            foreach (float affinity in resistance)
            {
                foreach (bool natural in new bool[] { false, true })
                {
                    s.Combat.Numbers.Active.Clear();
                    victim.Profile.Elements[3] = affinity;
                    victim.Hp = 490;
                    MagicProjectile p = new MagicProjectile { Owner = s.Combat.Hero, ActionId = 0x104,
                        Element = SpellRules.Water, Damage = 10, NaturalDamage = natural ? 10 : 0,
                        X = 2410, Y = 2010, Height = 180 };
                    s.Combat.MagicProjectiles.Add(p);
                    s.Combat.Think(0);
                    FloatingNumber number = Assert.Single(s.Combat.Numbers.Active);
                    Assert.Equal(affinity == 0 ? -1 : affinity == 1 ? 1 : 0, System.Math.Sign(number.Value));
                    Assert.Equal(natural ? new Vec3(2400, 2000, 200) : new Vec3(2410, 2010, 180), number.Position);
                    if (affinity == 1)
                    {
                        Assert.True(number.Value > 10); // display uncapped absorption, even at nearly full HP
                        Assert.Equal(500, victim.Hp);
                    }
                }
            }
        }

        [GameDataFact]
        public void HealingShowsCappedGainAndFullHealthZeroEvenWhileInvulnerable()
        {
            PlaySession s = Session();
            s.Invulnerable = true;
            s.Combat.Hero.SuppressDamageNumbers = true;
            s.World.Player.Backpack = new Item[Inventory.BackpackSlots];
            s.World.Player.Give(Item.Create(s.Items.Find("apple"), "number-test", 2));
            ActionDef apple = s.Items.Actions.ForItem("apple")[0];
            s.World.Hp = 495;
            Assert.True(HudActions.Run(s, apple));
            FloatingNumber number = Assert.Single(s.Combat.Numbers.Active);
            Assert.Equal(5, number.Value);
            Assert.Equal(new Vec3(2000, 2000, 250), number.Position);
            Assert.True(HudActions.Run(s, apple));
            Assert.Equal(0, s.Combat.Numbers.Active[1].Value);
            Assert.False(HudActions.Run(s, apple));
            Assert.Equal(2, s.Combat.Numbers.Active.Count);
        }

        [GameDataFact]
        public void HealingSpellSpawnsOnceWhenTheAnimationReleases()
        {
            PlaySession s = Session();
            s.World.Hp = s.Combat.Hero.Hp = 490;
            s.World.Mana = s.World.ManaMax = 1000;
            s.World.Player.Stats.Base[4] = 100;
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            ActionDef heal = null;
            foreach (ActionDef action in s.Items.Actions.All)
                if (action.Id == 0x140) heal = action;
            Assert.True(HudActions.Run(s, heal));
            Assert.Empty(s.Combat.Numbers.Active);
            for (int i = 0; i < 600; i++)
            {
                s.Combat.Think(1f / 60);
                s.HeroAnim.Tick(1f / 60, s.Hero);
                s.Combat.AfterHero();
            }
            FloatingNumber number = Assert.Single(s.Combat.Numbers.Active);
            Assert.Equal(10, number.Value);
            Assert.Equal(new Vec3(2000, 2000, 250), number.Position);
        }

        [GameDataFact]
        public void MissDoesNotSpawnAndMeleeContactUsesTheContactPoint()
        {
            PlaySession s = Session();
            Fighter victim = Victim(s);
            victim.Mover.X = 6000;
            s.Combat.Hero.Weapon = Item.Create(s.Items.Find("knife"), "number-test", 1);
            s.World.Player.Equip[9] = s.Combat.Hero.Weapon;
            s.Hero.Heading = (float)System.Math.PI / 2;
            s.Combat.BypassArmour = true;
            foreach (bool contact in new bool[] { false, true })
            {
                if (contact) victim.Mover.X = s.Hero.X + 300;
                s.Combat.Enqueue(s.Combat.Hero, 542);
                bool sawHit = false;
                for (int i = 0; i < 600; i++)
                {
                    s.Combat.Think(1f / 60);
                    s.HeroAnim.Tick(1f / 60, s.Hero);
                    s.Combat.AfterHero();
                    if (s.Combat.Numbers.Active.Count != 0)
                    {
                        sawHit = true;
                        Assert.Equal(s.Combat.LastContact, Assert.Single(s.Combat.Numbers.Active).Position);
                        Assert.Equal(victim.Hp - 500, s.Combat.Numbers.Active[0].Value);
                        break;
                    }
                }
                Assert.Equal(contact, sawHit);
            }
        }

        [GameDataFact]
        public void DamageShowsPreClampOverkillAndActualProjectilePositionAndClearsOnRestore()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            play.Camera.Eye = Eye;
            play.Camera.Target = Target;
            Fighter hero = play.Combat.Hero;
            hero.Hp = 7;
            Vec3 impact = new Vec3(15, 20, 230);
            play.Combat.Damage(hero, 100, null, impact);
            Assert.Equal(0, hero.Hp);
            FloatingNumber number = Assert.Single(play.Combat.Numbers.Active);
            Assert.Equal(-100, number.Value);
            Assert.Equal(impact, number.Position);
            play.World.Hp = 40;
            HeroRestore.Apply(play.Combat, play.World);
            Assert.Empty(play.Combat.Numbers.Active);
        }
    }
}
