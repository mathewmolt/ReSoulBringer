// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;

namespace Soulbringer.Tests
{
    public class SpiderTests
    {
        [Fact]
        public void ProceduralMotionsUseOriginalDurationsAndGeometry()
        {
            ClipRef walk = SpiderMotion.Create("step"), die = SpiderMotion.Create("fall1"), bite = SpiderMotion.Create("bite");
            Assert.Equal(61, walk.Clip.PointCount);
            Assert.Equal(42, walk.FrameCount);
            Assert.Equal(48, die.FrameCount);
            Assert.Equal(96, bite.FrameCount);
            float[] p = new float[61 * 3];
            AnimationPlayer.SampleRaw(walk, 0, p);
            Assert.Equal(40, p[0]); Assert.Equal(50, p[1]); Assert.Equal(0, p[2]);
            Assert.Equal(-80, p[9]); Assert.Equal(50, p[10]);
            Assert.Equal(33, p[15]); Assert.Equal(50, p[16]); Assert.Equal(-17, p[17]);
            Assert.Equal(33, p[51]); Assert.Equal(50, p[52]); Assert.Equal(17, p[53]);
            Assert.Equal(2304, p[7 * 3 + 1]);
            // 300-distance gate, first half then second half (ai_ramp_parity_half 0x10046000).
            Assert.Equal(300, walk.FootTravel(0, 21)); Assert.Equal(0, walk.FootTravel(1, 21));
            Assert.True(walk.FootTravel(1, 41) > 280);
            Assert.NotEqual(walk.Clip.Points[29 * 3], walk.Clip.Points[(10 * 61 + 29) * 3]);
            Assert.NotEqual(die.Clip.Points[6 * 3 + 1], die.Clip.Points[(40 * 61 + 6) * 3 + 1]);
            for (int i = 0; i < bite.Clip.Root.Length; i++) Assert.Equal(0, bite.Clip.Root[i]);
            Assert.Equal(0.42f, CombatSystem.SpiderAttackRate(9), 5);
            Assert.Equal(1.1f, CombatSystem.SpiderAttackRate(1000), 5);
        }

        [GameDataFact]
        public void EverySpiderModelUsesAllEightLegsAndProceduralGalleryClips()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string[] dirs = { "levels/eriv/ER1/Spider", "levels/efens/EF1/SpiderRed2", "levels/hadesrim/RH1/Spiderdeth2" };
            CharacterTypes types = new CharacterTypes(fs);
            Assert.Equal("spider", types.Name("Spider", -1));
            Assert.Equal("spider", types.Name("SPIDERRED2", -1));
            Assert.Equal("male", types.Name("Spider", 0)); // explicit override wins
            foreach (string dir in dirs)
            {
                GalleryCharacter c = GalleryCharacter.Load(fs, dir);
                Assert.Equal("spider", c.Type);
                Assert.Equal(61, c.Skeleton.PointCount);
                Assert.Equal(26, c.DrawableParts);
                Assert.Empty(c.Asset.MissingPages);
                Assert.Contains("NORM/bite", c.Clips);
                foreach (string clip in c.Clips)
                {
                    GalleryAnimator a = new GalleryAnimator(fs, c.Type, c.Skeleton, clip);
                    a.Advance(0.1f);
                    Vec3[] points = a.Points();
                    Assert.Equal(61, points.Length);
                    foreach (Vec3 p in points)
                        Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z));
                }
            }
        }

        [GameDataFact]
        public void DossiersCoverAllNineteenSpiderPersonsAcrossSixLevels()
        {
            Soulbringer.WorldData.DossierBuilder b = new Soulbringer.WorldData.DossierBuilder(GameFileSystem.FromEnvironment(), "english");
            string[] levels = { "eriv", "ravint1", "msewer", "voc1", "efens", "hadesrim" };
            int[] counts = { 1, 4, 1, 2, 4, 8 };
            System.Collections.Generic.HashSet<string> persons = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < levels.Length; i++)
            {
                Soulbringer.WorldData.LevelDossier d = b.BuildLevel(Soulbringer.Formats.Level.MapsDat.FindByDirectory(b.Maps, levels[i]));
                int count = 0;
                foreach (Soulbringer.WorldData.NpcDossier n in d.Npcs)
                {
                    if (n.Profile == null || n.Profile.IndexOf("spider", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    count++;
                    persons.Add(n.Id);
                    Assert.NotEmpty(n.Placements);
                    Assert.Equal(i == 4 ? 100 : i == 5 ? 200 : 30, n.Hp);
                }
                Assert.Equal(counts[i], count);
            }
            Assert.Equal(19, persons.Count); // ER_SPIDER_2 reappears in Madrigal's sewer
        }

        [GameDataFact]
        public void SwampAndDeathSpidersKeepTheirStatsAndDifferentMissiles()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts);
            s.Combat.Npcs.Clear();
            string[] names = { "EF_SPIDER_1", "HR_SPIDER_1" };
            string[] profiles = { "Sspider_swamp", "Sspider_death" };
            int[] hp = { 100, 200 }, speed = { 10, 25 }, damage = { 25, 50 };
            for (int k = 0; k < 2; k++)
            {
                // the default arrival point moved (original arrival calculation); use a clear side
                float ox = 300, oy = 0;
                foreach (var (ax, ay) in new[] { (300f, 0f), (-300f, 0f), (0f, 300f), (0f, -300f) })
                    if (!s.Collision.Overlaps(s.Hero.X + ax, s.Hero.Y + ay, 40) &&
                        Soulbringer.Physics.PathPlanner.Clear(s.Collision, s.Hero.X, s.Hero.Y, s.Hero.X + ax, s.Hero.Y + ay, 20))
                    { ox = ax; oy = ay; break; }
                Fighter f = s.Combat.Spawn(names[k], s.Combat.FindProfile(profiles[k]), s.Hero.X + ox, s.Hero.Y + oy, 0);
                Assert.Equal(hp[k], f.Hp); Assert.Equal(speed[k], f.Speed);
                Assert.Null(f.Weapon); Assert.Null(f.Macro); Assert.Empty(f.Carried);
                Assert.True(s.Combat.SpiderBite(f, false));
                for (int i = 0; i < 22; i++) s.Combat.Think(1 / (120 * f.Anim.ActionRate));
                Assert.Single(s.Combat.MagicProjectiles);
                Assert.Equal(damage[k], s.Combat.MagicProjectiles[0].NaturalDamage);
                s.Combat.MagicProjectiles.Clear(); s.Combat.Npcs.Clear();
            }
        }

        [Fact]
        public void GooArtAndImpactLifetimeMatchOriginalDescriptors()
        {
            Soulbringer.Magic.SpiderEffect.Art(10, out int page, out int x, out int y, out int w, out int h, out float size);
            Assert.Equal(88, page); Assert.Equal(96, x); Assert.Equal(64, y);
            Assert.Equal(32, w); Assert.Equal(32, h); Assert.Equal(50, size);
            Soulbringer.Magic.SpiderEffect ring = new Soulbringer.Magic.SpiderEffect();
            ring.Vx = 50;
            Assert.False(ring.Step(12));
            Assert.Equal(600, ring.X); Assert.Equal(8, ring.Size);
            Assert.True(ring.Step(1));
            Soulbringer.Magic.SpiderEffect decal = new Soulbringer.Magic.SpiderEffect();
            decal.Decal = true; decal.Size = 75;
            Assert.False(decal.Step(49));
            Assert.True(decal.Size > 75);
        }

        [GameDataFact]
        public void SewerAggressionSurvivesControllerReplayAndPursuesWithoutManualBite()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts);
            Fighter f = s.Combat.Find("ER_SPIDER_2");
            ControlRecord record = f.Actor.SaveControl();
            Assert.NotNull(record);
            f.SpiderAggressive = false; f.Hostile = false; f.Ai = FighterAi.Wander;
            scripts.RestoreControl(f, record);
            Assert.True(f.SpiderAggressive); Assert.True(f.Hostile);
            s.Teleport(f.Mover.X + 1200, f.Mover.Y, 0);
            s.Ground = null;
            s.Collision = new Soulbringer.Physics.CollisionWorld();
            float fx = f.Mover.X, fy = f.Mover.Y;
            s.Collision.AddPolygon(new float[] { fx+450, fy-200, fx+650, fy-200, fx+650, fy+200, fx+450, fy+200 });
            s.Combat.Npcs.Clear(); s.Combat.Npcs.Add(f);
            float start = f.Mover.X;
            for (int i = 0; i < 2000 && s.Combat.MagicProjectiles.Count == 0; i++) s.Combat.Think(1f / 120);
            Assert.True(f.Mover.X > start);
            Assert.True(s.Combat.MagicProjectiles.Count > 0, $"spider {f.Mover.X},{f.Mover.Y}, hero {s.Hero.X},{s.Hero.Y}, state {f.Ai}, action {f.Anim.Action?.Name}, speed {f.Mover.Speed}");
            Assert.Equal(10, s.Combat.MagicProjectiles[0].NaturalDamage);
            Assert.Contains(s.Sounds, delegate(Soulbringer.Play.SoundRequest sound) { return sound.Index == 639; });
        }

        [GameDataFact]
        public void GooHitDamagesHeroOnceAndCreatesRingAndSplatWithoutPoisonTimer()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts);
            Fighter f = s.Combat.Find("ER_SPIDER_2");
            s.Combat.BypassArmour = true;
            int hp = s.World.Hp;
            Soulbringer.Magic.MagicProjectile p = new Soulbringer.Magic.MagicProjectile();
            p.Owner = f; p.NaturalDamage = 10; p.X = s.Hero.X; p.Y = s.Hero.Y;
            p.Height = s.Ground.GroundHeight(p.X, p.Y) + 100;
            s.Combat.MagicProjectiles.Add(p);
            s.Combat.Think(1f / 120);
            Assert.Equal(hp - 10, s.World.Hp);
            Assert.Empty(s.Combat.MagicProjectiles);
            Assert.Equal(33, s.Combat.SpiderEffects.Count);
            Assert.True(s.Combat.SpiderEffects[0].Decal);
            Assert.Empty(s.World.Player.Stats.Modifiers);
        }

        class Slope : Soulbringer.World.IGroundHeight
        {
            public float GroundHeight(float x, float y) { return x * 0.2f; }
        }

        [GameDataFact]
        public void SpiderGroundFitUsesEightFootReferencesAnd140UnitLimit()
        {
            HeroAnimator a = new HeroAnimator(new MotionLibrary(GameFileSystem.FromEnvironment(), "spider"));
            a.Pose(100, 100, 0, null);
            Vec3[] flat = (Vec3[])a.World.Clone();
            Slope ground = new Slope();
            a.Pose(100, 100, 0, ground);
            for (int g = 0; g < 8; g++)
            {
                int toe = 45 + g * 2, knee = 29 + g * 2;
                float d = Math.Max(-140, Math.Min(140, ground.GroundHeight(flat[toe].X, flat[toe].Z) - 20));
                Assert.Equal(flat[toe].Y + 20 + d, a.World[toe].Y, 3);
                Assert.Equal(flat[knee].Y + 20 + d * 0.5f, a.World[knee].Y, 3);
            }
            Assert.Equal(flat[0].Y + 20, a.World[0].Y);
        }

        [GameDataFact]
        public void ErivRetreatAndHadesFreezeRemainScriptControlled()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts);
            Fighter f = s.Combat.Find("ER_SPIDER_2");
            scripts.Engine.ExecuteNow("FreezeC ER_SPIDER_2");
            float x = f.Mover.X, time = f.Anim.Player.Time;
            s.Combat.Think(1);
            Assert.Equal(x, f.Mover.X); Assert.Equal(time, f.Anim.Player.Time);
            scripts.Engine.ExecuteNow("UnFreezeC ER_SPIDER_2");
            Assert.False(f.Frozen);
            s = PersonControlTests.Enter("eriv", out scripts);
            f = s.Combat.Find("ER_SPIDER_2");
            Assert.NotNull(f);
            Assert.False(f.SpiderAggressive);
            Assert.False(f.Hostile);
            scripts.Engine.ExecuteNow("MoveC ER_SPIDER_2 pE3_SPIDER_RUN");
            Assert.Equal(ScriptTask.Move, f.Actor.Task);
            Assert.False(f.SpiderAggressive);
            Assert.True(f.Anim.Library.IsSpider);
        }

        [GameDataFact]
        public void SewerScriptEnablesWeaponlessProjectileAttackAtFrame20()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("msewer", out scripts);
            Fighter f = s.Combat.Find("ER_SPIDER_2");
            Assert.NotNull(f);
            Assert.True(f.SpiderAggressive);
            Assert.Equal(30, f.Hp);
            Assert.Equal(10, f.Speed);
            Assert.Equal(10, f.Strength);
            Assert.Null(f.Weapon);
            Assert.Empty(f.Carried);
            Assert.True(f.Anim.Library.IsSpider);
            s.Teleport(f.Mover.X + 250, f.Mover.Y, 0);
            Assert.True(s.Combat.SpiderBite(f, false));
            f.Anim.Tick(19 / (120 * f.Anim.ActionRate), f.Mover);
            Assert.False(f.Anim.HitThisTick);
            f.Anim.Tick(2 / (120 * f.Anim.ActionRate), f.Mover);
            Assert.True(f.Anim.HitThisTick);
            Assert.Equal(61, f.Anim.World.Length);
            f.Anim.Pose(f.Mover.X, f.Mover.Y, 0, s.Ground);
            // The normal tick consumes the event and launches one lobbed missile, without a weapon/macro.
            f.Anim.Action = null;
            s.Combat.SpiderBite(f, false);
            for (int i = 0; i < 22; i++) s.Combat.Think(1 / (120 * f.Anim.ActionRate));
            Assert.Single(s.Combat.MagicProjectiles);
            Assert.Equal(10, s.Combat.MagicProjectiles[0].NaturalDamage);
            Assert.Equal(-2, s.Combat.MagicProjectiles[0].Gravity);
            s.Combat.Damage(f, 10000, s.Combat.Hero);
            Assert.True(f.Dead);
            Assert.Equal("norm/fall1", f.Anim.Action.Name);
            Assert.Equal(61, f.Anim.Action.Clip.PointCount);
        }
    }
}
