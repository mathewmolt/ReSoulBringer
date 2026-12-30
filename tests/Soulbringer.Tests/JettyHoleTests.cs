// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Save;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-019 (docs/original-bug-fixes.md): Thardolin's gangway from the jetty to the moored ship runs north along
    // column 47 between two drail rails at x 12032 and x 12288. hcoll.dat leaves the bare sea cell (48,105) east of
    // the gangway's top open, so the hero walks through the east rail and drops from the walkway (1728) to the sea
    // floor (1104). The rebuild blocks that one cell at run time.
    public class JettyHoleTests
    {
        const int CellX = 48, CellY = 105;            // x 12288..12543, y 26880..27135
        const float GangwayX = 12160, GangwayY = 26950;
        const float Walkway = 1728, SeaFloor = 1104;
        const float RailX = 12288;                   // the east rail (thard placement 224, drail) and the cell's west edge

        static void Walk(PlaySession s, float dx, float dy, int steps)
        {
            for (int i = 0; i < steps; i++)
                s.Hero.MoveBy(dx, dy, s.Collision, s.Ground);
        }

        static void Place(PlaySession s, float x, float y)
        {
            s.Hero.X = x;
            s.Hero.Y = y;
            s.Hero.Z = s.Ground.GroundHeight(x, y);
        }

        [Fact]
        public void OB019BlocksOnlyTheJettyCellAndHasAnOffSwitch()
        {
            LevelTerrain level = new LevelTerrain { Directory = "thard",
                Map = new MapFile { Width = 128, Height = 128, Cells = new MapCell[128 * 128] } };
            for (int i = 0; i < level.Map.Cells.Length; i++) level.Map.Cells[i] = new MapCell();
            LevelObjects objects = new LevelObjects { Hcoll = new byte[65536] };
            string before = objects.ToJson();
            byte[] patched = OriginalBugFixes.CollisionHcoll(level, objects);
            Assert.NotSame(objects.Hcoll, patched);
            for (int i = 0; i < patched.Length; i++)
                Assert.Equal(i == CellY * 128 + CellX ? (byte)1 : (byte)0, patched[i]);
            Assert.Equal(0x34b0, CellY * 128 + CellX);        // hcoll.dat byte offset
            Assert.Equal(before, objects.ToJson());             // the loaded asset stays as shipped
            Assert.Equal(patched, OriginalBugFixes.CollisionHcoll(level, objects, false, false));
            // Off switch: the shipped table, untouched.
            Assert.Same(objects.Hcoll, OriginalBugFixes.CollisionHcoll(level, objects, true, false));
            // A replacement map with a feature there keeps its own collision (hcoll inverts on feature cells).
            level.Map.At(CellX, CellY).FeatureMask = 1;
            Assert.Same(objects.Hcoll, OriginalBugFixes.CollisionHcoll(level, objects));
            level.Map.At(CellX, CellY).FeatureMask = 0;
            // Other levels are left alone; the switch does not touch OB-001.
            level.Directory = "eriv";
            Assert.Same(objects.Hcoll, OriginalBugFixes.CollisionHcoll(level, objects));
            level.Directory = "stemple";
            level.Map = new MapFile { Width = 256, Height = 128, Cells = new MapCell[256 * 128] };
            for (int i = 0; i < level.Map.Cells.Length; i++) level.Map.Cells[i] = new MapCell();
            for (int i = 0; i < objects.Hcoll.Length; i++) objects.Hcoll[i] = 1;
            Assert.Equal(0, OriginalBugFixes.CollisionHcoll(level, objects, true, false)[28 * 256 + 43]);

            // Arrival inside the closed cell moves to the gangway cell west of it, same y; nothing else moves.
            level.Directory = "thard";
            float x = 12511.5f, y = 27103;
            Assert.True(OriginalBugFixes.JettyHoleArrival(level, ref x, ref y));
            Assert.Equal(GangwayX, x);
            Assert.Equal(27103, y);
            x = 12250; y = 26956;
            Assert.False(OriginalBugFixes.JettyHoleArrival(level, ref x, ref y));
            x = 12600; y = 27000;
            Assert.False(OriginalBugFixes.JettyHoleArrival(level, ref x, ref y));
            level.Directory = "market";
            x = 12400; y = 27000;
            Assert.False(OriginalBugFixes.JettyHoleArrival(level, ref x, ref y));
            Assert.Equal(12400, x);
        }

        [GameDataFact]
        public void OB019ShippedCellIsOpenSeaBesideTheGangwayAndNoPointUsesIt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "thard");
            LevelObjects objects = LevelObjects.Load(fs, "thard", null);
            Assert.Equal(128, level.Map.Width);
            int index = CellY * 128 + CellX;
            Assert.Equal(0, objects.Hcoll[index]);
            Assert.Equal(0, level.Map.Cells[index].FeatureMask);
            Assert.Null(objects.Invis);
            LevelGround ground = new LevelGround(level);
            for (int y = 26880; y < 27136; y += 32)
                for (int x = 12288; x < 12544; x += 32)
                    Assert.Equal(SeaFloor, ground.GroundHeight(x, y));
            // West: the gangway's top cell; north: the ship's deck edge. Both walkable at the walkway height.
            byte[] raw = objects.Hcoll;
            int ey, ex;
            Assert.Equal(TerrainCollision.Open, TerrainCollision.CellShape(level.Map, level.Features, raw, null, 47, 105, out ey, out ex));
            Assert.Equal(TerrainCollision.Open, TerrainCollision.CellShape(level.Map, level.Features, raw, null, 48, 104, out ey, out ex));
            Assert.Equal(Walkway, ground.GroundHeight(GangwayX, GangwayY));
            Assert.Equal(Walkway, ground.GroundHeight(12416, 26750));
            // East and south: bare sea cells flagged in hcoll.dat, whole-cell blocks (shape 0), as OB-019 makes (48,105).
            foreach (int[] c in new[] { new[] { 49, 105 }, new[] { 48, 106 }, new[] { 49, 104 } })
            {
                Assert.Equal(1, raw[c[1] * 128 + c[0]]);
                Assert.Equal(0, level.Map.At(c[0], c[1]).FeatureMask);
                Assert.Equal(0, TerrainCollision.CellShape(level.Map, level.Features, raw, null, c[0], c[1], out ey, out ex));
            }
            // The east rail stands on the cell's west edge and has no .col file: hcoll is the only fence there.
            ObjectPlacement rail = objects.Placements[224];
            Assert.Equal("drail", objects.ModelName(rail.ModelIndex));
            Assert.Equal((int)RailX, rail.X);
            Assert.Equal(27392, rail.Y);
            Assert.False(fs.Exists("levels/thard/drail.col"));
            // No script or NPC point needs the cell (nearest: pDELGAR2 at (13064, 28058)).
            foreach (PointRecord p in objects.Spos) Assert.False(Near(p.X, p.Y), p.Name);
            foreach (PointRecord p in objects.Tele) Assert.False(Near(p.X, p.Y), p.Name);
            foreach (PointRecord p in objects.Hexstone) Assert.False(Near(p.X, p.Y), p.Name);
            foreach (RtrRecord p in objects.Rtr) Assert.False(Near(p.X, p.Y), p.Id);
        }

        static bool Near(int x, int y)
        {
            return x >= 12288 - 128 && x < 12544 + 128 && y >= 26880 - 128 && y < 27136 + 128;
        }

        [GameDataFact]
        public void OB019HeroStopsAtTheGangwayRailAfterEveryLevelEntry()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "thard");
            LevelObjects objects = LevelObjects.Load(fs, "thard", null);
            string before = objects.ToJson();
            PlaySession s = PlaySession.Start(fs, level, objects);
            for (int entry = 0; entry < 2; entry++)
            {
                if (entry != 0) s.EnterLevel(level, objects, null);
                Assert.Equal(0, s.Collision.CellShapeAt(12416, 27008));
                // East off the gangway (the playtest spot): the rail stops him, he stays on the walkway.
                Place(s, GangwayX, GangwayY);
                Walk(s, 16, 0, 40);
                Assert.True(s.Hero.X <= RailX - s.Hero.Params.Radius + 1, "x " + s.Hero.X);
                Assert.Equal(GangwayY, s.Hero.Y);
                Assert.Equal(Walkway, s.Hero.Z);
                // Diagonally south-east along the rail: still on the gangway.
                Walk(s, 12, 12, 30);
                Assert.True(s.Hero.X < RailX, "x " + s.Hero.X);
                Assert.Equal(Walkway, s.Hero.Z);
                // South from the ship's deck corner above the cell: the deck edge stops him.
                Place(s, 12416, 26750);
                Walk(s, 0, 16, 30);
                Assert.True(s.Hero.Y <= 26880 - s.Hero.Params.Radius + 1, "y " + s.Hero.Y);
                Assert.Equal(Walkway, s.Hero.Z);
                // The gangway itself still works both ways: jetty (row 107) -> ship's deck (row 103) -> jetty.
                Place(s, GangwayX, 27600);
                Assert.Equal(Walkway, s.Hero.Z);
                Walk(s, 0, -16, 75);
                Assert.Equal(GangwayX, s.Hero.X);
                Assert.Equal(26400, s.Hero.Y);
                Assert.Equal(Walkway, s.Hero.Z);
                Walk(s, 0, 16, 75);
                Assert.Equal(27600, s.Hero.Y);
                Assert.Equal(Walkway, s.Hero.Z);
                // NPCs plan across the gangway too (the rebuild's planner works on the same collision).
                Assert.NotNull(PathPlanner.Plan(s.Collision, 12800, 27700, 11600, 26300, 32));
            }
            Assert.Equal(before, objects.ToJson());
        }

        [GameDataFact]
        public void OB019OffSwitchDropsTheHeroToTheSeaFloorAsTheOriginal()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "thard");
            LevelObjects objects = LevelObjects.Load(fs, "thard", null);
            PlaySession s = PlaySession.Start(fs, level, objects);
            s.OriginalJettyHole = true;
            s.EnterLevel(level, objects, null);
            Assert.Equal(TerrainCollision.Open, s.Collision.CellShapeAt(12416, 27008));
            Place(s, GangwayX, GangwayY);
            Walk(s, 16, 0, 40);
            // Through the rail into the cell, down to the sea floor, up to the blocked sea cell east of it
            // (the playtest log has the hero at x 12511 there).
            Assert.InRange(s.Hero.X, 12544 - s.Hero.Params.Radius - 1, 12544 - s.Hero.Params.Radius);
            Assert.Equal(SeaFloor, s.Hero.Z);
            // Original movement has no step-up cap, so he can walk back up onto the gangway.
            Walk(s, -16, 0, 30);
            Assert.True(s.Hero.X < RailX);
            Assert.Equal(Walkway, s.Hero.Z);
            s.OriginalJettyHole = false;
            s.EnterLevel(level, objects, null);
            Assert.Equal(0, s.Collision.CellShapeAt(12416, 27008));
        }

        static string UserSave(string name)
        {
            DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        static PlaySession Load(string dir, bool originalJettyHole)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.OriginalJettyHole = originalJettyHole;
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        static string Save(PlaySession s)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-jetty-" + Guid.NewGuid().ToString("N"));
            WorldState w = s.World;
            s.SyncWorld();
            SaveGameFiles files = w.Base;
            OriginalSave.Apply(w, files, null);
            OriginalSave.SetCameraFocus(files.Main, w.X, w.Y);
            files.WriteDirectory(dir);
            SaveService.WriteControls(dir, w, OriginalSave.NotInFiles(w, files));
            return dir;
        }

        // A saved game at the gap in the rail (build/saves/user-thard-jetty-74,
        // gitignored): the hero stands on the gangway at (12249, 26956), 39 units west of the rail.
        [GameDataFact]
        public void OB019UserSaveAtTheGapLoadsOnTheGangwayAndTheRailHolds()
        {
            string dir = UserSave("user-thard-jetty-74");
            if (dir == null) return;
            PlaySession s = Load(dir, false);
            Assert.Equal("thard", s.Level.Directory);
            Assert.Equal(12249.3f, s.Hero.X, 0);
            Assert.Equal(26956.2f, s.Hero.Y, 0);
            Assert.Equal(Walkway, s.Hero.Z);
            Assert.Equal(0, s.Collision.CellShapeAt(12416, 27008));
            Walk(s, 16, 0, 40);
            Assert.True(s.Hero.X <= RailX - s.Hero.Params.Radius + 1, "x " + s.Hero.X);
            Assert.Equal(Walkway, s.Hero.Z);
            for (int i = 0; i < 60; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Equal(Walkway, s.Hero.Z);
        }

        // A save made down on the sea floor (in the original, or the rebuild before OB-019). Inside the now blocked
        // cell the hero could not move at all (the arrival push-out, PlaySession.Teleport, bounces between the cell's
        // block and its blocked neighbour). OriginalBugFixes.JettyHoleArrival puts him on the gangway at the same y.
        // With the off switch he loads on the sea floor and walks back up, as in the original.
        [GameDataFact]
        public void OB019SaveMadeOnTheSeaFloorLoadsOnTheGangway()
        {
            string dir = UserSave("user-thard-jetty-74");
            if (dir == null) return;
            PlaySession original = Load(dir, true);
            Walk(original, 16, 0, 40);
            Assert.Equal(SeaFloor, original.Hero.Z);
            float seaX = original.Hero.X, seaY = original.Hero.Y;
            Assert.True(seaX > RailX + original.Hero.Params.Radius);
            string saved = Save(original);
            try
            {
                PlaySession s = Load(saved, false);
                Assert.Equal(0, s.Collision.CellShapeAt(12416, 27008));
                Assert.Equal(GangwayX, s.Hero.X);
                Assert.Equal(seaY, s.Hero.Y);
                Assert.Equal(Walkway, s.Hero.Z);
                for (int i = 0; i < 60; i++)
                    s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.Equal(Walkway, s.Hero.Z);
                // He walks freely: east stops at the rail, south leads down the gangway to the jetty.
                Walk(s, 16, 0, 40);
                Assert.True(s.Hero.X <= RailX - s.Hero.Params.Radius + 1, "x " + s.Hero.X);
                Walk(s, 0, 16, 45);
                Assert.Equal(seaY + 720, s.Hero.Y, 1);
                Assert.Equal(Walkway, s.Hero.Z);

                PlaySession kept = Load(saved, true);
                Assert.Equal(seaX, kept.Hero.X);
                Assert.Equal(SeaFloor, kept.Hero.Z);
                Walk(kept, -16, 0, 30);
                Assert.True(kept.Hero.X < RailX);
                Assert.Equal(Walkway, kept.Hero.Z);
            }
            finally
            {
                Directory.Delete(saved, true);
            }
        }
    }
}
