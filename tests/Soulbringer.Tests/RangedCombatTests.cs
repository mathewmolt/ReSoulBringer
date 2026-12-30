// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class RangedCombatTests
    {
        static Fighter Body(float x, float y)
        {
            Fighter f = new Fighter();
            f.Mover = new PlayerMover();
            f.Mover.X = x;
            f.Mover.Y = y;
            return f;
        }

        [Fact]
        public void ArrowLaunchAndEulerUseOriginalUnits()
        {
            Projectile p = new Projectile();
            p.Height = 150;
            Assert.True(p.Aim(400, 300, 100.9f, false, 0));
            Assert.Equal(32, p.Vx);
            Assert.Equal(24, p.Vy);
            // horizontal distance 500, speed 40, time 12.5, truncated dz -49.
            Assert.Equal((float)((156.25 - 49) / 12.5), p.Vz);
            float vz = p.Vz;
            p.Step(0.5f);
            Assert.Equal(16, p.X);
            Assert.Equal(12, p.Y);
            Assert.Equal(150 + 0.5f * vz, p.Height);
            Assert.Equal(vz - 1, p.Vz);
            p = new Projectile();
            Assert.True(p.Aim(590, 0, 0, false, 32767));
            Assert.Equal(59, p.Vx);
            Assert.Equal(10, p.Vz);
        }

        [Fact]
        public void BoltHasNormalizedSpeedAndNoGravity()
        {
            Projectile p = new Projectile();
            Assert.True(p.Aim(300, 0, 400, true, 0));
            Assert.Equal(60, p.Vx);
            Assert.Equal(80, p.Vz);
            p.Step(2);
            Assert.Equal(120, p.X);
            Assert.Equal(160, p.Height);
            Assert.Equal(80, p.Vz);
            Assert.False(p.Aim(p.X, p.Y, 100, true, 0));
        }

        [Fact]
        public void BodySamplesAcceptRadiusButRejectTopOwnerAndDead()
        {
            Fighter f = Body(100, 0);
            Projectile p = new Projectile();
            p.X = 150;
            p.Height = 249;
            Assert.True(p.Hits(f, 0, 1));
            p.Height = 250;
            Assert.False(p.Hits(f, 0, 1));
            p.Height = 100;
            p.X = 200;
            p.Vx = 100;
            Assert.True(p.Hits(f, 0, 1)); // half-step 150, on radius
            p.X = 201;
            Assert.False(p.Hits(f, 0, 1));
            p.X = 100;
            p.Owner = f;
            Assert.False(p.Hits(f, 0, 1));
            p.Owner = null;
            f.Hp = 0;
            Assert.False(p.Hits(f, 0, 1));
        }

        [Fact]
        public void HeightZonesKeepOriginalBoundariesAndPartMapping()
        {
            Assert.Equal(0, Projectile.Zone(121, 0, 0));
            Assert.Equal(3, Projectile.Zone(59, 0, 0));
            Assert.Equal(2, Projectile.Zone(60, 0, 0));
            Assert.Equal(1, Projectile.Zone(120, 0, 32767));
            Assert.Equal(2, CombatMath.KindOfPart(3)); // original zone 3 still dispatches arm armour
            Assert.Equal(0, CombatMath.KindOfPart(0));
        }

        [Fact]
        public void RangedDamageUsesFourDrawsAndACBArmourOrder()
        {
            CrtRandom rng = new CrtRandom(123), expected = new CrtRandom(123);
            int speed = expected.Next(), r0 = expected.Next(), r1 = expected.Next(), r2 = expected.Next();
            int reduced, referenceReduced;
            int reference = CombatMath.HpLoss(20, 9, 10, 0.2f, 0.4f, 0.8f,
                0.4f, 0, 0.6f, speed, r0, r1, r2, out referenceReduced);
            int loss = CombatMath.RangedLoss(rng, 20, 9, 10, 0.2f, 0.4f, 0.8f, 0.4f, 0.6f, 0, out reduced);
            Assert.Equal(reference, loss);
            Assert.Equal(referenceReduced, reduced);
            Assert.Equal(expected.Next(), rng.Next());
            // Independent hand calculation, speed zero, channel 1 cannot absorb the 60% share.
            rng = new CrtRandom(1);
            Assert.Equal(20, CombatMath.RangedLoss(rng, 20, 0, 100, 0, 1, 0, 0.4f, 0.6f, 0, out reduced));
            rng = new CrtRandom(1);
            expected = new CrtRandom(1);
            Assert.Equal(30, CombatMath.RangedLoss(rng, 30, 99, 100, 1, 1, 1, 0.4f, 0.6f, 0, out reduced, true));
            Assert.Equal(expected.Next(), rng.Next());
        }

        [Fact]
        public void EquippedQuiverAndNestedStacksConsumeOneAtATime()
        {
            Inventory inv = new Inventory();
            ItemDef arrow = new ItemDef(); arrow.Name = "arrow";
            ItemDef bag = new ItemDef(); bag.Name = "quiver";
            Item quiver = Item.Create(bag, "", 1);
            quiver.Contents = new List<Item>();
            Item inner = Item.Create(bag, "", 1);
            inner.Contents = new List<Item>();
            inner.Contents.Add(Item.Create(arrow, "", 1));
            quiver.Contents.Add(inner);
            quiver.Contents.Add(Item.Create(arrow, "", 2));
            inv.Equip[11] = quiver;
            Assert.Equal(3, RangedActions.Count(inv, "ARROW"));
            Assert.True(RangedActions.Consume(inv, "arrow"));
            Assert.Null(inner.Contents[0]);
            Assert.Equal(2, RangedActions.Count(inv, "arrow"));
            Assert.True(RangedActions.Consume(inv, "arrow"));
            Assert.True(RangedActions.Consume(inv, "arrow"));
            Assert.False(RangedActions.Consume(inv, "arrow"));
            Assert.NotNull(inv.Equip[11]);
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            s.Combat.Hero.Target = null;
            s.World.Player.Backpack = new Item[Inventory.BackpackSlots];
            s.World.Player.Equip = new Item[Inventory.EquipSlots];
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Hero.Z = 0;
            return s;
        }

        static Fighter Target(PlaySession s, float distance)
        {
            CharacterProfile profile = new CharacterProfile();
            profile.Name = "target";
            profile.Numbers[2] = profile.Numbers[3] = 200;
            Fighter target = s.Combat.Spawn("TARGET", profile, s.Hero.X + distance, s.Hero.Y, 0);
            target.Ai = FighterAi.None;
            s.Combat.Hero.Target = target;
            return target;
        }

        static ActionDef Equip(PlaySession s, string launcher, string ammo, int quantity)
        {
            s.World.Player.Backpack[0] = Item.Create(s.Items.Find(launcher), "", 1);
            s.World.Player.Backpack[1] = Item.Create(s.Items.Find(ammo), "", quantity);
            s.World.HudItems.Select(s.World.Player.Backpack[0], s.World.Player, s.Items, s.World.Flags);
            foreach (HudEntry entry in s.World.HudItems.Entries)
            {
                if (RangedActions.AmmoName(entry.Action.Id, entry.Action) == ammo)
                    return entry.Action;
            }
            return null;
        }

        static void Tick(PlaySession s, int count)
        {
            for (int i = 0; i < count; i++)
            {
                s.Combat.Think(1.0f / 60);
                s.HeroAnim.Tick(1.0f / 60, s.Hero);
                s.Combat.AfterHero();
            }
        }

        [GameDataFact]
        public void HudListsOnlyCarriedCompatibleAmmo()
        {
            PlaySession s = Session();
            ActionDef action = Equip(s, "bow", "arrow", 2);
            Assert.NotNull(action);
            Assert.Equal(220, action.Id);
            Assert.Equal("bow", action.Item);
            Assert.Single(s.World.HudItems.Entries);
            Assert.Equal(HudActionKind.Ranged, HudItems.KindOf(action));
            s.World.Player.Backpack[2] = Item.Create(s.Items.Find("bolt"), "", 3);
            s.World.HudItems.Refresh(s.World.Player, s.Items, s.World.Flags);
            Assert.Single(s.World.HudItems.Entries);
            s.World.Player.Backpack[1] = null;
            s.World.HudItems.Refresh(s.World.Player, s.Items, s.World.Flags);
            Assert.Empty(s.World.HudItems.Entries);
            Assert.False(HudActions.Run(s, action));
        }

        [GameDataFact]
        public void ArrowKillingBlowAwardsExperience()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 500);
            t.Hp = 1; t.ExperienceValue = 6;
            uint before = s.World.Experience;
            Assert.True(HudActions.Run(s, Equip(s, "bow", "arrow", 2)));
            Tick(s, 600);
            Assert.True(t.Dead);
            Assert.Equal(before + 6u, s.World.Experience);
        }

        [GameDataFact]
        public void ArrowReleasesOnceHitsAndLeavesTemporaryVisual()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 500);
            ActionDef action = Equip(s, "bow", "arrow", 2);
            Assert.True(HudActions.Run(s, action));
            Assert.Equal("special/mbw_sln1", s.HeroAnim.Action.Name);
            Assert.Equal(2, RangedActions.Count(s.World.Player, "arrow"));
            Tick(s, 400);
            Assert.Equal(1, RangedActions.Count(s.World.Player, "arrow"));
            Assert.InRange(t.Hp, 180, 184);
            Projectile p = Assert.Single(s.Combat.Projectiles);
            Assert.True(p.Resting);
            Assert.Equal(50, p.Height);
            Assert.Contains(s.Sounds, delegate(SoundRequest r) { return r.Index >= 0x286 && r.Index <= 0x28e; });
            Tick(s, 3600);
            Assert.Empty(s.Combat.Projectiles);
        }

        [GameDataFact]
        public void BoltUsesItsClipAndInterveningBodyIntercepts()
        {
            PlaySession s = Session();
            Fighter target = Target(s, 1000);
            CharacterProfile profile = new CharacterProfile();
            profile.Numbers[2] = profile.Numbers[3] = 200;
            Fighter blocker = s.Combat.Spawn("BLOCKER", profile, 2500, 2000, 0);
            blocker.Ai = FighterAi.None;
            ActionDef action = Equip(s, "xbow", "bolt", 1);
            Assert.True(HudActions.Run(s, action));
            Assert.Equal("special/mcb_sln1", s.HeroAnim.Action.Name);
            Tick(s, 500);
            Assert.True(blocker.Hp < 200);
            Assert.Equal(200, target.Hp);
            Assert.Equal(0, RangedActions.Count(s.World.Player, "bolt"));
        }

        [GameDataFact]
        public void MovementAndMissingAmmoCancelWithoutLaunching()
        {
            PlaySession s = Session();
            Target(s, 500);
            ActionDef action = Equip(s, "bow", "arrow", 1);
            Assert.True(HudActions.Run(s, action));
            Tick(s, 5);
            Assert.True(s.Combat.HeroMoveInterrupt());
            Tick(s, 400);
            Assert.Empty(s.Combat.Projectiles);
            Assert.Equal(1, RangedActions.Count(s.World.Player, "arrow"));
            Assert.True(HudActions.Run(s, action));
            s.World.Player.Backpack[1] = null;
            Tick(s, 400);
            Assert.Empty(s.Combat.Projectiles);
            Assert.Equal(200, s.Combat.Hero.Target.Hp);
        }

        [GameDataFact]
        public void AimSnapshotsAtReleaseAndDoesNotHome()
        {
            PlaySession s = Session();
            Fighter target = Target(s, 1000);
            ActionDef action = Equip(s, "xbow", "bolt", 2);
            s.Combat.ClearTarget();
            Assert.True(HudActions.Run(s, action));
            Assert.NotNull(s.Combat.PendingRanged);
            Assert.True(s.Combat.HeroAimRanged(target, 0, 0));
            for (int i = 0; i < 500 && s.Combat.Projectiles.Count == 0; i++)
                Tick(s, 1);
            Assert.NotEmpty(s.Combat.Projectiles);
            target.Mover.Y += 500;
            Tick(s, 300);
            Assert.Equal(200, target.Hp);
        }

        [GameDataFact]
        public void PropCollisionDoesNotStopMissiles()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 1000);
            ActionDef action = Equip(s, "xbow", "bolt", 2);
            // Model/prop collision polygons are not consulted by any ranged +0x54 callback.
            s.Collision = new CollisionWorld();
            s.Collision.AddPolygon(new float[] { 2400, 1800, 2420, 1800, 2420, 2200, 2400, 2200 });
            Assert.True(HudActions.Run(s, action));
            Tick(s, 500);
            Assert.True(t.Hp < 200);
            // Walls are raised map features: the terrain height test (0x47d8c4) is the only barrier.
        }

        [GameDataFact]
        public void NpcArcherConsumesCarriedAmmoAndStopsWhenEmpty()
        {
            PlaySession s = Session();
            Fighter archer = Target(s, 800);
            archer.Weapon = Item.Create(s.Items.Find("bow"), "", 1);
            archer.Carried.Add(Item.Create(s.Items.Find("arrow"), "", 1));
            archer.Ai = FighterAi.Attack;
            Tick(s, 1000);
            Assert.Equal(0, RangedActions.Count(archer.Carried, "arrow"));
            int shots = 0;
            foreach (string line in s.Combat.Log)
                if (line == "TARGET fires arrow") shots++;
            Assert.Equal(1, shots);
            Assert.True(s.Combat.Hero.Hp < s.World.HpMax);
        }

        [GameDataFact]
        public void ThrownBombConsumesAtEventAndBurstsOnTerrain()
        {
            PlaySession s = Session();
            Target(s, 500);
            Item bomb = Item.Create(s.Items.Find("hurt_bomb"), "", 2);
            s.World.Player.Backpack[0] = bomb;
            s.World.HudItems.Select(bomb, s.World.Player, s.Items, s.World.Flags);
            ActionDef action = Assert.Single(s.World.HudItems.Entries).Action;
            Assert.True(HudActions.Run(s, action));
            Assert.Equal("special/rnmedk1", s.HeroAnim.Action.Name);
            Assert.Equal(2, bomb.Quantity);
            Tick(s, 600);
            Assert.Equal(1, bomb.Quantity);
            Assert.True(s.Combat.Hero.Target.Hp < 200);
            Assert.Contains(s.Sounds, delegate(SoundRequest r) { return r.Index == 0x308; });
        }

        [GameDataFact]
        public void GroundCursorAimsAndConsumesOnlyAfterRelease()
        {
            PlaySession s = Session();
            ActionDef action = Equip(s, "bow", "arrow", 1);
            Assert.True(HudActions.Run(s, action));
            Assert.Equal(CursorMode.Spell, Interactor.CursorFor(s, new InteractTarget()));
            s.DoorMeshes.Clear();
            s.ItemMeshes.Clear();
            s.UsableObjects.Clear();
            InteractTarget ground = Interactor.Pick(s, new Soulbringer.Maths.Vec3(2500, 2000, 1000), new Soulbringer.Maths.Vec3(0, 0, -1));
            Assert.Equal(InteractKind.Ground, ground.Kind);
            Assert.True(ground.HasAimPoint);
            Assert.Equal(2500, ground.AimX);
            Interactor.Activate(s, ground);
            Assert.Null(s.Combat.PendingRanged);
            Assert.NotNull(s.Combat.Hero.Ranged);
            Assert.Equal(1, RangedActions.Count(s.World.Player, "arrow"));
            Tick(s, 400);
            Assert.Equal(0, RangedActions.Count(s.World.Player, "arrow"));
        }

        [GameDataFact]
        public void LauncherInBagAndAmmoInEquippedQuiverCanFire()
        {
            PlaySession s = Session();
            Target(s, 500);
            ActionDef action = Equip(s, "bow", "arrow", 2);
            Item launcher = s.World.Player.Backpack[0];
            Item ammo = s.World.Player.Backpack[1];
            Item bag = Item.Create(new ItemDef(), "", 1);
            bag.Contents = new List<Item> { launcher };
            Item quiver = Item.Create(new ItemDef(), "", 1);
            quiver.Contents = new List<Item> { ammo };
            s.World.Player.Backpack[0] = bag;
            s.World.Player.Backpack[1] = null;
            s.World.Player.Equip[11] = quiver;
            s.World.HudItems.Refresh(s.World.Player, s.Items, s.World.Flags);
            Assert.Single(s.World.HudItems.Entries);
            Assert.True(HudActions.Run(s, action));
            Tick(s, 400);
            Assert.Equal(1, RangedActions.Count(s.World.Player, "arrow"));
            Assert.Same(launcher, s.Combat.Hero.Weapon);
        }

        [GameDataFact]
        public void DeadTargetBeforeReleaseDoesNotSpendAmmo()
        {
            PlaySession s = Session();
            Fighter target = Target(s, 500);
            ActionDef action = Equip(s, "bow", "arrow", 1);
            Assert.True(HudActions.Run(s, action));
            target.Dead = true;
            target.Hp = 0;
            Tick(s, 400);
            Assert.Equal(1, RangedActions.Count(s.World.Player, "arrow"));
            Assert.Empty(s.Combat.Projectiles);
        }

        static readonly string[] BombItems = { "hurt_bomb", "poison_bomb", "explode_bomb", "skeleton_bomb" };

        [GameDataFact]
        public void EveryAmmoAndBombHasATracedSpawnerAndShippedData()
        {
            PlaySession s = Session();
            for (int id = 220; id <= 234; id++)
            {
                MissileSpec spec = RangedMissiles.Find(id);
                Assert.NotNull(spec);
                Assert.True(RangedActions.Supported(id));
                Assert.NotNull(s.Items.Find(RangedActions.Ammo[id - 220]));
                Assert.Equal(id < 225 || id >= 230, spec.Lob);
                Assert.Equal(id >= 230 ? 75 : 50, spec.Size);
                Assert.Equal(id >= 230, spec.Element >= 0);
                Assert.NotNull(spec.Head);
            }
            for (int id = 22; id <= 25; id++)
            {
                MissileSpec spec = RangedMissiles.Find(id);
                Assert.True(spec.Lob);
                Assert.Equal(15, spec.Size);
                Assert.Equal(MissileHit.None, spec.Hit);
                ActionDef action = s.Items.Actions.All.Find(delegate(ActionDef a) { return a.Id == id; });
                Assert.NotNull(action);
                Assert.Equal(BombItems[id - 22], action.Item, true);
                Assert.Equal(150, action.Word1C);
                Assert.NotNull(s.Items.Find(action.Item));
            }
            // Traced nominal damage per hit callback.
            Assert.Equal(20, RangedMissiles.Find(221).Nominal);
            Assert.Equal(MissileHit.Poison, RangedMissiles.Find(226).Hit);
            Assert.Equal(30, RangedMissiles.Find(226).Nominal);
            Assert.Equal(MissileEnd.ExplodeArrow, RangedMissiles.Find(224).End);
            Assert.Equal(MissileEnd.ExplodeBolt, RangedMissiles.Find(229).End);
            Assert.Equal(Soulbringer.Magic.SpellRules.Fire, RangedMissiles.Find(230).Element);
            Assert.Equal(Soulbringer.Magic.SpellRules.Earth, RangedMissiles.Find(231).Element);
            Assert.Equal(Soulbringer.Magic.SpellRules.Air, RangedMissiles.Find(232).Element);
            Assert.Equal(Soulbringer.Magic.SpellRules.Spirit, RangedMissiles.Find(233).Element);
            Assert.Equal(Soulbringer.Magic.SpellRules.Water, RangedMissiles.Find(234).Element);
            // Original 0x2093ad8 (ap_bolt) has no UV quad: invisible head.
            Assert.Equal(0, RangedMissiles.Find(227).Head.Width);
            Assert.Equal(88, RangedMissiles.Find(220).Head.Page);
            Assert.Equal(91, RangedMissiles.Find(22).Head.Page);
        }

        [Fact]
        public void BlastFalloffUsesOriginalConstants()
        {
            Assert.Equal(100, CombatSystem.BlastDamage(0, 256, 500, 0.002f, 80, 20));
            Assert.Equal(100, CombatSystem.BlastDamage(256, 256, 500, 0.002f, 80, 20));
            Assert.Equal(61, CombatSystem.BlastDamage(499, 256, 500, 0.002f, 80, 20));
            Assert.Equal(175, CombatSystem.BlastDamage(10, 256, 1000, 0.001f, 150, 25));
            // 1/750 as float32 makes the centre 249.99999, truncated to 249 as in the original.
            Assert.Equal(249, CombatSystem.BlastDamage(0, 256, 750, 0.0013333333190530539f, 200, 50));
        }

        [GameDataFact]
        public void PoisonArrowHitQueuesTwoPointsPerSecondFor330Units()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 500);
            Assert.True(HudActions.Run(s, Equip(s, "bow", "p_arrow", 1)));
            for (int i = 0; i < 600 && s.Combat.ObjectEffects.Count == 0; i++)
                Tick(s, 1);
            ObjectEffect e = Assert.Single(s.Combat.ObjectEffects);
            Assert.Same(t, e.Target);
            Assert.Equal(2, e.Amount);
            Assert.Equal(0, e.Kind);
            Assert.InRange(e.Timer, 320, 330);
            int hp = t.Hp;
            Assert.InRange(hp, 170, 199);
            Tick(s, 60 * 16); // 330 units = 9.9 real s (ticks run at 1 / GameTimeScale); 2 points per 1000 ms gate
            Assert.Empty(s.Combat.ObjectEffects);
            Assert.InRange(hp - t.Hp, 16, 20);
            Assert.Empty(s.Combat.Projectiles.FindAll(delegate(Projectile p) { return !p.Resting; }));
        }

        [GameDataFact]
        public void ElementalArrowAppliesAffinityBurstTrailAndNoRestingCopy()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 800);
            Assert.True(HudActions.Run(s, Equip(s, "ebow", "f_arrow", 1)));
            bool trail = false;
            for (int i = 0; i < 600 && t.Hp == 200; i++)
            {
                Tick(s, 1);
                trail |= s.Combat.Particles.Particles.Exists(delegate(Soulbringer.Fx.FxParticle p)
                    { return p.Definition == Soulbringer.Fx.SpellFxTable.ElementTail[Soulbringer.Magic.SpellRules.Fire]; });
            }
            Assert.True(trail);
            Assert.True(t.Hp < 200);
            Assert.Contains(s.Combat.Log, delegate(string l) { return l.Contains("element 4 hits TARGET"); });
            Assert.True(s.Combat.SpiderEffects.Count >= 32);
            Assert.Empty(s.Combat.Projectiles);
        }

        static ActionDef Throw(PlaySession s, string name)
        {
            Item bomb = Item.Create(s.Items.Find(name), "", 1);
            s.World.Player.Backpack[0] = bomb;
            s.World.HudItems.Select(bomb, s.World.Player, s.Items, s.World.Flags);
            return Assert.Single(s.World.HudItems.Entries).Action;
        }

        static Fighter Bystander(PlaySession s, string name, float dx, float dy, bool undead)
        {
            CharacterProfile profile = new CharacterProfile();
            profile.Name = name;
            profile.Numbers[2] = profile.Numbers[3] = 400;
            if (undead) profile.Ints[7] = 1;
            Fighter f = s.Combat.Spawn(name, profile, s.Hero.X + dx, s.Hero.Y + dy, 0);
            f.Ai = FighterAi.None;
            return f;
        }

        [GameDataFact]
        public void HurtBombDamagesWithinRadiusOnly()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 1200);
            Fighter near = Bystander(s, "NEAR", 1200, 450, false);
            Fighter far = Bystander(s, "FAR", 1200, 560, false);
            Assert.True(HudActions.Run(s, Throw(s, "hurt_bomb")));
            Tick(s, 600);
            Assert.True(t.Hp < 200);
            Assert.True(near.Hp < 400);
            Assert.Equal(400, far.Hp);
            Assert.Equal(s.World.HpMax, s.Combat.Hero.Hp);
            Assert.Contains(s.Sounds, delegate(SoundRequest r) { return r.Index == 0x308; });
            Assert.Empty(s.Combat.Projectiles);
        }

        [GameDataFact]
        public void SkeletonBombHurtsOnlyUndeadAndSummonsNothing()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 1200);
            Fighter skeleton = Bystander(s, "SKELETON", 1200, 300, true);
            int npcs = s.Combat.Npcs.Count;
            Assert.True(HudActions.Run(s, Throw(s, "skeleton_bomb")));
            Tick(s, 600);
            Assert.Equal(200, t.Hp);
            Assert.True(skeleton.Hp < 400);
            Assert.Equal(npcs, s.Combat.Npcs.Count);
        }

        [GameDataFact]
        public void PoisonBombQueuesFiveSecondEffectsForEveryoneInRadius()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 300);
            Fighter far = Bystander(s, "FAR", 300, 700, false);
            Assert.True(HudActions.Run(s, Throw(s, "poison_bomb")));
            for (int i = 0; i < 600 && s.Combat.ObjectEffects.Count == 0; i++)
                Tick(s, 1);
            Assert.Equal(200, t.Hp); // no direct damage
            Assert.Contains(s.Combat.ObjectEffects, delegate(ObjectEffect e) { return e.Target == t && e.Amount == 10 && e.Kind == 1; });
            Assert.Contains(s.Combat.ObjectEffects, delegate(ObjectEffect e) { return e.Target == s.Combat.Hero; }); // the thrower too
            Assert.DoesNotContain(s.Combat.ObjectEffects, delegate(ObjectEffect e) { return e.Target == far; });
            foreach (ObjectEffect e in s.Combat.ObjectEffects)
                Assert.InRange(e.Timer, 300, 1980);
            Tick(s, 60 * 9); // 6 real s: at least one 5000 ms gate
            Assert.InRange(t.Hp, 180, 190);
        }

        [GameDataFact]
        public void ExplosiveArrowBurstsWithDebrisAndFireDamage()
        {
            PlaySession s = Session();
            Fighter t = Target(s, 1000);
            Fighter near = Bystander(s, "NEAR", 1000, 400, false);
            Fighter far = Bystander(s, "FAR", 1000, 700, false);
            Assert.True(HudActions.Run(s, Equip(s, "bow", "ex_arrow", 1)));
            bool debris = false;
            for (int i = 0; i < 600; i++)
            {
                Tick(s, 1);
                debris |= s.Combat.Particles.Particles.Exists(delegate(Soulbringer.Fx.FxParticle p)
                    { return p.Definition == Soulbringer.Fx.ParticleSystem.ArrowDebris; });
            }
            Assert.True(debris);
            Assert.True(t.Hp < 200);
            Assert.True(near.Hp < 400);
            Assert.Equal(400, far.Hp);
            Assert.Contains(s.Sounds, delegate(SoundRequest r) { return r.Index == 0x308; });
            Assert.Empty(s.Combat.Projectiles); // explosion replaces the resting copy
        }

        [Theory]
        [InlineData(799, "MBW_SLN1")]
        [InlineData(800, "MBW_SMN3")]
        [InlineData(1299, "MBW_SMN3")]
        [InlineData(1300, "MBW_SHN1")]
        public void BowClipRanges(float distance, string name)
        {
            Assert.Equal(name, CombatSystem.RangedClip(220, distance));
        }
    }
}
