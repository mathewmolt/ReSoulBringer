// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Blood, weapon trails and the bombs' sparks (docs/mechanics/combat-melee.md A8, A9; combat-ranged.md A6).
    public class CombatVisualsTests
    {
        class FlatGround : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 0; }
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            return s;
        }

        static Fighter Person(PlaySession s, int bloodType, int hp)
        {
            CharacterProfile p = new CharacterProfile();
            p.Name = "VICTIM";
            p.Ints[3] = bloodType;
            p.Numbers[2] = p.Numbers[3] = hp;
            Fighter f = s.Combat.Spawn("VICTIM", p, s.Hero.X + 407, s.Hero.Y, 0);
            f.Ai = FighterAi.None;
            return f;
        }

        // Drops of the first tick: 11 for each large burst, 21 for each small one.
        static int Drops(int bloodType, int option, int hp, int loss, Blow blow)
        {
            PlaySession s = Session();
            s.Combat.Blood = option;
            s.Combat.Damage(Person(s, bloodType, hp), loss, null, new Vec3(s.Hero.X, s.Hero.Y, 300), false, blow);
            return s.Combat.Particles.Particles.Count;
        }

        [Theory]
        [InlineData(19, 100, 2, 0)]     // one for each full fifth of the health
        [InlineData(20, 100, 2, 1)]
        [InlineData(99, 100, 2, 4)]
        [InlineData(100, 100, 2, 5)]
        [InlineData(900, 100, 2, 5)]    // at most five
        [InlineData(900, 100, 1, 5)]    // the cut to five comes after the halving
        [InlineData(39, 100, 1, 0)]     // Normal: half, rounded down
        [InlineData(40, 100, 1, 1)]
        [InlineData(99, 100, 1, 2)]
        [InlineData(99, 100, 0, 4)]     // Off is not halved
        [InlineData(10, 0, 1, 0)]
        public void OneBurstForEachFifthOfTheHealth(int loss, int hpMax, int option, int expected)
        {
            Assert.Equal(expected, CombatSystem.BloodBursts(loss, hpMax, option));
        }

        [GameDataFact]
        public void TheBloodTypeAndTheOptionChooseTheBurst()
        {
            Blow blow = new Blow(20, 0, 0);
            Assert.Equal(0, Drops(0, 2, 100, 20, blow));
            Assert.Equal(11, Drops(1, 2, 100, 20, blow));
            Assert.Equal(11, Drops(2, 2, 100, 20, blow));
            Assert.Equal(11, Drops(3, 2, 100, 20, blow));
            Assert.Equal(21, Drops(4, 2, 100, 20, blow));
            Assert.Equal(11, Drops(5, 2, 100, 20, blow));
            Assert.Equal(21, Drops(1, 0, 100, 20, blow));   // Off: only the red blood changes, to pale splinters
            Assert.Equal(11, Drops(2, 0, 100, 20, blow));
            Assert.Equal(0, Drops(1, 2, 100, 20, null));    // no blow: an area blast, poison, a fall
            Assert.Equal(0, Drops(1, 1, 100, 20, blow));
        }

        [Fact]
        public void BloodArtIsTheOriginalsRecords()
        {
            int[,] art = { { 88, 128, 64, 32 }, { 91, 97, 193, 30 }, { 91, 129, 193, 30 }, { 91, 161, 193, 30 }, { 91, 193, 193, 30 } };
            for (int type = 1; type <= 5; type++)
            {
                ParticleDefinition d = ParticleSystem.BloodOfType[type].Drop;
                Assert.Equal(art[type - 1, 0], d.Page);
                Assert.Equal(art[type - 1, 1], d.U);
                Assert.Equal(art[type - 1, 2], d.V);
                Assert.Equal(art[type - 1, 3], d.Width);
                Assert.Equal(-2, d.Gravity);
                Assert.True(d.Oriented && d.Keyed);
            }
            Assert.Equal(65, ParticleSystem.PaleBlood.SmallDrop.U);
        }

        [GameDataFact]
        public void ALastBlowBleedsUnlessTheBodyIsNoHumanOrFallsToPieces()
        {
            Blow blow = new Blow(0, 9, 0);
            Assert.Equal(55, Drops(1, 2, 100, 100, blow));
            PlaySession s = Session();
            s.Combat.Blood = CombatSystem.BloodGore;
            Fighter skeleton = Person(s, 4, 100), spider = Person(s, 2, 100);
            skeleton.Profile.Ints[5] = 1;
            spider.Profile.Ints[0] = 2;
            s.Combat.Damage(skeleton, 100, null, new Vec3(0, 0, 0), false, blow);
            s.Combat.Damage(spider, 100, null, new Vec3(0, 0, 0), false, blow);
            Assert.Empty(s.Combat.Particles.Particles);
            Fighter wounded = Person(s, 2, 100);
            wounded.Profile.Ints[0] = 2;
            s.Combat.Damage(wounded, 20, null, new Vec3(0, 0, 0), false, blow);
            Assert.Equal(11, s.Combat.Particles.Particles.Count);
        }

        [GameDataFact]
        public void TheHeroNeverBleedsAndBloodTakesNoGameplayRandom()
        {
            PlaySession s = Session();
            Fighter f = Person(s, 1, 100);
            s.Combat.Blood = CombatSystem.BloodGore;
            s.Rand = new Soulbringer.Atmosphere.CrtRandom(7);
            s.Combat.Damage(f, 20, null, new Vec3(0, 0, 0), false, new Blow(1, 2, 3));
            Assert.Equal(new Soulbringer.Atmosphere.CrtRandom(7).Next(), s.Rand.Next());
            int count = s.Combat.Particles.Particles.Count;
            Assert.Equal(11, count);
            s.Combat.Damage(s.Combat.Hero, 1, f, new Vec3(0, 0, 0), false, new Blow(1, 2, 3));
            Assert.Equal(count, s.Combat.Particles.Particles.Count);
        }

        // The first drop flies back against the blow, at most 32 long, and leaves a trail; every drop marks the ground with its
        // own picture. The small burst leaves neither.
        [Fact]
        public void LargeBurstsMarkTheGroundAndSmallOnesDoNot()
        {
            ParticleSystem large = new ParticleSystem();
            large.Bleed(2, false, 1000, 1000, 200, new Blow(500, 0, 0));
            FxParticle first = large.Particles[0];
            Assert.InRange(first.Vx, -32.01f, -31.9f);
            Assert.InRange(first.Size, 10, 24);
            for (int i = 0; i < 200; i++)
                large.Update(0.5f, new FlatGround());
            Assert.Empty(large.Particles);
            Assert.True(large.GroundSprites.Count > 11);
            foreach (GroundSprite g in large.GroundSprites)
            {
                Assert.Equal(91, g.Page);
                Assert.Equal(97, g.U);
            }
            ParticleSystem small = new ParticleSystem();
            small.Bleed(4, false, 1000, 1000, 200, new Blow(500, 0, 0));
            Assert.Equal(21, small.Particles.Count);
            Assert.InRange(small.Particles[0].Size, 5, 14);
            for (int i = 0; i < 200; i++)
                small.Update(0.5f, new FlatGround());
            Assert.Empty(small.Particles);
            Assert.Empty(small.GroundSprites);
        }

        [Fact]
        public void TrailSamplesOnlyMovementAndDrawsTheYoungOnes()
        {
            WeaponTrail t = new WeaponTrail { Art = 3, Near = 0.25f, Far = 1 };
            t.Sample(new Vec3(0, 100, 0), new Vec3(0, 0, 0), 0);
            t.Sample(new Vec3(0, 100, 0), new Vec3(0, 0, 0), 0.02);
            Assert.Equal(1, t.Count);
            Assert.Equal(25, t.NearPoints[0].Y);
            Assert.Equal(100, t.FarPoints[0].Y);
            Assert.Equal(0, t.Pieces(0.02));
            for (int i = 1; i < 30; i++)
                t.Sample(new Vec3(i, 100, 0), new Vec3(0, 0, 0), i * 0.025);
            Assert.Equal(WeaponTrail.SampleLimit, t.Count);
            Assert.Equal(29, t.FarPoints[0].X);
            Assert.Equal(4, t.Pieces(29 * 0.025 + 0.001));     // ages 1, 26, 51, 76, 101 ms are young: four pieces
            Assert.Equal(0, t.Pieces(29 * 0.025 + 1));
        }

        // Art 3 is the right half of the second strip of page 72; four pieces share its 127 texels.
        [Fact]
        public void TrailArtIsSharedOutOverThePieces()
        {
            WeaponTrail t = new WeaponTrail { Art = 3 };
            int u, v, width;
            t.PieceArt(0, 4, out u, out v, out width);
            Assert.Equal(new int[] { 128, 32, 31 }, new int[] { u, v, width });
            t.PieceArt(3, 4, out u, out v, out width);
            Assert.Equal(new int[] { 223, 32, 31 }, new int[] { u, v, width });
        }

        static void Swing(PlaySession s, string weapon, List<int> trails, List<int> chains)
        {
            CombatSystem c = s.Combat;
            Person(s, 0, 1000);
            c.SelectTarget(c.Npcs[0]);
            c.Hero.Weapon = Item.Create(s.Items.Find(weapon), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            Assert.True(c.HeroCombo(new List<int> { c.Moves.ForWeapon(weapon, 9999)[0].Id }));
            for (int tick = 0; tick < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
            {
                s.Tick(new MoveInput(), new CameraInput());
                trails.Add(c.Trails.Count == 0 ? 0 : c.Trails[0].Count);
                chains.Add(c.Particles.BladeChains.Count);
            }
            s.Tick(new MoveInput(), new CameraInput());
            Assert.Empty(c.Trails);     // it ends with the attack
        }

        [GameDataFact]
        public void ASwungSwordDrawsATrailUntilTheAttackEnds()
        {
            List<int> trails = new List<int>(), chains = new List<int>();
            PlaySession s = Session();
            Swing(s, "broadsword", trails, chains);
            Assert.Contains(WeaponTrail.SampleLimit, trails);
            Assert.DoesNotContain(1, chains);
            ItemDef def = s.Items.Find("broadsword");
            Assert.Equal(4, def.IntEC);
            Assert.Equal(0.1f, def.FloatF0, 3);
        }

        [GameDataFact]
        public void ABowDrawsNoTrailAndABladeChainThrowsItsBall()
        {
            PlaySession s = Session();
            Assert.Equal(WeaponTrail.NoTrail, s.Items.Find("bow").IntEC);
            Assert.Equal(8, s.Items.Find("bladechain").IntEC);
            Assert.Equal(9, s.Items.Find("ebladechain").IntEC);
            List<int> trails = new List<int>(), chains = new List<int>();
            Swing(s, "bladechain", trails, chains);
            Assert.Contains(1, chains);
            Assert.DoesNotContain(WeaponTrail.SampleLimit, trails);
        }

        [Theory]
        [InlineData(50, 0)]
        [InlineData(37.5f, 0.5f)]
        [InlineData(25, 1)]
        [InlineData(10, 0.4f)]
        [InlineData(0, 0)]
        public void TheChainsBallFliesOutAndBack(float timer, float expected)
        {
            Assert.Equal(expected, BladeChain.Reach(timer), 4);
        }

        // Half a spark a unit for 33 units, on a sphere of 256 around the burst.
        [Fact]
        public void ABombsFlashLastsOneSecond()
        {
            ParticleSystem p = new ParticleSystem();
            p.BombFlash(5000, 6000, 700, ParticleSystem.HealSpark);
            p.Update(2, null);
            FxParticle spark = Assert.Single(p.Particles);
            double dx = spark.X - 5000, dy = spark.Y - 6000, dz = spark.Height - 700;
            Assert.InRange(Math.Sqrt(dx * dx + dy * dy + dz * dz), 255.5, 256.5);
            Assert.Equal(1, spark.Vz);
            Assert.True(spark.Vx <= 0 && spark.Vy <= 0);      // toward the map's origin
            for (int i = 0; i < 15; i++)
                p.Update(2, null);
            Assert.Single(p.Flashes);
            p.Update(2, null);
            Assert.Empty(p.Flashes);
        }

        static PlaySession Burst(string bomb, bool undead, out Fighter victim)
        {
            PlaySession s = Session();
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Hero.Z = 0;
            s.World.Player.Backpack = new Item[Inventory.BackpackSlots];
            s.World.Player.Equip = new Item[Inventory.EquipSlots];
            victim = Person(s, 0, 1000);
            victim.Mover.X = s.Hero.X + 1000;
            victim.Profile.Ints[7] = undead ? 1 : 0;
            s.Combat.Hero.Target = victim;
            Item item = Item.Create(s.Items.Find(bomb), "", 1);
            s.World.Player.Backpack[0] = item;
            s.World.HudItems.Select(item, s.World.Player, s.Items, s.World.Flags);
            Assert.True(Soulbringer.Interaction.HudActions.Run(s, Assert.Single(s.World.HudItems.Entries).Action));
            ParticleSystem p = s.Combat.Particles;
            for (int i = 0; i < 1200 && p.Flashes.Count + p.FireEmitters.Count == 0; i++)
            {
                s.Combat.Think(1.0f / 60);
                s.HeroAnim.Tick(1.0f / 60, s.Hero);
                s.Combat.AfterHero();
            }
            return s;
        }

        [GameDataFact]
        public void EachBombHasItsOwnEffect()
        {
            Fighter v;
            ParticleSystem p = Burst("hurt_bomb", false, out v).Combat.Particles;
            Assert.Empty(p.Flashes);
            Assert.Same(ParticleSystem.ScriptFire[2], Assert.Single(p.FireEmitters).Definition);

            p = Burst("explode_bomb", false, out v).Combat.Particles;
            Assert.Same(ParticleSystem.RecoverSpark, Assert.Single(p.Flashes).Spark);
            Assert.Empty(p.ReleaseEmitters);

            p = Burst("poison_bomb", false, out v).Combat.Particles;
            Assert.Same(ParticleSystem.HealSpark, Assert.Single(p.Flashes).Spark);
            Assert.Equal(2, p.ReleaseEmitters.Count);

            p = Burst("skeleton_bomb", true, out v).Combat.Particles;
            Assert.Same(ParticleSystem.ReadSpark, Assert.Single(p.Flashes).Spark);
            Assert.Single(p.ReleaseEmitters);
            p = Burst("skeleton_bomb", false, out v).Combat.Particles;
            Assert.Single(p.Flashes);
            Assert.Empty(p.ReleaseEmitters);
        }

        [Fact]
        public void TheBloodOptionIsRemembered()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sb-blood-" + System.Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                foreach (int blood in new[] { CombatSystem.BloodOff, CombatSystem.BloodGore })
                {
                    Assert.True(Soulbringer.Ui.GameSettingsStore.Save(new Soulbringer.Ui.GameSettings { Blood = blood }, path));
                    Soulbringer.Ui.GameSettings back = new Soulbringer.Ui.GameSettings();
                    Soulbringer.Ui.GameSettingsStore.Load(back, path);
                    Assert.Equal(blood, back.Blood);
                }
                System.IO.File.WriteAllText(path, "blood=7\n");
                Soulbringer.Ui.GameSettings wrong = new Soulbringer.Ui.GameSettings();
                Soulbringer.Ui.GameSettingsStore.Load(wrong, path);
                Assert.Equal(CombatSystem.BloodNormal, wrong.Blood);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }
    }
}
