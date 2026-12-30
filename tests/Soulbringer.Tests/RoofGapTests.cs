// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class RoofGapTests
    {
        static Dictionary<string, string[]> Inventory()
        {
            Dictionary<string, string[]> result = new Dictionary<string, string[]>();
            string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "roof-survey.csv"));
            for (int i = 1; i < lines.Length; i++)
            {
                string[] row = lines[i].Split(',');
                result.Add(row[0] + "/" + row[1], row);
            }
            return result;
        }

        static double Number(string value) { return double.Parse(value, CultureInfo.InvariantCulture); }

        // Pin ALL original values separately from the runtime correction. In particular market/36 is
        // H=384, SY=1.2, eave=840, lowest wall=816, gap=24 in the original data, not a transform bug.
        [GameDataFact]
        public void OriginalValuesAndAllLevelRoofInventoryRemainDocumented()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Dictionary<string, string[]> inventory = Inventory();
            int levels = 0, placements = 0, roofs = 0, supported = 0, gaps = 0, overlaps = 0;
            foreach (string dir in fs.ListDirectories("levels"))
            {
                LevelTerrain level = LevelTerrain.Load(fs, dir, null);
                LevelObjects objects = LevelObjects.Load(fs, dir, null);
                ObModelCache cache = new ObModelCache(fs, dir);
                levels++; placements += objects.Placements.Count;
                for (int i = 0; i < objects.Placements.Count; i++)
                {
                    ObjectPlacement p = objects.Placements[i];
                    string name = objects.ModelName(p.ModelIndex).ToLowerInvariant();
                    if (!RoofSupport.IsRoof(name)) continue;
                    ObModel model = cache.Get(name);
                    double bottom = double.MaxValue;
                    foreach (ObVertex v in model.Vertices) bottom = Math.Min(bottom, v.Y);
                    if (bottom <= 0 && !name.StartsWith("roof", StringComparison.OrdinalIgnoreCase)) continue;
                    string key = dir + "/" + i;
                    Assert.True(inventory.ContainsKey(key), "Unlisted roof: " + key);
                    string[] row = inventory[key];
                    Assert.Equal(name, row[2]);
                    Assert.Equal(Number(row[3]), p.X); Assert.Equal(Number(row[4]), p.Y);
                    Assert.Equal(Number(row[5]), p.Height); Assert.Equal(Number(row[6]), p.ScaleY, 5);
                    Assert.Equal(Number(row[7]), bottom);
                    var ring = RoofSupport.BottomRing(model, p, out double eave);
                    Assert.Equal(Number(row[8]), eave, 2);
                    bool walls = RoofSupport.WallTops(level, ring, out double low, out double high, RoofSupport.MinimumWallHeight(name));
                    Assert.Equal(row[9] != "none", walls);
                    if (walls)
                    {
                        Assert.Equal(Number(row[9]), low, 2); Assert.Equal(Number(row[10]), high, 2);
                        Assert.Equal(Number(row[11]), eave - low, 2);
                        supported++;
                        if (eave - low > 2) gaps++;
                        if (eave - low < 0) overlaps++;
                    }
                    roofs++;
                }
            }
            Assert.Equal(58, levels); Assert.Equal(10205, placements);
            Assert.Equal(inventory.Count, roofs); Assert.Equal(83, roofs);
            Assert.Equal(74, supported); Assert.Equal(19, gaps); Assert.Equal(29, overlaps);
            Assert.Equal("840", inventory["market/36"][8]);
            Assert.Equal("24", inventory["market/36"][11]);
        }

        [GameDataFact]
        public void OB002EveryListedRoofHasAtMostOneUnitGapWithRawAndImportedObjects()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string[] row in Inventory().Values)
            {
                LevelTerrain rawLevel = LevelTerrain.Load(fs, row[0], null);
                LevelObjects rawObjects = LevelObjects.Load(fs, row[0], null);
                string original = rawObjects.ToJson();
                // The imported objects schema is identical; corrections must never serialize back into it.
                LevelObjects importedObjects = LevelObjects.FromJson(original);
                LevelTerrain importedLevel = TerrainAsset.Load(LevelLoader.AssetsDir(), row[0]);
                CheckCorrectedRoof(rawLevel, rawObjects, row, fs);
                CheckCorrectedRoof(importedLevel ?? rawLevel, importedObjects, row, fs);
                Assert.Equal(original, rawObjects.ToJson());
                Assert.Equal(original, importedObjects.ToJson());
            }
        }

        static void CheckCorrectedRoof(LevelTerrain level, LevelObjects objects, string[] row, GameFileSystem fs)
        {
            int index = int.Parse(row[1], CultureInfo.InvariantCulture);
            ObjectPlacement original = objects.Placements[index];
            ObjectPlacement p = OriginalBugFixes.RoofPlacement(level, objects, index);
            Assert.Equal(Number(row[12]), p.Height);
            Assert.Equal(p.Height, OriginalBugFixes.RoofPlacement(level, objects, index).Height);
            Assert.Equal(original.ScaleY, p.ScaleY);
            ObModelCache models = new ObModelCache(fs, row[0]);
            var ring = RoofSupport.BottomRing(models.Get(row[2]), p, out double eave);
            bool walls = RoofSupport.WallTops(level, ring, out double low, out double high, RoofSupport.MinimumWallHeight(row[2]));
            Assert.Equal(row[9] != "none", walls);
            if (walls)
            {
                Assert.True(eave - low <= 1.001, row[0] + "/" + index + " gap=" + (eave - low));
                if (Number(row[11]) > 2) Assert.InRange(eave - low, -2.001, -0.999);
                else Assert.Same(original, p); // existing overlaps / fitting roofs stay unchanged
            }
            else Assert.Same(original, p);

            if (p == original) return;
            // Exercise the actual static render entry point, which is also used after transitions / loads.
            bool[] skip = new bool[objects.Placements.Count];
            Array.Fill(skip, true); skip[index] = false;
            ObjectMesh before = ObjectMeshBuilder.Build(level, objects, models, 5, skip, true);
            ObjectMesh after = ObjectMeshBuilder.Build(level, objects, models, 5, skip);
            Assert.Equal(1, after.Placed);
            CompareMesh(before.OneSided, after.OneSided, p.Height - original.Height);
            CompareMesh(before.TwoSided, after.TwoSided, p.Height - original.Height);
        }

        static void CompareMesh(TerrainMesh before, TerrainMesh after, int delta)
        {
            for (int page = 0; page < before.Triangles.Length; page++)
            {
                Assert.Equal(before.Triangles[page].Count, after.Triangles[page].Count);
                for (int i = 0; i < before.Triangles[page].Count; i++)
                {
                    Vec3 a = before.Triangles[page][i].Position, b = after.Triangles[page][i].Position;
                    Assert.Equal(a.X, b.X); Assert.Equal(a.Y, b.Y); Assert.Equal(a.Z + delta, b.Z, 3);
                }
            }
        }

        [Fact]
        public void OB002UsesExactPlacementSignatureAndNeverChangesSource()
        {
            LevelTerrain level = new LevelTerrain { Directory = "MARKET" };
            LevelObjects objects = new LevelObjects(); objects.Models.Add("HUTR1.OB");
            for (int i = 0; i <= 36; i++) objects.Placements.Add(new ObjectPlacement());
            ObjectPlacement p = new ObjectPlacement { X = 18688, Y = 14848, Height = 384,
                ScaleY = 1.2f, ScaleX = 0.8f, ScaleZ = 1, Angle = 3.14f, Region = 1, NoCollision = 1 };
            objects.Placements[36] = p;
            string before = objects.ToJson();
            ObjectPlacement corrected = OriginalBugFixes.RoofPlacement(level, objects, 36);
            Assert.Equal(359, corrected.Height);
            Assert.Equal(p.Angle, corrected.Angle); Assert.Equal(p.ScaleX, corrected.ScaleX);
            Assert.Equal(p.ScaleY, corrected.ScaleY); Assert.Equal(p.ScaleZ, corrected.ScaleZ);
            Assert.Equal(p.Region, corrected.Region); Assert.Equal(p.NoCollision, corrected.NoCollision);
            Assert.Equal(before, objects.ToJson());
            objects.Placements[36] = corrected;
            Assert.Same(corrected, OriginalBugFixes.RoofPlacement(level, objects, 36)); // no cumulative lowering
            objects.Placements[36] = p;
            p.Height++; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36)); p.Height--;
            p.ScaleY = 1; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36)); p.ScaleY = 1.2f;
            p.X++; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36)); p.X--;
            p.Y++; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36)); p.Y--;
            objects.Models[0] = "other.ob"; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36));
            objects.Models[0] = "hutr1.ob";
            level.Directory = "nforest"; Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 36));
            level.Directory = "market"; objects.Placements[35] = p;
            Assert.Same(p, OriginalBugFixes.RoofPlacement(level, objects, 35));
        }

        [Fact]
        public void WallSurveyUsesEnabledEdgesAndEverySlopeEndpoint()
        {
            LevelTerrain level = new LevelTerrain { Map = new MapFile { Width = 2, Height = 2,
                Cells = new[] { new MapCell(), new MapCell(), new MapCell(), new MapCell() } },
                Features = new[] { new MapCellFeature { Shape = FeatureShape.WholeCellBlock,
                    VertexHeight = new short[] { 400, 410, 390, 420, 0, 0, 0, 0, 0 } } } };
            level.Map.Cells[0].FeatureMask = 15;
            var ring = new List<Vec3> { new Vec3(0,0,0), new Vec3(256,0,0), new Vec3(256,256,0), new Vec3(0,256,0) };
            Assert.True(RoofSupport.WallTops(level, ring, out double low, out double high));
            Assert.Equal(390, low); Assert.Equal(420, high);
            level.Map.Cells[0].FeatureMask = 1;
            Assert.True(RoofSupport.WallTops(level, ring, out low, out high));
            Assert.Equal(400, low); Assert.Equal(410, high);
            level.Features[0].Shape = FeatureShape.WholeCellTop;
            Assert.False(RoofSupport.WallTops(level, ring, out low, out high));
        }
    }
}
