// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/combat-melee.md: damage, move tables, the queue and hit timing.
    public class CombatTests
    {
        // A5 example 1: shortsword 587 (dam 30, f 0.7/0.2/0.1), full condition, strength 9 (rating 4), every rand
        // 16384; target speed 9, no armour. 30 + 2 = 32; 32 - 2 = 30; 0.7f*30 + 0.2f*30 + 0.1f*30 = 29.99999.. -> 29.
        [Fact]
        public void ShortswordAgainstUnarmouredHandComputed()
        {
            int worn = CombatMath.WornDamage(30, 100, 100);
            Assert.Equal(30, worn);
            int total = CombatMath.AttackTotal(worn, 9, 16384);
            Assert.Equal(32, total);
            int d;
            int loss = CombatMath.HpLoss(total, 9, 0, 1, 1, 1, 0.7f, 0.2f, 0.1f, 16384, 16384, 16384, 16384, out d);
            Assert.Equal(30, d);
            Assert.Equal(29, loss);   // float32 shares: a double-only port would give 30
        }

        // A5 example 2: knife 542 (dam 5, f 0.6/0.1/0.3), rand1 32767 -> 5 + 3 = 8; rand2 0 -> d 8; armour L 10 with
        // r (0.5, 0.6, 0.2): c0 = 4.8 - 1 - 2.5 = 1.3, c1 = 0.8 - 1 - 3 -> 0, c2 = 2.4 - 0 - 1 = 1.4 -> 2.
        [Fact]
        public void KnifeAgainstArmourHandComputed()
        {
            int total = CombatMath.AttackTotal(CombatMath.WornDamage(5, 1, 1), 9, 32767);
            Assert.Equal(8, total);
            int d;
            int loss = CombatMath.HpLoss(total, 9, 10, 0.5f, 0.6f, 0.2f, 0.6f, 0.1f, 0.3f, 0, 16384, 16384, 16384, out d);
            Assert.Equal(8, d);
            Assert.Equal(2, loss);
        }

        [Fact]
        public void WornWeaponAndRatings()
        {
            Assert.Equal(3, CombatMath.WornDamage(5, 3, 10));       // knife at 30%: trunc(0.3*2.5 + 2.5)
            Assert.Equal(5, CombatMath.WornDamage(5, 20, 10));      // > 1 -> 1
            Assert.Equal(5, CombatMath.WornDamage(5, 0, 0));        // 0/0 = NaN -> 1
            Assert.Equal(4, Armour.StatRating(9));
            Assert.Equal(0, CombatMath.KindOfPart(0));
            Assert.Equal(2, CombatMath.KindOfPart(3));
            Assert.Equal(3, CombatMath.KindOfPart(9));
            Assert.Equal(1, CombatMath.KindOfPart(11));
        }

        [Fact]
        public void InfoStrikeOrderAndMacros()
        {
            MotionInfo info = MotionInfo.Parse("AHL1 swinghl 88 169 97 /strike 0\n/STR1 *x* 1 2 3\nDHL1 blockhl 37 70\nAHR2 swinghr 89 127 92\nSGD1 unblockable 10 20 15\ndraw draw 125\n");
            Assert.Equal("AHR2", info.ByStrike(1).Clip);
            Assert.Equal(15, info.ByStrike(2).Hit);
            Assert.Equal(53, info.Find("DHL1").Hit);              // (37 + 70) / 2
            Assert.Equal(125, info.Find("draw").Start);
            Dictionary<string, Macro> m = MacroFile.Parse("\tAddMacroEntry M_X 1\n\tAddMacroEntryLoop\tM_WKNIFE\t542\n\tAddMacroEntry M_WKNIFE 543 // c\n");
            Assert.Equal(new List<int> { 542, 543 }, m["M_WKNIFE"].Moves);
            Assert.Equal(0, m["M_WKNIFE"].LoopFrom);
        }

        [Fact]
        public void WearOnlyBreaksWhenNonzeroConditionCrossesZero()
        {
            Item item = new Item { Condition = 0 };
            Assert.False(CombatMath.Wear(item, 10));
            Assert.Equal(0, item.Condition);
            item.Condition = 4;
            Assert.False(CombatMath.Wear(item, 0));
            Assert.False(CombatMath.Wear(item, 3));
            Assert.Equal(1, item.Condition);
            Assert.True(CombatMath.Wear(item, 1));
        }

        [Fact]
        public void DamageBypassConsumesOnlyTheStrengthDraw()
        {
            Soulbringer.Atmosphere.CrtRandom rng = new Soulbringer.Atmosphere.CrtRandom(123);
            Soulbringer.Atmosphere.CrtRandom expected = new Soulbringer.Atmosphere.CrtRandom(123);
            int first = expected.Next();
            int total, afterSpeed;
            int loss = CombatMath.Hit(rng, 30, 100, 100, 9, 70, 100, 1, 1, 1,
                0.7f, 0.2f, 0.1f, out total, out afterSpeed, true);
            Assert.Equal(CombatMath.AttackTotal(30, 9, first), loss);
            Assert.Equal(total, afterSpeed);
            Assert.Equal(expected.Next(), rng.Next());
            rng = new Soulbringer.Atmosphere.CrtRandom(123);
            expected = new Soulbringer.Atmosphere.CrtRandom(123);
            CombatMath.Hit(rng, 30, 100, 100, 9, 9, 0, 1, 1, 1,
                0.7f, 0.2f, 0.1f, out total, out afterSpeed);
            for (int i = 0; i < 5; i++)
                expected.Next();
            Assert.Equal(expected.Next(), rng.Next());
        }

        [GameDataFact]
        public void SpawnUsesDistinctCurrentAndMaximumHpAndHonoursImmunity()
        {
            PlaySession s = StartEriv();
            CharacterProfile p = new CharacterProfile();
            p.Numbers[2] = 90;
            p.Numbers[3] = 17;
            Fighter f = s.Combat.Spawn("HP_TEST", p, s.Hero.X + 1000, s.Hero.Y, 0);
            Assert.Equal(17, f.Hp);
            Assert.Equal(90, f.HpMax);
            p.Ints[0] = 3;
            s.Combat.Damage(f, 20, s.Combat.Hero);
            Assert.Equal(17, f.Hp);
            Assert.False(f.Damaged);
            s.Invulnerable = true;
            int heroHp = s.Combat.Hero.Hp;
            s.Combat.Damage(s.Combat.Hero, 20, f);
            Assert.Equal(heroHp, s.Combat.Hero.Hp);
            Assert.False(s.Combat.Hero.Damaged);
            p.Ints[0] = 0;
            s.Combat.Damage(f, 1, s.Combat.Hero);
            Assert.Equal(16, f.Hp);
        }

        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        [GameDataFact]
        public void WalkingThroughCorpseDoesNotSeparateOrMoveIt()
        {
            PlaySession s = StartEriv();
            Fighter corpse = s.Combat.Spawn("CORPSE", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X, s.Hero.Y, 0);
            corpse.Hp = 0;
            corpse.Dead = true;
            corpse.Mover.Speed = 0;
            corpse.Mover.X = s.Hero.X;
            corpse.Mover.Y = s.Hero.Y;
            float x = corpse.Mover.X, y = corpse.Mover.Y;
            // A freshly dead/loaded body already overlaps the hero: the former Think
            // path separated both even before the hero's own walking step.
            for (int i = 0; i < 60; i++)
            {
                s.Combat.Think(PlaySession.TickSeconds);
                s.Hero.Tick(PlaySession.TickSeconds, new Soulbringer.Actors.MoveInput { Forward = 1 },
                    0, s.Collision, s.Ground);
                s.Combat.AfterHero();
                Assert.Equal(x, corpse.Mover.X);
                Assert.Equal(y, corpse.Mover.Y);
            }
            Assert.True((s.Hero.X-x)*(s.Hero.X-x) + (s.Hero.Y-y)*(s.Hero.Y-y) > 64*64);
            Assert.Contains(corpse, s.Combat.Npcs); // retained for loot/recollection targeting
        }

        [GameDataFact]
        public void MovesResolveToClipsAndDamage()
        {
            PlaySession s = StartEriv();
            MeleeMove knife = s.Combat.Moves.Find(542);
            Assert.Equal("comb1", knife.Set);
            Assert.Equal("DAHR1", knife.Entry.Clip);
            Assert.Equal(118, knife.Entry.Hit);
            Assert.Equal(5, knife.Damage.Damage);
            MeleeMove ss = s.Combat.Moves.Find(587);
            Assert.Equal("ALL1", ss.Entry.Clip);
            Assert.Equal(30, ss.Damage.Damage);
            Assert.Equal(0.7f, ss.Damage.F1);
            Assert.Equal("DATM1", s.Combat.Moves.Find(588).Entry.Clip);
            Assert.Equal(114, s.Combat.Moves.Find(588).Entry.Hit);
            // knife: 542, 543 at combat 9; 544 needs 10
            List<MeleeMove> l = s.Combat.Moves.ForWeapon("knife", 9);
            Assert.Equal(2, l.Count);
            CharacterProfile wuss = s.Combat.ProfileOfPerson("ER_BRIG_2");
            Assert.Equal("Mbrigand_Wuss", wuss.Name);
            Assert.Equal(15, wuss.Numbers[2]);
            Assert.Equal("M_WKNIFE", wuss.Macro);
            Assert.Equal(30, wuss.HeldChance);
            CharacterProfile soldier = s.Combat.FindProfile("Esoldier_SwordSoldier");
            Assert.Equal(60, soldier.ArmourLevel[0]);
            Assert.Equal(0.35f, soldier.ArmourResist[0, 2]);
            Assert.Equal(40, soldier.ArmourLevel[3]);
        }

        [GameDataFact]
        public void AttackRateFollowsCombatAndSpeed()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter f = c.Spawn("RATE_TEST", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 1000, s.Hero.Y, 0);
            f.Weapon = Item.Create(s.Items.Find("longsword"), "rate", 1);
            f.Drawn = true;
            f.Set = "comb1";
            f.Speed = 70;
            Assert.Equal("SBL2", c.Moves.Find(550).Entry.Clip);
            c.Enqueue(f, 550);
            c.Think(1.0f / 60);
            Assert.NotNull(f.Current);
            // ai_obj_select_next_motion (ai 0x10055440): 0.8 + 0.25 * (ramp(combat) + ramp(speed)), ramp = (v - 10) / 60
            Assert.Equal(0.8f + 0.25f * (CombatSystem.Ramp(f.Combat) + 1), f.Anim.ActionRate, 4);
            Assert.Equal(f.Profile.Skills[1], f.Combat);
        }

        // Three queued moves play back to back, each touching the target in its Info.txt action window (DAHR1 108..134, DALL1
        // 123..146) at the clip rate 0.8 of combat and speed below 10, slowed by Speed 9 (x 0.925).
        [GameDataFact]
        public void QueuedSequencePlaysInOrderAndHitsInTheActionWindow()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 407 * (float)System.Math.Sin(s.Hero.Heading),
                s.Hero.Y + 407 * (float)System.Math.Cos(s.Hero.Heading), s.Hero.Heading + 3.14159f);
            brig.Hp = brig.HpMax = 1000;   // survives the sequence
            c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            s.Invulnerable = true;
            Assert.True(c.HeroCombo(new List<int> { 542, 543, 542 }));
            List<string> clips = new List<string>();
            List<int> hitTicks = new List<int>(), hitFrames = new List<int>();
            int startTick = -1;
            bool settled = false;
            for (int tick = 0; tick < 60 * 20 && (c.Hero.Queue.Count > 0 || c.Hero.Busy() || clips.Count == 0); tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (c.Hero.Current != null && c.Hero.Anim.Action != null && (clips.Count == 0 || c.Hero.Anim.Action.Name != clips[clips.Count - 1]))
                {
                    clips.Add(c.Hero.Anim.Action.Name);
                    startTick = tick;
                }
                if (c.Hero.Current != null && c.Hero.CurrentHit && !settled)
                {
                    hitTicks.Add(tick - startTick);
                    hitFrames.Add(c.Hero.Anim.Player.Frame());
                }
                settled = c.Hero.Current != null && c.Hero.CurrentHit;
            }
            Assert.Equal(new List<string> { "comb1/dahr1", "comb1/dall1", "comb1/dahr1" }, clips);
            Assert.Equal(3, hitTicks.Count);
            Assert.Equal(3, c.Log.FindAll(l => l.StartsWith("P 54", System.StringComparison.Ordinal) && l.Contains(" hits T ")).Count);
            // Clip frames per 1/60 s tick: 2 * rate * the 1.5x game clock (movement.md A5).
            float perTick = 2.0f * Soulbringer.Formats.Character.GaitMeasure.Rate(c.Hero.Speed,
                0.8f + 0.25f * (CombatSystem.Ramp(c.Hero.Combat) + CombatSystem.Ramp(c.Hero.Speed))) * PlaySession.GameTimeScale;
            for (int i = 0; i < 3; i++)
            {
                Assert.InRange(hitFrames[i], i == 1 ? 123 : 108, i == 1 ? 146 : 134);
                Assert.InRange(hitTicks[i], hitFrames[i] / perTick - 2, hitFrames[i] / perTick + 2);
            }
            Assert.True(brig.Hp < 1000);
        }
    

        Fighter Place(PlaySession s, string name, float dist, float angle)
        {
            float h = s.Hero.Heading + angle;
            Fighter f = s.Combat.Spawn(name, s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + dist * (float)System.Math.Sin(h),
                s.Hero.Y + dist * (float)System.Math.Cos(h), h + 3.14159f);
            f.Hp = f.HpMax = 1000;
            return f;
        }

        // Bloodmaster (actions 595..598) adds 50 armour-skipping hp against an archetype with +0x3c set: the Lightstealer's
        // armour 5000 stops the blow itself, so only the bonus lands (playtest 2026-11-03: no one could hurt him).
        [GameDataFact]
        public void BloodmasterHurtsTheLightstealer()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            CharacterProfile ls = c.FindProfile("Bvampire_Lightstealer");
            Assert.Equal(1, ls.Ints[7]);
            Assert.Equal(5000, ls.ArmourLevel[1]);
            float h = s.Hero.Heading;
            Fighter v = c.Spawn("LIGHTSTEALER", ls, s.Hero.X + 330 * (float)System.Math.Sin(h), s.Hero.Y + 330 * (float)System.Math.Cos(h), h + 3.14159f);
            v.Hp = v.HpMax = 1750;
            c.Hero.Weapon = Item.Create(s.Items.Find("bloodmaster"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            s.Invulnerable = true;
            c.SelectTarget(v);
            Assert.True(c.HeroCombo(new List<int> { 595 }));
            for (int tick = 0; tick < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Contains(c.Log, l => l.StartsWith("P 595 hits LIGHTSTEALER for 0", System.StringComparison.Ordinal));
            Assert.Equal(1750 - CombatSystem.ArchetypeBonus, v.Hp);
            Assert.Equal(-1, CombatSystem.ArchetypeBonusField(542));   // a knife move: no bonus
            Assert.Equal(9, CombatSystem.ArchetypeBonusField(0x232));
        }

        // Targets: a click selects, Left/Right cycle by bearing and wrap, a dead target is dropped.
        [GameDataFact]
        public void TargetSelectionCyclesAndClears()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter a = Place(s, "A", 300, -0.5f), b = Place(s, "B", 500, 0.5f);
            Assert.Same(a, c.SelectNearest());
            Assert.Same(b, c.CycleTarget(1));
            Assert.Same(a, c.CycleTarget(1));
            c.SelectTarget(b);
            Assert.Same(b, c.Hero.Target);
            b.Hp = 0;
            s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Null(c.Hero.Target);
        }

        // A swing lands on the first body its blade touches, target or not, and on that one only: the original's sweep
        // query stops at its first contact (ai_obj_test_path_blocked ai 0x10035ac0, hit flag 0x100a8f58) and
        // ai_obj_update_frame_sweep_hit (ai 0x10002490) latches it (+0x158) for the rest of the action window.
        // Before 2026-12-06 the rebuild struck every body in reach (Madrigal's rat siege: one cleaver cut three rats).
        [GameDataFact]
        public void SwingHitsOneBodyEvenWithTwoInReach()
        {
            Assert.Equal("A", StruckOf(true, false));
            Assert.Equal("B", StruckOf(false, true));   // each alone is in the swing's way
            string struck = StruckOf(true, true);
            Assert.True(struck == "A" || struck == "B", "exactly one body is hit: " + struck);
        }

        // Who loses hp to one knife cut (542) with A straight ahead and / or B beside him.
        string StruckOf(bool withA, bool withB)
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter a = withA ? Place(s, "A", 400, 0.0f) : null, b = withB ? Place(s, "B", 330, 0.3f) : null;
            c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            s.Invulnerable = true;
            c.SelectTarget(withA ? a : b);
            Assert.True(c.HeroCombo(new List<int> { 542 }));
            for (int tick = 0; tick < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            return (withA && a.Hp < 1000 ? "A" : "") + (withB && b.Hp < 1000 ? "B" : "");
        }

        // ai_segment_hit_query_visit_obj (ai 0x100357b0): a body whose alignment bit (+0x30 & 4, npc info +0x18) equals
        // the attacker's is skipped unless either is the hero (the "P" entry, ai_is_special_entry ai 0x10059ff0).
        [GameDataFact]
        public void OnlyTheHeroIsTouchedAcrossSides()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter bad1 = Place(s, "BAD1", 400, 0.0f), bad2 = Place(s, "BAD2", 600, 0.0f);
            Fighter good1 = Place(s, "GOOD1", 800, 0.0f), good2 = Place(s, "GOOD2", 1000, 0.0f);
            good1.Good = good2.Good = true;
            Assert.False(CombatSystem.BladeCanTouch(bad1, bad2));
            Assert.False(CombatSystem.BladeCanTouch(good1, good2));
            Assert.True(CombatSystem.BladeCanTouch(bad1, good1));
            Assert.True(CombatSystem.BladeCanTouch(good1, bad1));
            Assert.True(CombatSystem.BladeCanTouch(c.Hero, good1));
            Assert.True(CombatSystem.BladeCanTouch(c.Hero, bad1));
            Assert.True(CombatSystem.BladeCanTouch(good1, c.Hero));
            Assert.True(CombatSystem.BladeCanTouch(bad1, c.Hero));
        }

        // Playtest 2026-12-06, Madrigal's rat siege: rats cut rats and the soldiers cut each other. A brigand fighting
        // a good soldier (MeleeAttack: the nearest person of the other side) with a fellow brigand beside the soldier
        // hurts the soldier only, though its blade passes through the fellow too.
        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]   // the same fellow on the other side is struck: he is in the blade's way
        public void BladesPassThroughPersonsOfTheirOwnSide(bool fellowGood)
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            s.Invulnerable = true;
            // far from the hero (beyond the 1500 sight range); the fellow stands in front of the soldier, in the blade's way
            float h = s.Hero.Heading;
            float ox = s.Hero.X + 2600 * (float)System.Math.Sin(h), oy = s.Hero.Y + 2600 * (float)System.Math.Cos(h);
            Fighter soldier = c.Spawn("SOLDIER", c.FindProfile("Msoldier_infantry"), ox, oy, h + 3.14159f);
            Assert.True(soldier.Good);
            float sx = (float)System.Math.Cos(h), sy = -(float)System.Math.Sin(h);   // sideways
            Fighter fellow = c.Spawn("FELLOW", c.FindProfile("Mbrigand_Wuss"), ox - 150 * (float)System.Math.Sin(h) + 60 * sx, oy - 150 * (float)System.Math.Cos(h) + 60 * sy, h + 3.14159f);
            fellow.Hp = fellow.HpMax = 5000;
            Fighter brig = c.Spawn("BRIG", c.FindProfile("Mbrigand_Wuss"), ox - 380 * (float)System.Math.Sin(h), oy - 380 * (float)System.Math.Cos(h), h);
            Assert.False(brig.Good);
            brig.Hostile = true;
            brig.FightsPeople = true;   // MeleeAttack
            brig.MeleeFoe = soldier;
            fellow.Good = fellowGood;
            for (int tick = 0; tick < 60 * 20; tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.Same(soldier, c.Enemy(brig));
            }
            if (fellowGood)
            {
                Assert.Contains(c.Log, l => l.StartsWith("BRIG ", System.StringComparison.Ordinal) && l.Contains(" hits FELLOW"));
                return;
            }
            Assert.True(soldier.Damaged, "the soldier is hit");   // its armour may stop the knife's damage
            Assert.Contains(c.Log, l => l.StartsWith("BRIG ", System.StringComparison.Ordinal) && l.Contains(" hits SOLDIER"));
            Assert.Equal(fellow.HpMax, fellow.Hp);
            Assert.False(fellow.Damaged);
            Assert.DoesNotContain(c.Log, l => l.Contains(" hits FELLOW"));
        }

        // A MeleeAttack person whose foe died takes its last striker as the next one, but never a person of its own side
        // (the target tracker ai 0x1004eee0 rejects a candidate whose alignment equals the agent's).
        [GameDataFact]
        public void AStrikerOfItsOwnSideIsNeverTheNextFoe()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter rat = Place(s, "RAT", 2600, 0.0f), other = Place(s, "OTHER", 2800, 0.0f), dead = Place(s, "DEAD", 3000, 0.0f);
            Fighter soldier = Place(s, "SOLDIER", 3200, 0.0f);
            soldier.Good = dead.Good = true;
            rat.FightsPeople = true;
            rat.MeleeFoe = dead;
            dead.Hp = 0;
            Assert.Null(c.Enemy(rat));   // the foe is down: it stands until struck
            Assert.True(rat.MeleeFoeDown);
            rat.LastHitBy = other;       // struck by a fellow
            Assert.Null(c.Enemy(rat));
            rat.LastHitBy = soldier;     // struck by the other side
            Assert.Same(soldier, c.Enemy(rat));
        }

        // An attacking NPC turns to its stance heading (hero + angle.txt), keeps the combat distance and steps in with its moves.
        [GameDataFact]
        public void NpcTurnsAndKeepsItsStandoff()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            s.Invulnerable = true;
            Fighter a = Place(s, "A", 600, 0);
            a.Hostile = true;
            a.Mover.Heading += 2.0f;   // facing away
            float before = a.Mover.Heading;
            s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            // between its moves it stands at the combat distance (407 + hysteresis); each move's step carries it in
            // to about 180 and back
            float idle = -1, closest = float.MaxValue;
            for (int tick = 0; tick < 60 * 8; tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                float dd = CombatSystem.Distance(c.Hero, a);
                if (a.Current == null && a.Drawn && dd < 500)
                    idle = dd;
                if (a.Current != null)
                    closest = System.Math.Min(closest, dd);
            }
            Assert.InRange(idle, CombatSystem.CombatDistance - 10, CombatSystem.CombatDistance + CombatSystem.CombatHysteresis + CombatSystem.StandoffSlack + 25);
            Assert.InRange(closest, 2 * CombatSystem.BodyRadius, 260);
            a.Macro = null;   // no further moves: let it settle
            for (int tick = 0; tick < 60 * 6; tick++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(c.Hero.Mover.X - a.Mover.X, c.Hero.Mover.Y - a.Mover.Y) + c.StanceAngle(a);
            Assert.InRange(System.Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, a.Mover.Heading)), 0, 0.2);
        }
        // Movement input clears the attack queue and cuts off the attack that plays (B3).
        [GameDataFact]
        public void MovementInterruptsTheAttackQueue()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            s.Invulnerable = true;
            Assert.True(c.HeroCombo(new List<int> { 542, 543, 542 }));
            int tick = 0;
            for (; tick < 60 * 10 && !(c.Hero.Current != null && c.Hero.Anim.Action != null); tick++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.NotNull(c.Hero.Current);
            Assert.Equal(2, c.Hero.Queue.Count);
            float x = s.Hero.X, y = s.Hero.Y;
            Soulbringer.Actors.MoveInput walk = new Soulbringer.Actors.MoveInput();
            walk.Forward = 1;
            s.Tick(walk, new Soulbringer.Camera.CameraInput());
            Assert.Empty(c.Hero.Queue);
            Assert.Null(c.Hero.Current);
            Assert.False(c.Hero.Busy());
            for (int i = 0; i < 30; i++)
                s.Tick(walk, new Soulbringer.Camera.CameraInput());
            Assert.True(System.Math.Abs(s.Hero.X - x) + System.Math.Abs(s.Hero.Y - y) > 10);
        }

        // A queued move waits while the hero walks in to the combat distance (407), then its step carries the blow home.
        [GameDataFact]
        public void HeroStepsInForAShortMove()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            s.Invulnerable = true;
            Fighter a = Place(s, "A", 650, 0);
            c.SelectTarget(a);
            Assert.True(c.HeroCombo(new List<int> { 542 }));
            float started = -1;
            for (int tick = 0; tick < 60 * 12 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (started < 0 && c.Hero.Current != null && c.Hero.Current.Id == 542)
                    started = CombatSystem.Distance(c.Hero, a);
            }
            Assert.InRange(started, CombatSystem.CombatDistance - 10, CombatSystem.CombatDistance + CombatSystem.CombatHysteresis);
            Assert.True(a.Hp < 1000);
        }

        // Only persons of bad alignment (cinfo +0x24 == 0) are targets: Up, Left/Right and clicks skip good ones; the
        // cursor over a bad person is the attack sword (mode 2), over a good one the talk cursor (5), never the rings.
        [GameDataFact]
        public void GoodPersonsAreNotTargets()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Fighter citizen = c.Spawn("C", c.FindProfile("Mcitizen_Elric"), s.Hero.X + 200, s.Hero.Y, 0);
            Fighter brig = c.Spawn("B", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 600, s.Hero.Y, 0);
            Assert.True(citizen.Good);
            Assert.False(brig.Good);
            Assert.Same(brig, c.SelectNearest());
            Assert.Same(brig, c.CycleTarget(1));
            c.SelectTarget(citizen);
            Assert.Same(brig, c.Hero.Target);
            Soulbringer.Interaction.InteractTarget t = new Soulbringer.Interaction.InteractTarget();
            t.Kind = Soulbringer.Interaction.InteractKind.Fighter;
            t.Fighter = brig;
            Assert.Equal(Soulbringer.Interaction.CursorMode.Attack, Soulbringer.Interaction.Interactor.CursorFor(t));
            t.Fighter = citizen;
            Assert.Equal(Soulbringer.Interaction.CursorMode.Talk, Soulbringer.Interaction.Interactor.CursorFor(t));
            c.SetGoodBad("B", true);
            Assert.Null(c.Hero.Target);
            Assert.Null(c.SelectNearest());
        }
    }
}
