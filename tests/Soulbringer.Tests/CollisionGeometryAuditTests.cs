// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Physics;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class CollisionGeometryAuditTests
    {
        readonly ITestOutputHelper output;
        public CollisionGeometryAuditTests(ITestOutputHelper output) { this.output = output; }

        [GameDataFact]
        public void TempleAndOtherLevelsKeepCollisionSourcesAccountedFor()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string dir in new[] { "stemple", "eriv", "market", "faith" })
            {
                LevelTerrain level = LevelLoader.Load(fs, dir);
                LevelObjects objects = LevelObjects.Load(fs, dir, null);
                ObModelCache models = new ObModelCache(fs, dir);
                int bodies = 0, missing = 0, hidden = 0;
                byte region = dir == "stemple" ? (byte)1 : level.RegionAt(level.StartPoint().X, level.StartPoint().Y);
                foreach (ObjectPlacement p in objects.Placements)
                {
                    string name = objects.ModelName(p.ModelIndex);
                    string path = "levels/" + dir + "/" + name + ".col";
                    if (!fs.Exists(path)) path = "data/" + name + ".col";
                    if (!fs.Exists(path)) continue;
                    CollisionWorld world = new CollisionWorld();
                    world.AddStatic(ColFile.Parse(fs.ReadAllText(path), name), p);
                    int count = world.Polygons.Count + world.Circles.Count;
                    if (count == 0) continue;
                    bodies += count;
                    ObModel model = models.Get(name);
                    ObjectMesh mesh = new ObjectMesh();
                    if (model != null) ObjectMeshBuilder.AddPlacement(mesh, level.Map, model, p);
                    int vertices = 0;
                    for (int page = 0; page < TerrainMesh.PageCount; page++)
                        vertices += mesh.OneSided.Triangles[page].Count + mesh.TwoSided.Triangles[page].Count;
                    if (vertices == 0)
                    {
                        missing += count;
                        output.WriteLine(dir + " missing geometry: " + name + " at " + p.X + "," + p.Y);
                    }
                    if (!ObjectMeshBuilder.PlacementVisible(region, (byte)p.Region, model)) hidden += count;
                }
                // Original 0x58f810 deliberately creates invisible obstacles from invis.dat and hcoll.dat.
                // Count them separately: a blanket assertion that all collision is drawn would be false in the original.
                byte[] hcoll = OriginalBugFixes.CollisionHcoll(level, objects);
                int invis = 0, hand = 0, features = 0;
                for (int y = 0; y < level.Map.Height - 1; y++)
                for (int x = 0; x < level.Map.Width - 1; x++)
                {
                    int ey, ex, i = y * level.Map.Width + x;
                    byte shape = TerrainCollision.CellShape(level.Map, level.Features, hcoll, objects.Invis, x, y, out ey, out ex);
                    if (dir == "stemple" && x == 43 && ((y >= 28 && y <= 31) || (y >= 40 && y <= 43)))
                        Assert.Equal(TerrainCollision.Open, shape);
                    if (shape == TerrainCollision.Open) continue;
                    if (objects.Invis != null && objects.Invis[i * 4] != 0) invis++;
                    else if (level.Map.Cells[i].FeatureMask == 0) hand++;
                    else features++;
                }
                output.WriteLine(string.Format("{0}: object bodies {1}, missing geometry {2}, outside region {3}: {4}; terrain cells: features {5}, authored invisible {6}, hand flagged without feature {7}",
                    dir, bodies, missing, region, hidden, features, invis, hand));
                Assert.Equal(0, missing);
            }
        }

        [GameDataFact]
        public void MortanAltarInvisibleStripIsAuthoredInOriginalData()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain raw = LevelTerrain.Load(fs, "stemple", null);
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            int i = 31 * raw.Map.Width + 38;
            Assert.Equal(0, raw.Map.Cells[i].FeatureMask);
            Assert.Equal(new byte[] { 1, 2, 96, 0 }, new ArraySegment<byte>(objects.Invis, i * 4, 4).ToArray());
            int ey, ex;
            Assert.Equal(2, TerrainCollision.CellShape(raw.Map, raw.Features, objects.Hcoll, objects.Invis, 38, 31, out ey, out ex));
            Assert.Equal(96, ey);
            Assert.Equal(2, ex);
            Assert.Equal(new[] { 9982, 7936, 9983, 8191 }, TerrainCollision.CellRects(38, 31, 2, ey, ex)[0]);
        }
    }
}
