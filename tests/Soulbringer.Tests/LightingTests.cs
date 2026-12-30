// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Camera;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Terrain light, point lights, feature-face corner light, current region and the camera's region pull-in
    // (docs/mechanics/lighting.md, docs/formats/terrain.md, docs/mechanics/camera.md A6 c).
    public class LightingTests
    {
        static LevelTerrain FlatLevel(int size, int height)
        {
            MapFile m = new MapFile();
            m.Width = size;
            m.Height = size;
            m.Cells = new MapCell[size * size];
            for (int i = 0; i < m.Cells.Length; i++)
            {
                m.Cells[i] = new MapCell();
                m.Cells[i].Height = height;
            }
            LevelTerrain level = new LevelTerrain();
            level.Directory = "test";
            level.Map = m;
            level.Features = new MapCellFeature[0];
            level.FaceUvs = new FaceUv[] { new FaceUv() };
            level.Rom = new RomFile();
            return level;
        }

        [Fact]
        public void FalloffIsIntensityMinusDistanceSquaredOver2048()
        {
            Assert.Equal(32, LightGrid.Falloff(0, 0, 32));
            Assert.Equal(24, LightGrid.Falloff(128, 0, 32));     // 16384 >> 11 = 8
            Assert.Equal(0, LightGrid.Falloff(256, 0, 32));      // radius sqrt(2048 * 32) = 256
            Assert.Equal(0, LightGrid.Falloff(300, 300, 32));
        }

        [Fact]
        public void PointLightBrightensTheFourByFourVerticesAroundIt()
        {
            LevelTerrain level = FlatLevel(16, 100);
            level.Map.Cells[5 * 16 + 5].Shade = 120;
            LightGrid g = new LightGrid(level.Map, level.Features);
            g.Add(5 * 256 + 128, 5 * 256 + 128, 100, 32);
            // Vertex (5, 5) is 181 units away: 32 - 32768 / 2048 = 16, clamped at 127.
            Assert.Equal(127, g.Shade[5 * 16 + 5]);
            Assert.Equal(16, g.Shade[6 * 16 + 6]);
            Assert.Equal(0, g.Shade[4 * 16 + 4]);    // inside the 4x4 block but beyond the radius
            Assert.Equal(0, g.Shade[8 * 16 + 8]);    // outside the block
            // One frame only: Apply restores the base before the (now empty) light list.
            g.Apply();
            Assert.Equal(0, g.Shade[6 * 16 + 6]);
            Assert.Equal(120, g.Shade[5 * 16 + 5]);
        }

        [Fact]
        public void LightHighAboveTheGroundIsWeaker()
        {
            LevelTerrain level = FlatLevel(16, 0);
            LightGrid g = new LightGrid(level.Map, level.Features);
            g.Add(1280, 1280, 512, 32);              // I = 32 - 32 * 512 / 1024 = 16
            Assert.Equal(16, g.Shade[5 * 16 + 5]);
            g.Apply();
            g.Add(1280, 1280, 2000, 32);             // above 1024: no light
            Assert.Equal(0, g.Shade[5 * 16 + 5]);
        }

        [Fact]
        public void FireFlickersBetween28And35()
        {
            LevelTerrain level = FlatLevel(16, 0);
            LightGrid g = new LightGrid(level.Map, level.Features);
            g.Lights.Add(new PointLight(1280, 1280, 0, LightGrid.FireIntensity, true, "test"));
            int min = 999, max = -999;
            for (int i = 0; i < 500; i++)
            {
                g.Update(1.0);
                int v = g.Shade[5 * 16 + 5];
                if (v < min) min = v;
                if (v > max) max = v;
            }
            Assert.Equal(28, min);
            Assert.Equal(35, max);
        }

        [Fact]
        public void TempSetupVignetteAddsTheFiresForANewGame()
        {
            LevelTerrain level = FlatLevel(16, 300);
            string script = "VIG Other FALSE\n\tAddBigFire 1 1\nEND\n\nVIG TempSetup FALSE\n" +
                "\t//AddBigFire 9 9 commented out\n\tAddBigFire 1416 2712\n" +
                "\tIF !f_CRUX_DEAD\n\t\tFX_Torch 100 200 1024\n\tELSE\n\t\tAddBigFire 5 5\n\tENDIF\n" +
                "\tIF gt_DONE\n\t\tAddBigFire 6 6\n\tENDIF\nEND\n";
            // The script engine runs the vignette (it replaced the LevelSetupLights stopgap).
            PlaySession s = new PlaySession();
            s.Level = level;
            s.Ground = new LevelGround(level);
            s.Lights = new LightGrid(level.Map, level.Features);
            Soulbringer.Scripting.ScriptWorld w = new Soulbringer.Scripting.ScriptWorld(s);
            w.Engine.AddFile(Soulbringer.Scripting.ScriptFile.Parse(script.Replace("\n", "\r\n"), "t.s"));
            w.Engine.RunBlock(w.Engine.FindVig("TempSetup"));
            List<PointLight> lights = s.Lights.Lights;
            Assert.Equal(2, lights.Count);
            Assert.Equal(1416, lights[0].X);
            Assert.Equal(300 + LightGrid.FireHeight, lights[0].Z);
            Assert.Equal(LightGrid.FireIntensity, lights[0].Intensity);
            Assert.True(lights[0].Flicker);
            Assert.Equal(1024, lights[1].Z);
        }

        [Fact]
        public void FeatureWallVerticesTakeTheLightOfTheirOwnCorner()
        {
            LevelTerrain level = FlatLevel(4, 0);
            MapCellFeature f = new MapCellFeature();
            f.Shape = FeatureShape.StripEast;
            f.ExtentX = 64;
            for (int i = 0; i < 4; i++)
                f.VertexHeight[i] = 200;
            level.Features = new MapCellFeature[] { f };
            MapCell c = level.Map.Cells[1 * 4 + 1];
            c.FeatureMask = 0x01;                     // north wall only: top (256,0)-(192,0)
            c.FeatureIndex = 0;
            level.Map.Cells[1 * 4 + 1].Shade = -100;  // NW corner (dark)
            level.Map.Cells[1 * 4 + 2].Shade = 40;    // NE corner
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, 0);
            int walls = 0;
            foreach (TerrainVertex v in mesh.Triangles[0])
            {
                if (v.Position.Z < 200)
                    continue;   // ground vertices
                walls++;
                Assert.Equal(VertexLight.GridVertex, v.LightFrom);
                Assert.Equal(1 * 4 + 2, v.LightVertex);   // both top corners lie on the strip's east side
                Assert.Equal(40, v.Shade);
            }
            Assert.True(walls > 0);
        }

        [Fact]
        public void CurrentRegionFollowsTheHero()
        {
            LevelTerrain level = FlatLevel(16, 0);
            level.Rom.Region[3 * 16 + 4] = 1;
            PlaySession s = new PlaySession();
            s.Level = level;
            s.Ground = new LevelGround(level);
            s.Teleport(4 * 256 + 128, 3 * 256 + 128, 0);
            Assert.Equal(1, s.CurrentRegion);
            s.Teleport(2 * 256, 2 * 256, 0);
            Assert.Equal(0, s.CurrentRegion);
        }

        [Fact]
        public void CameraEyeIsPulledInToTheTargetsRegion()
        {
            LevelTerrain level = FlatLevel(64, 0);
            // A room of region 1: cells x 10..20, y 10..20.
            for (int y = 10; y <= 20; y++)
                for (int x = 10; x <= 20; x++)
                    level.Rom.Region[y * 64 + x] = 1;
            FollowCamera cam = new FollowCamera();
            Vec3 hero = new Vec3(15 * 256, 15 * 256, 0);
            cam.SnapTo(hero, 0, null);
            float far = cam.Eye.Y - cam.Target.Y;
            Assert.True(far > 1900);                  // no regions: the eye stays 2048 behind
            cam.Regions = level;
            cam.SnapTo(hero, 0, null);
            float dx = cam.Eye.X - cam.Target.X, dy = cam.Eye.Y - cam.Target.Y, dz = cam.Eye.Z - cam.Target.Z;
            Assert.True(cam.Eye.Y < 21 * 256);        // still inside the room (yaw 0: eye south, +y)
            Assert.True(cam.Eye.Y > 20 * 256 - 64);
            Assert.Equal(CameraSettings.BaseDistance, (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz), 1);
        }
    }
}
