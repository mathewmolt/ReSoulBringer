// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-021: newshad's pine (placement 41) and bare tree (placement 1) float above the ground in shadowy.dat.
    public class FloatingTreeTests
    {
        // index, model, X, Y, shipped H, SY, corrected H (the ground height at X/Y)
        static readonly object[][] Fixed =
        {
            new object[] { 1, "tree", 15197, 27132, 1097, 0.9f, 1024 },
            new object[] { 41, "pine", 21828, 33522, 1184, 1.2f, 1033 },
        };

        // Every other tree keeps its shipped H, including the sunk 2 (-55), 26 (-128) and 39 (on a ridge crease).
        static readonly int[] OtherTrees = { 0, 2, 3, 4, 5, 6, 7, 26, 27, 28, 39, 40, 42, 48, 197, 198, 199, 220 };

        [GameDataFact]
        public void OB021FloatingTreesStandOnTheGroundAtTheirPlacementPoint()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain rawLevel = LevelTerrain.Load(fs, "newshad", null);
            LevelObjects rawObjects = LevelObjects.Load(fs, "newshad", null);
            string original = rawObjects.ToJson();
            LevelObjects importedObjects = LevelObjects.FromJson(original);
            LevelTerrain importedLevel = TerrainAsset.Load(LevelLoader.AssetsDir(), "newshad");
            CheckTrees(rawLevel, rawObjects);
            CheckTrees(importedLevel ?? rawLevel, importedObjects);
            // The correction never reaches the loaded data or its serialization.
            Assert.Equal(original, rawObjects.ToJson());
            Assert.Equal(original, importedObjects.ToJson());
        }

        static void CheckTrees(LevelTerrain level, LevelObjects objects)
        {
            Assert.Equal(221, objects.Placements.Count);
            int trees = 0;
            for (int i = 0; i < objects.Placements.Count; i++)
            {
                string name = objects.ModelName(objects.Placements[i].ModelIndex);
                if (name == "tree" || name == "pine") trees++;
            }
            Assert.Equal(20, trees);
            foreach (object[] row in Fixed)
            {
                int index = (int)row[0];
                ObjectPlacement raw = objects.Placements[index];
                Assert.Equal((string)row[1], objects.ModelName(raw.ModelIndex));
                Assert.Equal((int)row[2], raw.X); Assert.Equal((int)row[3], raw.Y);
                Assert.Equal((int)row[4], raw.Height); Assert.Equal((float)row[5], raw.ScaleY);

                // The ground rule: the editor's placement height (0x4dbe40 -> map_get_height_at_b 0x5d9678), the
                // ground triangles at X/Y. The cell has no raised feature, so the game's height function agrees.
                MapCell cell = level.Map.At(raw.X / MapFile.UnitsPerCell, raw.Y / MapFile.UnitsPerCell);
                Assert.Equal(0, cell.FeatureMask);
                int ground = TerrainHeight.HeightAt(level.Map, level.Features, raw.X, raw.Y);
                Assert.Equal((int)row[6], ground);

                ObjectPlacement p = OriginalBugFixes.TreePlacement(level, objects, index);
                Assert.NotSame(raw, p);
                Assert.Equal(ground, p.Height);
                Assert.Equal(raw.ModelIndex, p.ModelIndex); Assert.Equal(raw.X, p.X); Assert.Equal(raw.Y, p.Y);
                Assert.Equal(raw.Angle, p.Angle); Assert.Equal(raw.ScaleX, p.ScaleX);
                Assert.Equal(raw.ScaleY, p.ScaleY); Assert.Equal(raw.ScaleZ, p.ScaleZ);
                Assert.Equal(raw.Region, p.Region); Assert.Equal(raw.NoCollision, p.NoCollision);
                Assert.Equal(ground, OriginalBugFixes.StaticPlacement(level, objects, index, false, false).Height);
                Assert.Equal(ground, OriginalBugFixes.StaticPlacement(level, objects, index, true, false).Height);
                Assert.Same(raw, OriginalBugFixes.StaticPlacement(level, objects, index, false, true));
                Assert.Same(raw, OriginalBugFixes.RoofPlacement(level, objects, index));
            }
            foreach (int index in OtherTrees)
            {
                ObjectPlacement raw = objects.Placements[index];
                string name = objects.ModelName(raw.ModelIndex);
                Assert.True(name == "tree" || name == "pine", "placement " + index + " is " + name);
                Assert.Same(raw, OriginalBugFixes.TreePlacement(level, objects, index));
                Assert.Same(raw, OriginalBugFixes.StaticPlacement(level, objects, index, false, false));
            }
            Assert.Equal(969, objects.Placements[2].Height);
            Assert.Equal(896, objects.Placements[26].Height);
            // No other placement of the level is touched.
            for (int i = 0; i < objects.Placements.Count; i++)
            {
                if (i == 1 || i == 41) continue;
                Assert.Same(objects.Placements[i], OriginalBugFixes.TreePlacement(level, objects, i));
            }
        }

        // The static mesh the session draws: each fixed tree's lowest vertex 2 * SY above the ground with the fix,
        // at the shipped H with PlaySession.OriginalFloatingTrees; every other vertex of the mesh is unchanged.
        [GameDataFact]
        public void OB021SessionMeshUsesTheGroundHeightUnlessFixesOff()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "newshad"), LevelObjects.Load(fs, "newshad", null));
            ObjectMesh fixedMesh = s.BuildStaticObjects(0);
            s.OriginalFloatingTrees = true;
            ObjectMesh originalMesh = s.BuildStaticObjects(0);
            s.OriginalFloatingTrees = false;
            Assert.Equal(originalMesh.Placed, fixedMesh.Placed);
            foreach (object[] row in Fixed)
            {
                int index = (int)row[0];
                ObjectPlacement raw = s.Objects.Placements[index];
                ObModel model = s.Models.Get((string)row[1]);
                ObVertex low = model.Vertices[0];
                foreach (ObVertex v in model.Vertices)
                {
                    if (v.Y < low.Y) low = v;
                    Assert.True(Math.Sqrt((double)v.X * v.X + (double)v.Z * v.Z) <= 1000);
                }
                int bottom = low.Y;
                Assert.Equal(2, bottom);
                // Where that vertex lands horizontally: scale, rotate about the up axis, move (0x67d120).
                double sx = low.X * raw.ScaleX, sz = low.Z * raw.ScaleZ;
                double c = Math.Cos(raw.Angle), sn = Math.Sin(raw.Angle);
                float wx = (float)(sx * c + sz * sn) + raw.X, wy = (float)(sz * c - sx * sn) + raw.Y;
                float fixedBottom = LowestNear(fixedMesh, wx, wy);
                float originalBottom = LowestNear(originalMesh, wx, wy);
                Assert.Equal((int)row[6] + bottom * raw.ScaleY, fixedBottom, 2);
                Assert.Equal((int)row[4] + bottom * raw.ScaleY, originalBottom, 2);
            }
            // Only the two trees' vertices move, straight down by their correction.
            int[] moved = new int[Fixed.Length];
            for (int page = 0; page < TerrainMesh.PageCount; page++)
            {
                Moved(originalMesh.OneSided, fixedMesh.OneSided, page, moved);
                Moved(originalMesh.TwoSided, fixedMesh.TwoSided, page, moved);
            }
            for (int k = 0; k < Fixed.Length; k++)
                Assert.True(moved[k] > 0, "tree " + Fixed[k][0] + " did not move");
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

        // Counts per fixed tree the vertices that moved; any other change fails. Neither model is a large one
        // (horizontal radius <= 1000, 0x6865e0), and the two trees are over 6000 units apart.
        static void Moved(TerrainMesh before, TerrainMesh after, int page, int[] moved)
        {
            Assert.Equal(before.Triangles[page].Count, after.Triangles[page].Count);
            for (int i = 0; i < before.Triangles[page].Count; i++)
            {
                Vec3 a = before.Triangles[page][i].Position, b = after.Triangles[page][i].Position;
                Assert.Equal(a.X, b.X); Assert.Equal(a.Y, b.Y);
                if (a.Z == b.Z) continue;
                int tree = -1;
                for (int k = 0; k < Fixed.Length; k++)
                {
                    float dx = a.X - (int)Fixed[k][2], dy = a.Y - (int)Fixed[k][3];
                    if (dx * dx + dy * dy <= 1000 * 1000) tree = k;
                }
                Assert.True(tree >= 0, "vertex moved at " + a.X + "," + a.Y);
                Assert.Equal((int)Fixed[tree][6] - (int)Fixed[tree][4], b.Z - a.Z, 2);
                moved[tree]++;
            }
        }

        [Fact]
        public void OB021UsesExactPlacementSignatureAndNeverChangesSource()
        {
            LevelTerrain level = new LevelTerrain { Directory = "NEWSHAD" };
            LevelObjects objects = new LevelObjects(); objects.Models.Add("PINE.OB");
            for (int i = 0; i <= 41; i++) objects.Placements.Add(new ObjectPlacement());
            ObjectPlacement p = new ObjectPlacement { X = 21828, Y = 33522, Height = 1184,
                ScaleX = 1.1f, ScaleY = 1.2f, ScaleZ = 1.1f };
            objects.Placements[41] = p;
            string before = objects.ToJson();
            ObjectPlacement corrected = OriginalBugFixes.TreePlacement(level, objects, 41);
            Assert.Equal(1033, corrected.Height);
            Assert.Equal(before, objects.ToJson());
            objects.Placements[41] = corrected;
            Assert.Same(corrected, OriginalBugFixes.TreePlacement(level, objects, 41)); // no cumulative lowering
            objects.Placements[41] = p;
            p.Height++; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41)); p.Height--;
            p.X++; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41)); p.X--;
            p.Y++; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41)); p.Y--;
            p.ScaleY = 1; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41)); p.ScaleY = 1.2f;
            objects.Models[0] = "tree.ob"; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41));
            objects.Models[0] = "pine.ob";
            level.Directory = "shadow"; Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 41));
            level.Directory = "newshad"; objects.Placements[40] = p;
            Assert.Same(p, OriginalBugFixes.TreePlacement(level, objects, 40));
            Assert.Equal(1033, OriginalBugFixes.StaticPlacement(level, objects, 41, false, false).Height);
            Assert.Same(p, OriginalBugFixes.StaticPlacement(level, objects, 41, false, true));
        }
    }
}
