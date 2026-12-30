// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class NpcTerrainMovementTests
    {
        class Pillar : IGroundHeight
        {
            public float Top = 600;
            public float Width = 256;
            public float GroundHeight(float x, float y) { return x >= 1024 && x < 1024 + Width ? Top : 0; }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(256)]
        public void LargeDisplacementsCannotTunnelThroughFeatureTops(int width)
        {
            PlayerMover mover = new PlayerMover { X = 1000, Y = 1000 };
            mover.MoveBy(600, 0, null, new Pillar { Width = width });
            Assert.True(mover.X < 1024);
            Assert.Equal(0, mover.Z);
        }

        [Theory]
        [InlineData(64, true)]
        [InlineData(65, false)]
        public void OptionalStepCapUsesTheExactBoundary(int height, bool accepted)
        {
            PlayerMover mover = new PlayerMover { X = 1020, Y = 1000 };
            mover.MoveBy(8, 0, null, new Pillar { Top = height });
            Assert.Equal(accepted, mover.X >= 1024);
        }

        [Fact]
        public void StepDownStillUsesGroundWithoutInventingAFallLimit()
        {
            PlayerMover mover = new PlayerMover { X = 1025, Y = 1000, Z = 600 };
            mover.MoveBy(-8, 0, null, new Pillar());
            Assert.Equal(0, mover.Z);
        }

        [Fact]
        public void OverlapSeparationCannotPushAnNpcOntoAPillar()
        {
            PlayerMover a = new PlayerMover { X = 1023, Y = 1000 };
            PlayerMover b = new PlayerMover { X = 1000, Y = 1000 };
            PlaySession.SeparateActors(a, a.X, a.Y, b, b.X, b.Y, new Pillar());
            Assert.True(a.X < 1024);
            Assert.Equal(0, a.Z);
        }

        static LevelGround FeatureGround()
        {
            MapFile map = new MapFile { Width = 10, Height = 10, Cells = new MapCell[100] };
            for (int i = 0; i < map.Cells.Length; i++)
                map.Cells[i] = new MapCell { FeatureMask = (byte)(i % 10 == 4 ? 1 : 0) };
            MapCellFeature feature = new MapCellFeature { Shape = FeatureShape.WholeCellBlock };
            feature.VertexHeight[0] = 600;
            return new LevelGround(new LevelTerrain { Map = map, Features = new[] { feature } });
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "stemple"), LevelObjects.Load(fs, "stemple", null));
            s.Combat.Npcs.Clear();
            s.Ground = FeatureGround();
            s.Collision = new CollisionWorld();
            s.Collision.AddPolygon(new float[] { 1024, 0, 1280, 0, 1280, 2304, 1024, 2304 });
            s.Hero.X = 1500; s.Hero.Y = 1000;
            s.Combat.Hero.Hp = s.World.Hp = 30000;
            return s;
        }

        static Fighter Spawn(PlaySession s, bool mortan)
        {
            Fighter f = s.Combat.Spawn(mortan ? "BISHOP" : "TEST_MELEE",
                mortan ? s.Combat.ProfileOfPerson("BISHOP") : s.Combat.FindProfile("Mbrigand_Wuss"), 1000, 1000, (float)Math.PI / 2);
            return f;
        }

        [GameDataFact]
        public void MortanAndMeleePursuitCannotClimbAPillar()
        {
            foreach (bool mortan in new[] { true, false })
            {
                PlaySession s = Session();
                Fighter f = Spawn(s, mortan);
                f.Ai = FighterAi.Attack;
                f.Target = s.Combat.Hero;
                for (int i = 0; i < 600; i++)
                {
                    float z = f.Mover.Z;
                    s.Combat.Think(1f / 60);
                    Assert.InRange(f.Mover.Z - z, -600, f.Mover.Params.StepUp);
                    Assert.True(f.Mover.X < 1024);
                }
            }
        }

        [GameDataFact]
        public void MortanAndMeleeAttackRootMotionUsesTerrainAndObjectCollision()
        {
            foreach (bool mortan in new[] { true, false })
            foreach (bool objectWall in new[] { true, false })
            {
                PlaySession s = Session();
                Fighter f = Spawn(s, mortan);
                CollisionWorld world = s.Collision;
                if (objectWall)
                {
                    s.Ground = null;
                    world = new CollisionWorld();
                    world.AddPolygon(new float[] { 1060, 500, 1080, 500, 1080, 1500, 1060, 1500 });
                }
                // Real attack/cast clips selected from this fighter's loaded motion sets.
                ClipRef clip = null;
                float furthest = 0;
                foreach (Soulbringer.Formats.Items.ActionDef action in s.Combat.Moves.Actions.All)
                {
                    MeleeMove move = s.Combat.Moves.Find(action.Id);
                    if (move == null) continue;
                    ClipRef attack = f.Anim.Library.Resolve(move.Set, move.Entry.Clip, false);
                    if (attack == null) continue;
                    float first, side, heading;
                    WeaponReach.Root(attack, 0, out first, out side, out heading);
                    for (int frame = 1; frame < attack.FrameCount; frame++)
                    {
                        float forward;
                        WeaponReach.Root(attack, frame, out forward, out side, out heading);
                        if (forward - first > furthest)
                        {
                            furthest = forward - first;
                            clip = attack;
                        }
                    }
                }
                Assert.NotNull(clip);
                Assert.True(furthest > 8, "An actual attack must try to cross the wall");
                f.Anim.PlayAction(clip, -1, true);
                f.Anim.RootMotionClip = clip;
                f.Anim.RootFixedHeading = true;
                f.Anim.RootHeading = (float)Math.PI / 2;
                // Put a positive root displacement immediately against the obstacle.
                f.Mover.X = objectWall ? 1060 - f.Mover.Params.Radius - 1 : 1023;
                for (int i = 0; i < 600 && !f.Anim.Player.Ended; i++)
                {
                    f.Mover.Tick(1f / 60, new MoveInput(), 0, world, s.Ground);
                    f.Anim.Tick(1f / 60, f.Mover);
                    Assert.True(f.Mover.X < (objectWall ? 1060 - f.Mover.Params.Radius : 1024));
                    Assert.Equal(0, f.Mover.Z);
                }
                Assert.NotNull(clip);
            }
        }

        [GameDataFact]
        public void OptionalStepCapStillRejectsTheEncounterLevelsRaisedFeatures()
        {
            PlaySession s = Session();
            s.Ground = new LevelGround(s.Level);
            int checkedEdges = 0;
            for (int row = 1; row < s.Level.Map.Height - 2 && checkedEdges < 12; row++)
            for (int col = 1; col < s.Level.Map.Width - 2 && checkedEdges < 12; col++)
            {
                float x = col * 256, y = row * 256 + 128;
                float below = s.Ground.GroundHeight(x - 1, y);
                if (s.Ground.GroundHeight(x, y) - below <= 64) continue;
                foreach (bool mortan in new[] { true, false })
                {
                    Fighter f = Spawn(s, mortan);
                    f.Mover.X = x - 1; f.Mover.Y = y; f.Mover.Z = below;
                    // Attack steps and high-speed knockback use this same displacement entry point.
                    f.Mover.Params.StepUp = 64; // explicitly test the optional mover restriction
                    f.Mover.MoveBy(64, 0, null, s.Ground);
                    Assert.True(f.Mover.X < x);
                    Assert.InRange(f.Mover.Z - below, -10000, f.Mover.Params.StepUp);
                    s.Combat.Npcs.Remove(f);
                }
                checkedEdges++;
            }
            Assert.True(checkedEdges > 0, "stemple must exercise an actual raised feature edge");
        }

        [GameDataFact]
        public void KnockbackAndNpcMoveCCannotCrossWalls()
        {
            PlaySession s = Session();
            Fighter f = Spawn(s, true);
            f.SlideX = 500; f.SlideY = 0; f.SlideLeft = 0.4f;
            for (int i = 0; i < 60; i++) s.Combat.Think(1f / 60);
            Assert.True(f.Mover.X < 1024);
            s.Ground = null;
            s.Collision = new CollisionWorld();
            s.Collision.AddPolygon(new float[] { 1060, 500, 1080, 500, 1080, 1500, 1060, 1500 });
            f.Mover.X = 1000;
            f.SlideX = 500; f.SlideLeft = 0.4f;
            for (int i = 0; i < 60; i++) s.Combat.Think(1f / 60);
            Assert.True(f.Mover.X < 1060 - f.Mover.Params.Radius);
            s.Ground = FeatureGround();
            s.Collision = new CollisionWorld();
            s.Collision.AddPolygon(new float[] { 1024, 0, 1280, 0, 1280, 2304, 1024, 2304 });
            f.Mover.X = 1000;
            ScriptActor a = new ScriptActor { Name = "BISHOP", Fighter = f, Mover = f.Mover, Anim = f.Anim };
            a.MoveTo(1400, 1000, false, 0, null);
            a.BeginScriptNoClip();
            Assert.False(f.Mover.Params.NoClip);
            for (int i = 0; i < 180; i++)
                f.Mover.Tick(1f / 60, a.Drive(1f / 60), 0, s.Collision, s.Ground);
            Assert.True(f.Mover.X < 1024);
        }
    }
}
