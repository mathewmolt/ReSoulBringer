// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Terrain-cell collision (docs/mechanics/movement.md A7a) and the swept move-and-slide (B4).
    public class CollisionTests
    {
        const float R = 32;

        static CollisionWorld Eriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            LevelObjects objects = LevelObjects.Load(fs, "eriv", null);
            CollisionWorld w = new CollisionWorld();
            w.AddTerrainCells(level.Map, level.Features, objects.Hcoll, objects.Invis);
            return w;
        }

        static float C(float cell)
        {
            return cell * 256;
        }

        [Fact]
        public void ShapeRectsFollowTheAiGrid()
        {
            // Strip north 40 deep; NE corner = north strip + the east strip below it.
            Assert.Equal(new[] { 256, 512, 511, 551 }, TerrainCollision.CellRects(1, 2, 1, 40, 30)[0]);
            var ne = TerrainCollision.CellRects(0, 0, 6, 40, 30);
            Assert.Equal(2, ne.Count);
            Assert.Equal(new[] { 226, 40, 255, 255 }, ne[1]);
            Assert.Empty(TerrainCollision.CellRects(0, 0, 9, 40, 30));
        }

        [Fact]
        public void HcollInvertsAndInvisOverrides()
        {
            MapFile m = new MapFile();
            m.Width = 4;
            m.Height = 4;
            m.Cells = new MapCell[16];
            for (int i = 0; i < 16; i++)
                m.Cells[i] = new MapCell();
            MapCellFeature[] f = { new MapCellFeature() };
            f[0].Shape = FeatureShape.StripEast;
            f[0].ExtentX = 1;
            m.Cells[1].FeatureMask = 1;
            m.Cells[2].FeatureMask = 1;
            byte[] hcoll = new byte[16];
            hcoll[0] = 1;   // no feature -> blocked
            hcoll[2] = 1;   // feature -> open
            byte[] invis = new byte[64];
            invis[5 * 4] = 1; invis[5 * 4 + 1] = 3; invis[5 * 4 + 2] = 0; invis[5 * 4 + 3] = 9;
            int ey, ex;
            Assert.Equal(0, TerrainCollision.CellShape(m, f, hcoll, invis, 0, 0, out ey, out ex));
            Assert.Equal(2, TerrainCollision.CellShape(m, f, hcoll, invis, 1, 0, out ey, out ex));
            Assert.Equal(2, ex);
            Assert.Equal(9, TerrainCollision.CellShape(m, f, hcoll, invis, 2, 0, out ey, out ex));
            Assert.Equal(3, TerrainCollision.CellShape(m, f, hcoll, invis, 1, 1, out ey, out ex));
            Assert.Equal(2, ey);
            Assert.Equal(9, TerrainCollision.CellShape(m, f, hcoll, invis, 3, 0, out ey, out ex));   // last column
        }

        [Fact]
        public void SweepStopsASkinShortOfACorner()
        {
            CollisionWorld w = new CollisionWorld();
            w.AddPolygon(new float[] { 100, 100, 200, 100, 200, 200, 100, 200 });
            float x = 50, y = 50;
            w.MoveAndSlide(ref x, ref y, 10, 100, 100);   // straight at the corner (100, 100)
            float dx = x - 100, dy = y - 100;
            Assert.InRange((float)System.Math.Sqrt(dx * dx + dy * dy), 10f, 10.6f);
            Assert.False(w.Overlaps(x, y, 10));
        }

        [GameDataFact]
        public void ErivCellShapes()
        {
            CollisionWorld w = Eriv();
            Assert.Equal(127, w.CellsWide);
            Assert.Equal(TerrainCollision.Open, w.CellShapeAt(C(74.5f), C(16.5f)));   // jetty: hcoll + feature = open
            Assert.Equal(0, w.CellShapeAt(C(79.5f), C(17.5f)));                       // river: hcoll, no feature
            Assert.Equal(0, w.CellShapeAt(C(34.5f), C(95.5f)));                       // Madrigal city wall
            Assert.Equal(TerrainCollision.Open, w.CellShapeAt(C(34.5f), C(82.5f)));   // north arch gap
            Assert.Equal(0, w.CellShapeAt(C(38.5f), C(88.5f)));                       // hut wall
            Assert.Equal(1, w.CellShapeAt(C(36.5f), C(95.5f)));                       // invis.dat strip (invisible wall)
        }

        [GameDataFact]
        public void ErivJettyEndsAtTheRiver()
        {
            CollisionWorld w = Eriv();
            float x = C(73.5f), y = C(16.5f);
            w.MoveAndSlide(ref x, ref y, R, 3000, 0);
            Assert.InRange(x, C(76), C(79) - R);
            Assert.False(w.Overlaps(x, y, R));
            // Off the jetty's side into the water.
            x = C(74.5f); y = C(16.5f);
            w.MoveAndSlide(ref x, ref y, R, 0, -1000);
            Assert.InRange(y, C(16) + R - 0.01f, C(16) + R + 1);
        }

        [GameDataFact]
        public void ErivCityWallBlocksExceptAtTheArch()
        {
            CollisionWorld w = Eriv();
            float x = C(37.5f), y = C(100.5f);
            w.MoveAndSlide(ref x, ref y, R, -2000, 0);
            Assert.InRange(x, C(35) + R - 0.01f, C(35) + R + 1);
            // Sliding along the wall: pushing west-north keeps the north component.
            x = C(36); y = C(100.5f);
            w.MoveAndSlide(ref x, ref y, R, -500, -500);
            Assert.True(y < C(99), "slid north along the wall: " + x + "," + y);
            Assert.True(x >= C(35) + R - 0.01f);
            // Through the north arch (rows 81..83 open).
            x = C(37.5f); y = C(82.5f);
            w.MoveAndSlide(ref x, ref y, R, -2000, 0);
            Assert.True(x < C(32), "walked out through the arch: " + x);
        }

        [GameDataFact]
        public void ErivHutWallHoldsFromInside()
        {
            CollisionWorld w = Eriv();
            float x = C(40.5f), y = C(88.5f);
            w.MoveAndSlide(ref x, ref y, R, -1000, 0);
            Assert.InRange(x, C(39) + R - 0.01f, C(39) + R + 1);
            Assert.False(w.Overlaps(x, y, R));
        }
    
        // Jaard's well (level well, map JAARD): its collision is terrain cells only (well.ob has no well.col). A 4x4
        // block of cells 103..106 x 21..24: the outer ring is feature cells (shape 0) that hcoll.dat re-opens, with 16-deep
        // invis.dat corner strips in the four corners; the inner 2x2 (the shaft, cells at 512 with features 512 up) has
        // 96-deep corner strips (NW, NE, SW, SE) that wall the shaft. So the platform ring is walkable up to the shaft
        // wall at x 26624 / 27136, y 5632 / 6144, exactly as level_finish_load_and_init (0x58f810) builds it. NEAR_WELL
        // (areas.dat, 27 inclusive rectangles) leaves the whole 4x4 block out (x 26369..27391, y 5377..6399), platform included:
        // INAREA (0x5f1140 -> npc_is_in_named_bounds_group 0x4870c8) is a point-in-rectangle test of the actor's map
        // position, so the flute tunes (well.s FluteTune_n) only fire off the platform, in the original as well. OB-017
        // adds the block at run time (FluteTests.OB017*); here the original rectangles, as INAREA sees them with it off.
        [GameDataFact]
        public void OasisWellIsTheOriginalTerrainCellsAndNearWellLeavesThePlatformOut()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "well", null);
            LevelObjects objects = LevelObjects.Load(fs, "well", null);
            int ey, ex;
            byte[,] expect = {
                { 5, 9, 9, 6 },   // row 21: invis corners, hcoll-opened features
                { 9, 5, 6, 9 },   // row 22: shaft NW / NE strips
                { 9, 8, 7, 9 },   // row 23: shaft SW / SE strips
                { 8, 9, 9, 7 },   // row 24
            };
            for (int cy = 0; cy < 4; cy++)
                for (int cx = 0; cx < 4; cx++)
                    Assert.Equal(expect[cy, cx], TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll, objects.Invis, 103 + cx, 21 + cy, out ey, out ex));
            TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll, objects.Invis, 104, 22, out ey, out ex);
            Assert.Equal(96, ey);
            Assert.Equal(96, ex);
            TerrainCollision.CellShape(level.Map, level.Features, objects.Hcoll, objects.Invis, 103, 21, out ey, out ex);
            Assert.Equal(16, ey);

            CollisionWorld w = new CollisionWorld();
            w.AddTerrainCells(level.Map, level.Features, objects.Hcoll, objects.Invis);
            // walking east onto the platform stops at the shaft's west wall
            float x = C(101.5f), y = C(22.5f) + 50;
            w.MoveAndSlide(ref x, ref y, R, 1000, 0);
            Assert.InRange(x, C(104) - R - 1, C(104) - R + 0.01f);

            PlaySession s = PlaySession.Start(fs, level, objects);
            s.OriginalNearWellArea = true;   // OB-017 off: INAREA tests the shipped areas.dat as loaded
            Assert.Same(objects.Areas, s.ScriptAreas());
            AreaRecord near = s.ScriptAreas().Find(a => a.Name == "NEAR_WELL");
            Assert.NotNull(near);
            Assert.Equal(27, near.Rects.Length);
            Assert.False(near.Contains((int)x, (int)y));          // on the platform: not NEAR_WELL
            Assert.False(near.Contains(26591, 5879));               // where the playtest hero stood (2026-12-06)
            Assert.True(near.Contains((int)C(103) - 1, (int)y));        // one unit off the platform: NEAR_WELL
            for (int py = 5377; py < 6400; py += 31)
                for (int px = 26369; px < 27392; px += 31)
                    Assert.False(near.Contains(px, py));
            Assert.True(near.Contains(26368, 5900));                // the rectangles are inclusive (0x688f40)
        }
    }
}
