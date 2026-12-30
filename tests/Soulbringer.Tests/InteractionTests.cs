// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/interaction.md: doors, tele.dat exits, picking, wheel zoom.
    public class InteractionTests
    {
        static Door MakeDoor(DoorState state)
        {
            Door d = new Door();
            d.Name = "d";
            d.State = state;
            d.Speed = 0.03f;
            d.Progress = Door.ProgressOf(state);
            DoorPart p = new DoorPart();
            p.PoseA = new int[] { 100, 0, 200 };
            p.PoseB = new int[] { 100, 0, 200 };
            p.AngleA = 4.71189f;
            p.AngleB = 3.14126f;
            d.Parts = new DoorPart[] { p };
            d.Placements = new int[] { 0 };
            return d;
        }

        [Fact]
        public void ClosedDoorOpensOverAboutThirtyFourTicks()
        {
            Door d = MakeDoor(DoorState.Closed);
            Assert.Equal(1.0f, d.Progress);
            Assert.Equal(DoorResult.Opening, DoorSet.Activate(d, false));
            Assert.Equal(DoorState.Opening, d.State);
            int ticks = 0;
            while (d.State == DoorState.Opening && ticks < 100)
            {
                d.Update(1.0);
                ticks++;
            }
            // 0.03 per 30 ms tick: 1/0.03 = 33.3 -> open after the 34th tick, progress clamped to 0.
            Assert.Equal(34, ticks);
            Assert.Equal(DoorState.Open, d.State);
            Assert.Equal(0.0f, d.Progress);
        }

        [Fact]
        public void LockedDoorStaysLocked()
        {
            Door d = MakeDoor(DoorState.Locked);
            Assert.Equal(DoorResult.Locked, DoorSet.Activate(d, false));
            Assert.Equal(DoorState.Locked, d.State);
        }

        [Fact]
        public void FlaggedOpenDoorSkipsOriginalOccupancyCheck()
        {
            Door d = MakeDoor(DoorState.Open);
            d.Flags = Door.NoAnimationFlag;
            Assert.Equal(DoorResult.Closing, DoorSet.Activate(d, true));
            for (int i = 0; i < 40; i++)
                d.Update(1.0);
            Assert.Equal(DoorState.Closed, d.State);
            Assert.Equal(1.0f, d.Progress);
        }

        [Fact]
        public void PosedPartSwingsTheShortWayFromBToA()
        {
            Door d = MakeDoor(DoorState.Closed);
            ObjectPlacement saved = new ObjectPlacement();
            saved.ScaleX = saved.ScaleY = saved.ScaleZ = 1;
            Assert.Equal(4.71189f, d.PosedPart(saved, 0).Angle, 4);
            d.Progress = 0;
            Assert.Equal(3.14126f, d.PosedPart(saved, 0).Angle, 4);
            d.Progress = 0.5f;
            Assert.Equal((4.71189f + 3.14126f) / 2, d.PosedPart(saved, 0).Angle, 4);
            Assert.Equal(100, d.PosedPart(saved, 0).X);
            Assert.Equal(200, d.PosedPart(saved, 0).Y);
        }

        static PointRecord Rec(int x, int y, float angle, int w, int h, string msg)
        {
            PointRecord r = new PointRecord();
            r.X = x; r.Y = y; r.Angle = angle; r.W = w; r.H = h; r.Name = "P"; r.Message = msg;
            return r;
        }

        [Fact]
        public void ExitTriggerIsTheHalfTheAngleSelectsAndArrivalIsOutsideIt()
        {
            // eriv ER_NORTH_ARCH -> faith; faith FS_EAST_ARCH -> eriv (tele.dat).
            PointRecord er = Rec(8704, 20736, 1.570630f, 256, 768, "t_FS_EAST_ARCH");
            int x0, y0, x1, y1, ax, ay;
            Assert.True(TelePoints.TriggerRect(er, out x0, out y0, out x1, out y1));
            Assert.Equal(8704, x0);
            Assert.Equal(8832, x1);
            Assert.Equal(20736, y0);
            Assert.Equal(21504, y1);
            PointRecord fs = Rec(20480, 22016, 4.711890f, 256, 768, "t_ER_NORTH_ARCH");
            Assert.True(TelePoints.TriggerRect(fs, out x0, out y0, out x1, out y1));
            Assert.Equal(20608, x0);
            Assert.Equal(20736, x1);
            TelePoints.ArrivalPoint(fs, out ax, out ay);
            Assert.Equal(20544, ax);
            Assert.Equal(22400, ay);
            Assert.Null(TelePoints.TriggerAt(new List<PointRecord> { fs }, ax, ay));
            Assert.NotNull(TelePoints.TriggerAt(new List<PointRecord> { fs }, 20700, 22400));
            TelePoints.ArrivalPoint(er, out ax, out ay);
            Assert.Equal(8896, ax);   // east of the gates, inside Eastern River
            Assert.Null(TelePoints.TriggerAt(new List<PointRecord> { er }, ax, ay));
            // Records without m_/t_ never fire.
            Assert.Null(TelePoints.TriggerAt(new List<PointRecord> { Rec(0, 0, 0, 256, 256, "NULL") }, 10, 10));
        }

        [Fact]
        public void RayHitsTriangleAndCylinder()
        {
            Vec3 o = new Vec3(0, 0, 100), d = new Vec3(1, 0, 0);
            float t = Picking.RayTriangle(o, d, new Vec3(50, -10, 0), new Vec3(50, 10, 0), new Vec3(50, 0, 200));
            Assert.Equal(50, t, 3);
            Assert.Equal(float.MaxValue, Picking.RayTriangle(o, new Vec3(-1, 0, 0), new Vec3(50, -10, 0), new Vec3(50, 10, 0), new Vec3(50, 0, 200)));
            Assert.Equal(70, Picking.RayCylinder(o, d, 100, 0, 30, 0, 200), 3);
            Assert.Equal(float.MaxValue, Picking.RayCylinder(o, d, 100, 0, 30, 150, 200));
        }

        [Fact]
        public void WheelZoomStepsToTheZKeyZoom()
        {
            FollowCamera c = new FollowCamera();
            Assert.Equal(1.0f, c.ZoomGoal(false));
            c.StepZoom(1);
            Assert.Equal(0.875f, c.ZoomGoal(false), 4);
            c.StepZoom(10);
            Assert.Equal(CameraSettings.ZoomedFactor, c.ZoomGoal(false));
            c.StepZoom(-10);
            Assert.Equal(1.0f, c.ZoomGoal(false));
            Assert.Equal(CameraSettings.ZoomedFactor, c.ZoomGoal(true));
        }

        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        [GameDataFact]
        public void ErivDoorsBindAndTheFaithGateOpensWithE()
        {
            PlaySession s = StartEriv();
            Assert.Equal(4, s.Doors.Doors.Count);
            Door gate = s.Doors.Find("deriv_faith");
            Assert.NotNull(gate);
            Assert.Equal(DoorState.Closed, gate.State);
            // East of the gates, facing them (west).
            s.Teleport(8930, 21120, 4.71189f);
            InteractTarget t = Interactor.Nearest(s);
            Assert.Equal(InteractKind.Door, t.Kind);
            Assert.Same(gate, t.Door);
            // Closed, the gates block the way west.
            Assert.True(s.Collision.Overlaps(8840, 21120, s.Hero.Params.Radius) || OverlapsDoors(s, 8840, 21120));
            Interactor.Activate(s, t);
            Assert.Equal(DoorState.Opening, gate.State);
            for (int i = 0; i < 60; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
            Assert.Equal(DoorState.Open, gate.State);
            Assert.False(OverlapsDoors(s, 8840, 21120));
        }

        static bool OverlapsDoors(PlaySession s, float x, float y)
        {
            float px = x, py = y;
            return s.Collision.Extra.PushOut(ref px, ref py, s.Hero.Params.Radius);
        }

        [GameDataFact]
        public void CursorRayPicksTheGate()
        {
            PlaySession s = StartEriv();
            s.Teleport(9150, 21120, 4.71189f);
            Door gate = s.Doors.Find("deriv_faith");
            DoorPartMesh m = null;
            foreach (DoorPartMesh pm in s.DoorMeshes)
            {
                if (pm.Door == gate)
                    m = pm;
            }
            Vec3 aim = new Vec3((m.MinX + m.MaxX) / 2, (m.MinY + m.MaxY) / 2, (m.MinZ + m.MaxZ) / 2);
            Vec3 eye = s.Camera.Eye;
            float dx = aim.X - eye.X, dy = aim.Y - eye.Y, dz = aim.Z - eye.Z;
            float l = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            InteractTarget t = Interactor.Pick(s, eye, new Vec3(dx / l, dy / l, dz / l));
            Assert.Equal(InteractKind.Door, t.Kind);
            Assert.Same(gate, t.Door);
        }

        [GameDataFact]
        public void WalkingThroughTheOpenGateRequestsFaith()
        {
            PlaySession s = StartEriv();
            s.Doors.Find("deriv_faith").State = DoorState.Open;
            s.Doors.Find("deriv_faith").Progress = 0;
            s.Teleport(8800, 21120, 4.71189f);
            s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
            Assert.Equal("faith", s.PendingLevel);
            Assert.Equal("FS_EAST_ARCH", s.PendingPoint);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null), s.PendingPoint);
            Assert.Equal("faith", s.Level.Directory);
            Assert.Null(s.PendingLevel);
            // Arrival a quarter into FS_EAST_ARCH, facing west into Madrigal, outside its own trigger half.
            Assert.Equal(20544, s.Hero.X, 0);
            Assert.Equal(22400, s.Hero.Y, 0);
            s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
            Assert.Null(s.PendingLevel);
            // The original settles the camera 36 degrees off the hero's front (gfx_camera_place_near_player_random_side
            // 0x450f04); numpad 2 puts it behind, then held W walks west into Madrigal.
            Assert.Equal((float)Math.PI, Math.Abs(PlayerMover.AngleDiff(s.Camera.Yaw, s.Hero.Heading)), 3); // NF-029: straight behind the hero
            for (int i = 0; i < 60; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput { Behind = true });
            Assert.Equal(0, PlayerMover.AngleDiff(s.Camera.Yaw, PlaySession.YawBehind(s.Hero.Heading)), 2);
            Soulbringer.Actors.MoveInput w = new Soulbringer.Actors.MoveInput();
            w.Forward = 1;
            float x0 = s.Hero.X;
            for (int i = 0; i < 120; i++)
                s.Tick(w, new CameraInput());
            Assert.True(s.Hero.X < x0 - 200, "hero x " + s.Hero.X);
            Assert.Null(s.PendingLevel);
        }

        // An arrival point pushed into a trigger (or a teleport landing in one) does not fire until the hero has
        // stood outside every trigger once.
        [GameDataFact]
        public void ArrivalInsideATriggerDoesNotBounceBack()
        {
            PlaySession s = StartEriv();
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null), "ER_NORTH_ARCH");
            s.Doors.Find("deriv_faith").State = DoorState.Open;
            s.Doors.Find("deriv_faith").Progress = 0;
            s.Hero.X = 8800;   // in the exit's live (west) half, as if collision had pushed the hero there
            s.Hero.Y = 21120;
            s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
            Assert.Null(s.PendingLevel);
        }
    
        // Every door part of every shipped level binds to exactly one placement, no placement belongs to two
        // parts, and the static object mesh leaves all of them out (the deriv_faith "closed copy" bug: the host's
        // first object mesh still held the door parts).
        [GameDataFact]
        public void EveryDoorPartBindsOnceAndIsNotDrawnStatically()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int levels = 0, parts = 0;
            List<string> problems = new List<string>();
            foreach (MapsDatEntry e in MapsDat.Parse(fs.ReadAllText("data/maps.dat")))
            {
                if (!fs.Exists("levels/" + e.Directory + "/doors.dat"))
                    continue;
                LevelTerrain level = LevelLoader.Load(fs, e.Directory);
                LevelObjects objects = LevelObjects.Load(fs, e.Directory, null);
                levels++;
                PlaySession s = new PlaySession();
                s.Files = fs;
                s.EnterLevel(level, objects, null);
                int records = 0;
                foreach (DoorRecord r in objects.Doors)
                {
                    if (string.Equals(r.Level, e.Directory, StringComparison.OrdinalIgnoreCase))
                        records++;
                }
                if (records != s.Doors.Doors.Count)
                    problems.Add(e.Directory + ": " + (records - s.Doors.Doors.Count) + " door(s) unbound");
                Dictionary<int, string> owner = new Dictionary<int, string>();
                foreach (Door d in s.Doors.Doors)
                {
                    for (int k = 0; k < d.Placements.Length; k++)
                    {
                        parts++;
                        string other;
                        if (owner.TryGetValue(d.Placements[k], out other))
                            problems.Add(e.Directory + ": placement " + d.Placements[k] + " bound by " + other + " and " + d.Name);
                        owner[d.Placements[k]] = d.Name + "." + k;
                    }
                }
                // Region 5 shows every placement: static + door parts + movable carts add up once each.
                ObjectMesh all = ObjectMeshBuilder.Build(level, objects, s.Models, 5);
                ObjectMesh statics = s.BuildStaticObjects(5);
                int carts = 0;
                foreach (Soulbringer.World.MineCart cart in s.World.MineCarts.Carts)
                {
                    if (cart.Pose == null) continue;
                    Assert.False(s.Doors.IsDoorPart[cart.Placement]);
                    Assert.True(s.World.MineCarts.IsCart[cart.Placement]);
                    if (s.Models.Get(objects.ModelName(cart.Pose.ModelIndex)) != null) carts++;
                }
                if (statics.Placed + s.DoorMeshes.Count + carts != all.Placed)
                    problems.Add(e.Directory + ": " + all.Placed + " placements drawn, static " + statics.Placed + " + doors " + s.DoorMeshes.Count + " + carts " + carts);
            }
            Assert.True(levels > 0);
            Assert.True(parts > 0);
            Assert.True(problems.Count == 0, levels + " levels, " + parts + " parts: " + string.Join("; ", problems));
        }
}
}
