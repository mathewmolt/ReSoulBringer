// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-022: eriv's barrel (placement 26) and jetty rails (jetham, placements 46..49) float above the ground in east.dat.
    public class FloatingPropTests
    {
        // index, model, X, Y, shipped H, angle, corrected H (scales are all 1)
        static readonly object[][] Fixed =
        {
            new object[] { 26, "barrel", 16553, 4026, 384, 6.264114f, 320 },
            new object[] { 46, "jetham", 19712, 4608, 0, 0f, -44 },
            new object[] { 47, "jetham", 19712, 4096, 0, 0f, -44 },
            new object[] { 48, "jetham", 19712, 4608, 0, 0f, -44 },
            new object[] { 49, "jetham", 19712, 4096, 0, 0f, -44 },
        };

        const int BarrelDrop = 64, RailDrop = 44;

        // jetham's posts, by their model x range: the two shore-end posts (world x ~17923 and ~18190), the one at the
        // shore below the deck's end (~19200).
        const int FarPostMinX = -1794, FarPostMaxX = -1784;     // x ~17923
        const int ShorePostMinX = -1524, ShorePostMaxX = -1509; // x ~18190
        const int WaterPostMinX = -516, WaterPostMaxX = -503;   // x ~19200

        [GameDataFact]
        public void OB022FloatingPropsMeetTheGroundUnderThem()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain rawLevel = LevelTerrain.Load(fs, "eriv", null);
            LevelObjects rawObjects = LevelObjects.Load(fs, "eriv", null);
            ObModelCache models = new ObModelCache(fs, "eriv");
            string original = rawObjects.ToJson();
            LevelObjects importedObjects = LevelObjects.FromJson(original);
            LevelTerrain importedLevel = TerrainAsset.Load(LevelLoader.AssetsDir(), "eriv");
            CheckProps(rawLevel, rawObjects, models);
            CheckProps(importedLevel ?? rawLevel, importedObjects, models);
            // The correction never reaches the loaded data or its serialization.
            Assert.Equal(original, rawObjects.ToJson());
            Assert.Equal(original, importedObjects.ToJson());
        }

        static void CheckProps(LevelTerrain level, LevelObjects objects, ObModelCache models)
        {
            Assert.Equal(110, objects.Placements.Count);
            foreach (object[] row in Fixed)
            {
                int index = (int)row[0];
                ObjectPlacement raw = objects.Placements[index];
                Assert.Equal((string)row[1], objects.ModelName(raw.ModelIndex));
                Assert.Equal((int)row[2], raw.X); Assert.Equal((int)row[3], raw.Y);
                Assert.Equal((int)row[4], raw.Height); Assert.Equal((float)row[5], raw.Angle);
                Assert.Equal(1f, raw.ScaleX); Assert.Equal(1f, raw.ScaleY); Assert.Equal(1f, raw.ScaleZ);
                Assert.Equal(0, raw.Region);

                ObjectPlacement p = OriginalBugFixes.PropPlacement(level, objects, index);
                Assert.NotSame(raw, p);
                Assert.Equal((int)row[6], p.Height);
                Assert.Equal(raw.ModelIndex, p.ModelIndex); Assert.Equal(raw.X, p.X); Assert.Equal(raw.Y, p.Y);
                Assert.Equal(raw.Angle, p.Angle); Assert.Equal(raw.ScaleX, p.ScaleX);
                Assert.Equal(raw.ScaleY, p.ScaleY); Assert.Equal(raw.ScaleZ, p.ScaleZ);
                Assert.Equal(raw.Region, p.Region); Assert.Equal(raw.NoCollision, p.NoCollision);
                Assert.Equal((int)row[6], OriginalBugFixes.StaticPlacement(level, objects, index, false, false, false).Height);
                Assert.Equal((int)row[6], OriginalBugFixes.StaticPlacement(level, objects, index, true, true, false).Height);
                Assert.Equal((int)row[6], OriginalBugFixes.StaticPlacement(level, objects, index, false, false).Height);
                Assert.Same(raw, OriginalBugFixes.StaticPlacement(level, objects, index, false, false, true));
                Assert.Same(raw, OriginalBugFixes.RoofPlacement(level, objects, index));
                Assert.Same(raw, OriginalBugFixes.TreePlacement(level, objects, index));
            }

            // The barrel: its lowest vertices (y 0) form a ring 88 units south of its point, over a south-east slope
            // with no feature. Ground at X/Y 339, under the ring 320..340: a 44..64 gap. Fixed, H is the ground under
            // the ring's lowest corner, so the uphill side sinks up to 20.
            ObjectPlacement barrel = objects.Placements[26];
            Assert.Equal(339, TerrainHeight.HeightAt(level.Map, level.Features, barrel.X, barrel.Y));
            ObModel barrelModel = models.Get("barrel");
            int low = LowestY(barrelModel, int.MinValue, int.MaxValue);
            Assert.Equal(0, low);
            int lowGround = int.MaxValue, highGround = int.MinValue, ring = 0;
            float cx = 0, cy = 0;
            foreach (ObVertex v in barrelModel.Vertices)
            {
                if (v.Y != low) continue;
                float wx, wy;
                World(barrel, v, out wx, out wy);
                Assert.Equal(0, level.Map.At((int)wx / MapFile.UnitsPerCell, (int)wy / MapFile.UnitsPerCell).FeatureMask);
                int g = TerrainHeight.HeightAt(level.Map, level.Features, wx, wy);
                lowGround = Math.Min(lowGround, g);
                highGround = Math.Max(highGround, g);
                cx += wx; cy += wy; ring++;
            }
            Assert.Equal(6, ring);
            Assert.InRange(cx / ring - barrel.X, 5, 20);
            Assert.InRange(cy / ring - barrel.Y, 80, 95);
            Assert.Equal(320, lowGround);
            Assert.Equal(340, highGround);
            Assert.Equal(lowGround, OriginalBugFixes.PropPlacement(level, objects, 26).Height);
            Assert.Equal(BarrelDrop, barrel.Height - lowGround);
            // Its neighbour 25 already stands on its ground (H 407) and stays.
            ObjectPlacement barrel25 = objects.Placements[25];
            Assert.Equal("barrel", objects.ModelName(barrel25.ModelIndex));
            Assert.Equal(407, barrel25.Height);
            Assert.Equal(407, TerrainHeight.HeightAt(level.Map, level.Features, barrel25.X, barrel25.Y));
            Assert.Same(barrel25, OriginalBugFixes.PropPlacement(level, objects, 25));

            // The rails: 46 and 48, 47 and 49 are exact duplicates; the shore-end posts stand over the plank deck at
            // 256 (cols 68..71, rows 16..18 at its edge, no feature) with their bottoms 297..301, a 34..45 gap.
            ObModel rail = models.Get("jetham");
            Assert.Equal(-1, LowestY(rail, int.MinValue, int.MaxValue));
            Assert.Equal(297, LowestY(rail, FarPostMinX, FarPostMaxX));
            Assert.Equal(300, LowestY(rail, ShorePostMinX, ShorePostMaxX));
            Assert.Equal(105, LowestY(rail, WaterPostMinX, WaterPostMaxX));
            int shoreGap = int.MaxValue, shoreGapMax = int.MinValue;
            for (int index = 46; index <= 49; index++)
            {
                ObjectPlacement raw = objects.Placements[index];
                ObjectPlacement twin = objects.Placements[index < 48 ? index + 2 : index - 2];
                Assert.Equal(raw.X, twin.X); Assert.Equal(raw.Y, twin.Y); Assert.Equal(raw.Height, twin.Height);
                Assert.Equal(raw.Angle, twin.Angle); Assert.Equal(raw.ModelIndex, twin.ModelIndex);
                ObjectPlacement p = OriginalBugFixes.PropPlacement(level, objects, index);
                Assert.Equal(-RailDrop, p.Height - raw.Height);
                foreach (ObVertex v in rail.Vertices)
                {
                    bool far = v.X >= FarPostMinX && v.X <= FarPostMaxX && v.Y == 297;
                    bool shore = v.X >= ShorePostMinX && v.X <= ShorePostMaxX && v.Y <= 301;
                    bool water = v.X >= WaterPostMinX && v.X <= WaterPostMaxX && v.Y == 105;
                    if (!far && !shore && !water) continue;
                    float wx, wy;
                    World(raw, v, out wx, out wy);
                    MapCell cell = level.Map.At((int)wx / MapFile.UnitsPerCell, (int)wy / MapFile.UnitsPerCell);
                    int g = TerrainHeight.HeightAt(level.Map, level.Features, wx, wy);
                    int before = v.Y + raw.Height, after = v.Y + p.Height;
                    if (far || shore)
                    {
                        Assert.Equal(0, cell.FeatureMask);
                        Assert.InRange(wx, 17900, 18220);
                        shoreGap = Math.Min(shoreGap, before - g);
                        shoreGapMax = Math.Max(shoreGapMax, before - g);
                    }
                    if (shore)
                    {
                        // The ~18190 posts meet the deck.
                        Assert.Equal(256, g);
                        Assert.InRange(after, 255, 257);
                    }
                    if (far)
                    {
                        // The ~17923 posts sink 3..10 into the deck's rising edge.
                        Assert.InRange(g, 256, 263);
                        Assert.Equal(253, after);
                        Assert.InRange(g - after, 3, 10);
                    }
                    if (water && cell.FeatureMask == 0)
                    {
                        // The ~19200 posts end on the shore ground beside the deck, under the water surface.
                        Assert.InRange(g, 61, 63);
                        Assert.Equal(61, after);
                    }
                }
            }
            Assert.Equal(34, shoreGap);
            Assert.Equal(45, shoreGapMax);

            // No other placement of the level is touched.
            for (int i = 0; i < objects.Placements.Count; i++)
            {
                if (i == 26 || (i >= 46 && i <= 49)) continue;
                Assert.Same(objects.Placements[i], OriginalBugFixes.PropPlacement(level, objects, i));
                Assert.Same(objects.Placements[i], OriginalBugFixes.StaticPlacement(level, objects, i, false, false, false));
            }
        }

        // The static mesh the session draws, the barrel's pick mesh and collision: the fixed props' vertices move
        // straight down by their correction unless PlaySession.OriginalFloatingProps; nothing else moves, and
        // collision is the same either way.
        [GameDataFact]
        public void OB022SessionMeshUsesTheCorrectedHeightUnlessFixesOff()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            LevelObjects objects = LevelObjects.Load(fs, "eriv", null);
            PlaySession s = PlaySession.Start(fs, level, objects);
            ObjectMesh fixedMesh = s.BuildStaticObjects(0);
            s.OriginalFloatingProps = true;
            ObjectMesh originalMesh = s.BuildStaticObjects(0);
            s.OriginalFloatingProps = false;
            Assert.Equal(originalMesh.Placed, fixedMesh.Placed);

            // Barrel: the bottom ring's corner over the lowest ground (320) lands on it.
            ObjectPlacement barrel = s.Objects.Placements[26];
            ObVertex corner = new ObVertex();
            int cornerGround = int.MaxValue;
            foreach (ObVertex v in s.Models.Get("barrel").Vertices)
            {
                if (v.Y != 0) continue;
                float vx, vy;
                World(barrel, v, out vx, out vy);
                int g = TerrainHeight.HeightAt(level.Map, level.Features, vx, vy);
                if (g < cornerGround) { cornerGround = g; corner = v; }
            }
            float wx, wy;
            World(barrel, corner, out wx, out wy);
            Assert.Equal(320, cornerGround);
            Assert.Equal(320, LowestNear(fixedMesh, wx, wy), 2);
            Assert.Equal(384, LowestNear(originalMesh, wx, wy), 2);

            // Rails: the ~18190 posts' bottoms (y 300 / 301) on the deck at 256 with the fix, 44 above it without.
            foreach (ObVertex v in s.Models.Get("jetham").Vertices)
            {
                if (v.X < ShorePostMinX || v.X > ShorePostMaxX || v.Y > 301) continue;
                for (int index = 46; index <= 47; index++)
                {
                    World(s.Objects.Placements[index], v, out wx, out wy);
                    Assert.InRange(LowestNear(fixedMesh, wx, wy), 255, 257);
                    Assert.InRange(LowestNear(originalMesh, wx, wy), 299, 301);
                }
            }

            // Only the barrel's and the rails' vertices move, straight down by their correction.
            int barrelMoved = 0, railMoved = 0;
            for (int page = 0; page < TerrainMesh.PageCount; page++)
            {
                Moved(originalMesh.OneSided, fixedMesh.OneSided, page, ref barrelMoved, ref railMoved);
                Moved(originalMesh.TwoSided, fixedMesh.TwoSided, page, ref barrelMoved, ref railMoved);
            }
            Assert.True(barrelMoved > 0, "the barrel did not move");
            Assert.True(railMoved > 0, "the rails did not move");

            // The barrel's pick mesh (rtr c_r_empty) follows the drawn barrel; collision does not depend on H.
            Assert.NotNull(s.ColOf("barrel"));
            Assert.NotNull(s.ColOf("jetham"));
            Assert.Equal(0, s.Objects.Placements[26].NoCollision & 1);
            Assert.Equal(0, s.Objects.Placements[46].NoCollision & 1);
            Assert.Equal(320, BarrelPick(s).MinZ, 2);
            List<float[]> polygons = s.Collision.Polygons, circles = s.Collision.Circles;
            s.OriginalFloatingProps = true;
            s.EnterLevel(level, objects, null);
            Assert.Equal(384, BarrelPick(s).MinZ, 2);
            SameShapes(polygons, s.Collision.Polygons);
            SameShapes(circles, s.Collision.Circles);
            s.OriginalFloatingProps = false;
            s.EnterLevel(level, objects, null);
            Assert.Equal(320, BarrelPick(s).MinZ, 2);
            Assert.Equal(384, s.Objects.Placements[26].Height);
            Assert.Equal(0, s.Objects.Placements[46].Height);
        }

        static WorldThingMesh BarrelPick(PlaySession s)
        {
            foreach (WorldThingMesh m in s.UsableObjects)
                if (m.Placement == 26)
                {
                    Assert.Equal("r_empty", m.Command);
                    return m;
                }
            Assert.Fail("barrel 26 is not a usable object");
            return null;
        }

        static void SameShapes(List<float[]> a, List<float[]> b)
        {
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
                Assert.Equal(a[i], b[i]);
        }

        // The model's lowest vertex y among vertices with lo <= x <= hi.
        static int LowestY(ObModel model, int lo, int hi)
        {
            int low = int.MaxValue;
            foreach (ObVertex v in model.Vertices)
                if (v.X >= lo && v.X <= hi && v.Y < low) low = v.Y;
            return low;
        }

        // Where a model vertex lands horizontally: scale, rotate about the up axis, move (0x67d120).
        static void World(ObjectPlacement p, ObVertex v, out float wx, out float wy)
        {
            double sx = v.X * p.ScaleX, sz = v.Z * p.ScaleZ;
            double c = Math.Cos(p.Angle), sn = Math.Sin(p.Angle);
            wx = (float)(sx * c + sz * sn) + p.X;
            wy = (float)(sz * c - sx * sn) + p.Y;
        }

        // The lowest mesh vertex within 1 unit (horizontally) of (x, y).
        static float LowestNear(ObjectMesh mesh, float x, float y)
        {
            float lowest = float.MaxValue;
            TerrainMesh[] parts = { mesh.OneSided, mesh.TwoSided };
            foreach (TerrainMesh part in parts)
            {
                for (int page = 0; page < TerrainMesh.PageCount; page++)
                {
                    foreach (TerrainVertex v in part.Triangles[page])
                    {
                        float dx = v.Position.X - x, dy = v.Position.Y - y;
                        if (dx * dx + dy * dy <= 1 && v.Position.Z < lowest) lowest = v.Position.Z;
                    }
                }
            }
            Assert.NotEqual(float.MaxValue, lowest);
            return lowest;
        }

        // Counts the moved vertices of the barrel (within its 174-unit model radius) and of the rails (their
        // footprint along y 4096 / 4608, x 17918..19776); any other change fails.
        static void Moved(TerrainMesh before, TerrainMesh after, int page, ref int barrelMoved, ref int railMoved)
        {
            Assert.Equal(before.Triangles[page].Count, after.Triangles[page].Count);
            for (int i = 0; i < before.Triangles[page].Count; i++)
            {
                Vec3 a = before.Triangles[page][i].Position, b = after.Triangles[page][i].Position;
                Assert.Equal(a.X, b.X); Assert.Equal(a.Y, b.Y);
                if (a.Z == b.Z) continue;
                float dx = a.X - 16553, dy = a.Y - 4026;
                if (dx * dx + dy * dy <= 180 * 180)
                {
                    Assert.Equal(-BarrelDrop, b.Z - a.Z, 2);
                    barrelMoved++;
                    continue;
                }
                bool onRail = a.X >= 17900 && a.X <= 19800 &&
                    (Math.Abs(a.Y - 4608) <= 30 || Math.Abs(a.Y - 4096) <= 30);
                Assert.True(onRail, "vertex moved at " + a.X + "," + a.Y);
                Assert.Equal(-RailDrop, b.Z - a.Z, 2);
                railMoved++;
            }
        }

        [Fact]
        public void OB022UsesExactPlacementSignatureAndNeverChangesSource()
        {
            LevelTerrain level = new LevelTerrain { Directory = "ERIV" };
            LevelObjects objects = new LevelObjects();
            objects.Models.Add("BARREL.OB");
            objects.Models.Add("jetham.ob");
            for (int i = 0; i <= 49; i++) objects.Placements.Add(new ObjectPlacement());
            ObjectPlacement p = new ObjectPlacement { X = 16553, Y = 4026, Height = 384, Angle = 6.264114f,
                ScaleX = 1, ScaleY = 1, ScaleZ = 1 };
            objects.Placements[26] = p;
            ObjectPlacement rail = new ObjectPlacement { ModelIndex = 1, X = 19712, Y = 4608, Height = 0,
                ScaleX = 1, ScaleY = 1, ScaleZ = 1 };
            objects.Placements[46] = rail;
            string before = objects.ToJson();
            ObjectPlacement corrected = OriginalBugFixes.PropPlacement(level, objects, 26);
            Assert.Equal(320, corrected.Height);
            Assert.Equal(-44, OriginalBugFixes.PropPlacement(level, objects, 46).Height);
            Assert.Equal(before, objects.ToJson());
            objects.Placements[26] = corrected;
            Assert.Same(corrected, OriginalBugFixes.PropPlacement(level, objects, 26)); // no cumulative lowering
            objects.Placements[26] = p;
            ObjectPlacement railCorrected = OriginalBugFixes.PropPlacement(level, objects, 46);
            objects.Placements[46] = railCorrected;
            Assert.Same(railCorrected, OriginalBugFixes.PropPlacement(level, objects, 46));
            objects.Placements[46] = rail;

            p.Height++; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.Height--;
            p.X++; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.X--;
            p.Y++; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.Y--;
            p.Angle = 0; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.Angle = 6.264114f;
            p.ScaleX = 1.1f; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.ScaleX = 1;
            p.ScaleY = 1.1f; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.ScaleY = 1;
            p.ScaleZ = 1.1f; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26)); p.ScaleZ = 1;
            objects.Models[0] = "cratey.ob"; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26));
            objects.Models[0] = "BARREL.OB";
            rail.Y = 4096; Assert.Same(rail, OriginalBugFixes.PropPlacement(level, objects, 46)); rail.Y = 4608;
            level.Directory = "mires2"; Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 26));
            Assert.Same(rail, OriginalBugFixes.PropPlacement(level, objects, 46));
            level.Directory = "eriv"; objects.Placements[25] = p;
            Assert.Same(p, OriginalBugFixes.PropPlacement(level, objects, 25));
            objects.Placements[45] = rail;
            Assert.Same(rail, OriginalBugFixes.PropPlacement(level, objects, 45));
            Assert.Equal(320, OriginalBugFixes.StaticPlacement(level, objects, 26, false, false, false).Height);
            Assert.Same(p, OriginalBugFixes.StaticPlacement(level, objects, 26, false, false, true));
            objects.Placements[25] = new ObjectPlacement();
            objects.Placements[45] = new ObjectPlacement();
            Assert.Equal(before, objects.ToJson());
        }
    }
}
