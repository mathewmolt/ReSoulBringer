// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Formats.Map;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class GroundClickTests
    {
        static PlaySession Session(int cells = 24)
        {
            PlaySession s = new PlaySession();
            s.Level = new LevelTerrain();
            s.Level.Map = new MapFile();
            s.Level.Map.Width = cells; s.Level.Map.Height = cells;
            s.Level.Map.Cells = new MapCell[cells * cells];
            for (int i = 0; i < s.Level.Map.Cells.Length; i++) s.Level.Map.Cells[i] = new MapCell();
            s.Ground = new LevelGround(s.Level);
            s.Hero.X = 1024; s.Hero.Y = 1024;
            return s;
        }

        static InteractTarget Ground(float x, float y)
        {
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Ground; t.HasAimPoint = true; t.AimX = x; t.AimY = y;
            return t;
        }

        [Fact]
        public void HeldFarClickReplacesGoalEveryFrameAndReleaseKeepsGoal()
        {
            PlaySession s = Session();
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 5, false, false));
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(2048, 1536), 5.01, false, false));
            Assert.Equal(1536, s.GroundClick.Y);
            Assert.Equal(2, s.Sparkles.Active.Count);
            Assert.False(s.GroundClick.Pointer(s, false, true, Ground(2048, 1536), 5.02, false, false));
            Assert.True(s.GroundClick.Active);
        }

        [Fact]
        public void NearLatchHas150And200UnitBoundaries()
        {
            PlaySession s = Session();
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(1173, 1024), 5, false, false));
            Assert.False(s.GroundClick.Pointer(s, true, true, Ground(1223, 1024), 5.1, false, false));
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(1224, 1024), 5.2, false, false));
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(1100, 1024), 5.3, false, false));
            s.GroundClick.Pointer(s, false, true, Ground(1100, 1024), 5.4, false, false);
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(1174, 1024), 7, false, false));
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(1174, 1024), 7.1, false, false));
        }

        [Theory]
        [InlineData(false, false, false, false)]
        [InlineData(true, false, false, true)]
        [InlineData(false, true, false, true)]
        [InlineData(false, false, true, true)]
        [InlineData(true, true, true, true)]
        public void RunModifiersAreOrNotToggle(bool shift, bool caps, bool always, bool run)
        {
            PlaySession s = Session(); s.Hero.Params.AlwaysRun = always;
            s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 10, shift, caps);
            Assert.Equal(run, s.GroundClick.Run);
            MoveInput m = s.GroundClick.Input(s, 1.0f / 60);
            s.Hero.Tick(1.0f / 60, m, s.Camera.Yaw, s.Collision, s.Ground);
            Assert.Equal(run, s.Hero.Running);
        }

        [Theory]
        [InlineData(0.999, true)]
        [InlineData(1.0, false)]
        public void DoublePressThresholdIsOneRealSecond(double delay, bool run)
        {
            PlaySession s = Session();
            s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 10, false, false);
            s.GroundClick.Pointer(s, false, true, Ground(2048, 1024), 10.1, false, false);
            s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 10 + delay, false, false);
            Assert.Equal(run, s.GroundClick.Run);
        }

        [Theory]
        [InlineData(InteractKind.Item)]
        [InlineData(InteractKind.Character)]
        [InlineData(InteractKind.Fighter)]
        [InlineData(InteractKind.Object)]
        [InlineData(InteractKind.Door)]
        public void HoveredInteractionsNeverBecomeGroundOrders(InteractKind kind)
        {
            PlaySession s = Session(); InteractTarget t = Ground(2048, 1024); t.Kind = kind;
            Assert.False(s.GroundClick.Pointer(s, true, true, t, 10, false, false));
            Assert.False(s.GroundClick.Active); Assert.Empty(s.Sparkles.Active);
        }

        [Fact]
        public void UiAndArmedTargetingPreventGroundMovement()
        {
            PlaySession s = Session();
            Assert.False(s.GroundClick.Pointer(s, true, false, Ground(2048, 1024), 10, false, false));
            s.ArmedAction = new Soulbringer.Formats.Items.ActionDef();
            Assert.False(s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 11, false, false));
            Assert.False(s.GroundClick.Active);
        }

        [Fact]
        public void GoalBoundsAndBlockedGroundAreRejected()
        {
            PlaySession s = Session();
            Assert.False(s.GroundClick.Set(s, 255, 1024, false));
            Assert.False(s.GroundClick.Set(s, 23 * 256, 1024, false));
            Assert.False(s.GroundClick.Set(s, float.NaN, 1024, false));
            s.Collision.AddPolygon(new float[] { 2000, 900, 2100, 900, 2100, 1100, 2000, 1100 });
            Assert.False(s.GroundClick.Set(s, 2048, 1024, false));
            Assert.Empty(s.Sparkles.Active);
        }

        [Fact]
        public void RouteRoundsWallAndArrivesWithoutSliding()
        {
            PlaySession s = Session();
            s.Collision.AddPolygon(new float[] { 1400, 800, 1500, 800, 1500, 1200, 1400, 1200 });
            Assert.True(s.GroundClick.Set(s, 2048, 1024, false));
            Assert.True(s.GroundClick.Route.Count > 1);
            for (int i = 0; i < 1500 && s.GroundClick.Active; i++)
            {
                MoveInput m = s.GroundClick.Input(s, 0.025f);
                s.Hero.Tick(0.025f, m, s.Camera.Yaw, s.Collision, s.Ground);
                Assert.False(s.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius));
            }
            Assert.False(s.GroundClick.Active);
            Assert.InRange(Math.Abs(s.Hero.X - 2048), 0, 12);
            Assert.InRange(Math.Abs(s.Hero.Y - 1024), 0, 12);
            Assert.Equal(0, s.Hero.Speed);
        }

        [Fact]
        public void RaisedFeatureHeightFilterHas500UnitBoundary()
        {
            PlaySession s = Session();
            MapCellFeature feature = new MapCellFeature(); feature.Shape = FeatureShape.WholeCellTop;
            s.Level.Features = new MapCellFeature[] { feature };
            s.Level.Map.At(8, 4).FeatureMask = 1;
            feature.VertexHeight[0] = 499;
            Assert.True(s.GroundClick.Set(s, 2048, 1024, false));
            feature.VertexHeight[0] = 500;
            Assert.False(s.GroundClick.Set(s, 2048, 1024, false));
            // The original filter has no slope limit on unfeatured cells.
            s.Level.Map.At(8, 4).FeatureMask = 0;
            s.Level.Map.At(8, 4).Height = 600;
            Assert.True(s.GroundClick.Set(s, 2048, 1024, false));
        }

        [Fact]
        public void PickingFallsBackToGroundButKeepsTheItemHover()
        {
            PlaySession s = Session();
            Soulbringer.Maths.Vec3 origin = new Soulbringer.Maths.Vec3(2048, 1024, 1000);
            Soulbringer.Maths.Vec3 direction = new Soulbringer.Maths.Vec3(0, 0, -1);
            InteractTarget t = Interactor.Pick(s, origin, direction);
            Assert.Equal(InteractKind.Ground, t.Kind);
            Assert.Equal(2048, t.AimX); Assert.Equal(1024, t.AimY);
            WorldThingMesh item = new WorldThingMesh();
            item.Item = new Item(); item.Item.Def = new Soulbringer.Formats.Items.ItemDef();
            item.MinX = 2020; item.MaxX = 2070; item.MinY = 1000; item.MaxY = 1050;
            item.MinZ = 0; item.MaxZ = 80;
            s.ItemMeshes.Add(item);
            t = Interactor.Pick(s, origin, direction);
            Assert.Equal(InteractKind.Item, t.Kind);
            Assert.Same(item, t.Thing);
        }

        [Fact]
        public void KeyboardCancelsAndKeepsItsOwnInput()
        {
            PlaySession s = Session();
            s.GroundClick.Set(s, 2048, 1024, false);
            MoveInput keyboard = new MoveInput(); keyboard.Forward = 1;
            MoveInput result = s.GroundClick.Drive(s, keyboard, 0.025f);
            Assert.False(s.GroundClick.Active);
            Assert.Equal(1, result.Forward);
            Assert.Equal(0, result.Right);
        }

        [Fact]
        public void DisabledScriptInputRejectsAndCancelsGroundOrders()
        {
            PlaySession s = Session();
            s.GroundClick.Set(s, 2048, 1024, false);
            Soulbringer.Scripting.ScriptWorld scripts = new Soulbringer.Scripting.ScriptWorld(s);
            scripts.PlayerControl = false;
            Assert.False(s.GroundClick.Set(s, 2048, 1536, false));
            MoveInput m = s.GroundClick.Drive(s, new MoveInput(), 0.025f);
            Assert.False(s.GroundClick.Active);
            Assert.Equal(0, m.Forward); Assert.Equal(0, m.Right);
        }

        // 0x554f10 runs 0x556e60 instead of the hover update while the button is held: the press keeps the
        // cursor mode it began with. A press that cast a spell (or hit a person) must not walk on its held frames
        // once the hover below it has become ground (a corpse is pickable only while Death's Recollection is armed).
        [Theory]
        [InlineData(InteractKind.Fighter, false)]
        [InlineData(InteractKind.Item, false)]
        [InlineData(InteractKind.Ground, true)]
        [InlineData(InteractKind.None, false)]
        public void HeldPressKeepsTheCursorModeItBeganWith(InteractKind first, bool armed)
        {
            PlaySession s = Session(); s.Combat = new Soulbringer.Combat.CombatSystem();
            InteractTarget t = first == InteractKind.None ? new InteractTarget() : Ground(2048, 1024);
            t.Kind = first;
            if (armed) s.Combat.PendingSpell = new Soulbringer.Formats.Items.ActionDef();
            Assert.False(s.GroundClick.Pointer(s, true, true, t, 10, false, false));
            s.Combat.PendingSpell = null;   // the click cast it
            bool moved = s.GroundClick.Pointer(s, true, true, Ground(2048, 1536), 10.02, false, false);
            Assert.Equal(first == InteractKind.None, moved);   // a press that began on nothing still walks
            s.GroundClick.Pointer(s, false, true, Ground(2048, 1536), 10.1, false, false);
            Assert.True(s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 12, false, false));
        }

        [Fact]
        public void PendingSpellAndRangedTargetingBlockGroundOrders()
        {
            PlaySession s = Session(); s.Combat = new Soulbringer.Combat.CombatSystem();
            s.Combat.PendingSpell = new Soulbringer.Formats.Items.ActionDef();
            Assert.False(s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 10, false, false));
            s.Combat.PendingSpell = null;
            s.Combat.PendingRanged = new Soulbringer.Formats.Items.ActionDef();
            Assert.False(s.GroundClick.Pointer(s, true, true, Ground(2048, 1024), 11, false, false));
            Assert.False(s.GroundClick.Active);
        }

        [Fact]
        public void CollisionRejectsWholeStepAndUnreachableReplanStops()
        {
            PlaySession s = Session(); s.GroundClick.Set(s, 2048, 1024, false);
            s.Hero.Heading = (float)Math.PI / 2; s.Hero.Speed = 273;
            s.Collision.AddPolygon(new float[] { 1060, 0, 1100, 0, 1100, 6000, 1060, 6000 });
            MoveInput m = new MoveInput(); m.Right = 1; m.Forward = -0.1f; m.RejectCollision = true;
            s.Hero.Tick(0.1f, m, 0, s.Collision, s.Ground);
            Assert.Equal(1024, s.Hero.X); Assert.Equal(1024, s.Hero.Y);
            Assert.True(s.Hero.Blocked);
            // A newly closed obstacle encloses the destination and all nearby candidate nodes.
            s.Collision.AddPolygon(new float[] { 1600, 600, 2500, 600, 2500, 1500, 1600, 1500 });
            s.GroundClick.Input(s, 0.025f);
            Assert.False(s.GroundClick.Active); Assert.Equal(0, s.Hero.Speed);
        }

        [Fact]
        public void StarUsesOriginalLocationAndLifetime()
        {
            PlaySession s = Session(); s.GroundClick.Set(s, 2048, 1024, false);
            Sparkle star = Assert.Single(s.Sparkles.Active);
            Assert.Equal(2048, star.X); Assert.Equal(1024, star.Y); Assert.Equal(16, star.Height);
            Assert.InRange(star.Variant, 0, 2);
            s.Sparkles.Advance(34.9); Assert.Single(s.Sparkles.Active);
            s.Sparkles.Advance(0.2); Assert.Empty(s.Sparkles.Active);
        }

        // A goal near the hero, at any bearing (including behind), must be reached in bounded time at any frame
        // rate; a fixed turn rate with full forward speed used to orbit goals inside the turning circle.
        [Theory]
        [InlineData(1.0f / 60, false)]
        [InlineData(1.0f / 30, false)]
        [InlineData(1.0f / 144, false)]
        [InlineData(1.0f / 15, false)]
        [InlineData(1.0f / 60, true)]
        [InlineData(1.0f / 30, true)]
        [InlineData(1.0f / 144, true)]
        [InlineData(1.0f / 15, true)]
        public void CloseGoalsAtAnyAngleArriveWithoutOrbiting(float dt, bool run)
        {
            foreach (float origin in new[] { 1024f, 20000f })   // 20000: float steps there are ~0.002 units
                foreach (float dist in new[] { 12f, 20f, 30f, 45f, 60f, 90f, 140f })
                    for (int a = 0; a < 24; a++)
                        foreach (float startSpeed in new[] { 0f, 1f })
                        {
                            PlaySession s = Session(origin > 5000 ? 90 : 24);
                            s.Hero.X = origin; s.Hero.Y = origin;
                            s.Hero.Heading = 0.9422978f;
                            s.Hero.Speed = startSpeed * (run ? s.Hero.Params.RunSpeed : s.Hero.Params.WalkSpeed);
                            double ang = a * Math.PI / 12;
                            float gx = origin + (float)Math.Sin(ang) * dist, gy = origin + (float)Math.Cos(ang) * dist;
                            Assert.True(s.GroundClick.Set(s, gx, gy, run));
                            int ticks = 0;
                            while (s.GroundClick.Active && ticks < (int)(3.0f / dt))
                            {
                                MoveInput m = s.GroundClick.Drive(s, new MoveInput(), dt);
                                s.Hero.Tick(dt, m, s.Camera.Yaw, s.Collision, s.Ground);
                                ticks++;
                            }
                            string what = $"origin {origin} dist {dist} angle {a * 15} dt {dt} run {run} v0 {startSpeed}";
                            Assert.False(s.GroundClick.Active, "orbit: " + what);
                            Assert.True(s.GroundClick.Arrived, "cancelled, not arrived: " + what);
                            float ex = s.GroundClick.X - s.Hero.X, ey = s.GroundClick.Y - s.Hero.Y;
                            Assert.True(Math.Sqrt(ex * ex + ey * ey) <= s.GroundClick.ArrivedTolerance + 0.01,
                                $"stopped {Math.Sqrt(ex * ex + ey * ey)} away: " + what);
                        }
        }

        // A sub-resolution step at large coordinates is no movement, not a wall (found in review).
        [Fact]
        public void SubResolutionStepAtLargeCoordinatesIsNotABlock()
        {
            PlaySession s = Session(90);
            s.Hero.X = 20000; s.Hero.Y = 20000;
            s.Hero.MoveBy(0.00087f, 0.00087f, s.Collision, s.Ground, true);
            Assert.False(s.Hero.Blocked);
        }
    }
}
