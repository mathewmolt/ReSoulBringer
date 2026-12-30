// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The remaining dynamic lights of docs/mechanics/lighting.md A9: Secubolt trails, Flaming Sword (player flicker
    // light and 3x3 spark lights), Flare's ground pulse lights, FX_Lava's timed flicker, level fires.
    public class EffectLightTests
    {
        static byte[] image;
        static byte[] Image()
        {
            if (image == null) image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            return image;
        }

        // Reads a 32-bit value from the shipped executable's image (data only; nothing is run).
        static uint Dword(uint address)
        {
            byte[] img = Image();
            using (var stream = new System.IO.MemoryStream(img))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream))
            {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders)
                {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    return BitConverter.ToUInt32(img, (int)(section.PointerToRawData + rva - section.VirtualAddress));
                }
            }
            throw new Exception("Address is not in the original image");
        }

        static float Float(uint address)
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(Dword(address)), 0);
        }

        // `mov dword [esp+0xc], imm32` (C7 44 24 0C imm) right before the call to the light routine.
        static void AssertIntensityImmediate(uint movAddress, int expected)
        {
            Assert.Equal(0x0c2444c7u, Dword(movAddress));
            Assert.Equal((uint)expected, Dword(movAddress + 4));
        }

        [GameDataFact]
        public void LightConstantsMatchTheShippedExecutable()
        {
            // The five Secubolt trail callbacks: Spirit, Water, Air, Earth, Fire.
            AssertIntensityImmediate(0x571317, CombatSystem.SecuboltTrailLightIntensity);
            AssertIntensityImmediate(0x571cc7, CombatSystem.SecuboltTrailLightIntensity);
            AssertIntensityImmediate(0x572247, CombatSystem.SecuboltTrailLightIntensity);
            AssertIntensityImmediate(0x5727c7, CombatSystem.SecuboltTrailLightIntensity);
            AssertIntensityImmediate(0x572d47, CombatSystem.SecuboltTrailLightIntensity);
            // Flaming Sword spark 0x4e6d20 -> map_add_point_light_shade_b, intensity 2.
            AssertIntensityImmediate(0x4e6e19, CombatSystem.SwordSparkLightIntensity);
            // Firefly wisp 0x5b5350: 0x1e.
            AssertIntensityImmediate(0x5b547a, 30);
            // FX_Lava's light 0x4f3d70 and the torch 0x4f3eb0 flicker with 0x20.
            AssertIntensityImmediate(0x4f3e66, LightGrid.FireIntensity);
            AssertIntensityImmediate(0x4f3fa9, LightGrid.FireIntensity);
            // FX_Lava lifetime: 10 + trunc(rand * 10.0 * 2^-15).
            Assert.Equal(ScriptWorld.LavaLightTime, Float(0x368889c));
            Assert.Equal(1.0f / 32768, Float(0x36888a0));
            // Flare spark death 0x4f5bd0: C7 40 48 <100.0f> and +0x58 = 0x575630; pulse peak 50 at 0x368e330 / 0x368e338.
            Assert.Equal(ParticleSystem.PulseLightTimer, Float(0x4f5c2f));
            Assert.Equal(0x575630u, Dword(0x4f5c43));
            Assert.Equal(ParticleSystem.PulseLightPeak, Float(0x368e330));
            Assert.Equal(0f, Float(0x368e334));
            Assert.Equal(ParticleSystem.PulseLightPeak, Float(0x368e338));
            // The light-source table's player entry name "P" (0x3686760).
            Assert.Equal(0x50u, Dword(0x3686760));
        }

        static LightGrid Flat()
        {
            MapFile m = new MapFile();
            m.Width = m.Height = 16;
            m.Cells = new MapCell[256];
            for (int i = 0; i < 256; i++) m.Cells[i] = new MapCell();
            return new LightGrid(m, new MapCellFeature[0]);
        }

        [Fact]
        public void FlickerStaysInSevenEighthsToNineEighths()
        {
            LightGrid g = Flat();
            int min = 999, max = -999;
            for (int i = 0; i < 4000; i++)
            {
                g.Apply();
                g.AddFlicker(1280, 1280, 0, LightGrid.FireIntensity);
                int v = g.Shade[5 * 16 + 5];
                min = Math.Min(min, v);
                max = Math.Max(max, v);
            }
            Assert.Equal(28, min);      // 32 - 4 + 0
            Assert.Equal(35, max);      // 32 - 4 + 7
            min = 999; max = -999;
            for (int i = 0; i < 4000; i++)
            {
                g.Apply();
                g.AddFlicker(1280, 1280, 0, CombatSystem.SwordLightIntensity);
                int v = g.Shade[5 * 16 + 5];
                min = Math.Min(min, v);
                max = Math.Max(max, v);
            }
            Assert.Equal(56, min);      // 64 - 8 + 0
            Assert.Equal(71, max);      // 64 - 8 + 15
        }

        [Fact]
        public void ThreeByThreeLightCoversTheCellCornerAndTheTwoEastAndSouth()
        {
            LightGrid g = Flat();
            g.Add3x3(1300, 1290, 0, 40);
            // Vertices 5..7 x 5..7; falloff d^2 / 512.
            Assert.Equal(40 - (20 * 20 + 10 * 10) / 512, g.Shade[5 * 16 + 5]);                  // 40
            Assert.Equal(Math.Max(0, 40 - (236 * 236 + 10 * 10) / 512), g.Shade[5 * 16 + 6]);    // 0 (108 > 40)
            Assert.Equal(0, g.Shade[4 * 16 + 4]);                                                 // not lit (west/north)
            g.Apply();
            g.Add3x3(1290, 1290, 0, 120);
            Assert.Equal(120 - (10 * 10 + 10 * 10) / 512, g.Shade[5 * 16 + 5]);                 // 120
            Assert.Equal(120 - (246 * 246 + 10 * 10) / 512, g.Shade[5 * 16 + 6]);               // 2
            Assert.Equal(0, g.Shade[5 * 16 + 7]);
            Assert.Equal(0, g.Shade[5 * 16 + 4]);
            // The 4x4 light of the same intensity reaches the west/north vertex too (d^2 / 2048).
            g.Apply();
            g.Add(1290, 1290, 0, 120);
            Assert.Equal(120 - (266 * 266 + 10 * 10 >> 11), g.Shade[5 * 16 + 4]);
        }

        [Fact]
        public void FlarePulseLightRisesToFiftyAndBack()
        {
            Assert.Equal(0, ParticleSystem.PulseIntensity(100));
            Assert.Equal(25, ParticleSystem.PulseIntensity(75));
            Assert.Equal(50, ParticleSystem.PulseIntensity(50));
            Assert.Equal(49, ParticleSystem.PulseIntensity(49.5f));
            Assert.Equal(10, ParticleSystem.PulseIntensity(10.9f));
            Assert.Equal(0, ParticleSystem.PulseIntensity(0));
        }

        [Fact]
        public void TimedLightIsLitUntilItsTimerWouldDropBelowZero()
        {
            LightGrid g = Flat();
            PointLight l = new PointLight(1280, 1280, 0, LightGrid.FireIntensity, false, "FX_Lava");
            l.Remaining = 12;
            g.Lights.Add(l);
            int lit = 0;
            for (int i = 0; i < 40; i++)
            {
                g.Update(1.0);
                if (g.Shade[5 * 16 + 5] != 0) lit++;
            }
            Assert.Equal(13, lit);      // timer 12, 11, ..., 0 lit; 0 - 1 < 0 removes it
            Assert.Empty(g.Lights);
        }

        // FX_Lava a 321 (barrowin's lava loop): a timed flickering light at the rect's centre, 321 over the ground.
        [GameDataFact]
        public void FxLavaAddsATimedFlickerLightAtTheRectCentre()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "barrowin");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "barrowin", null));
            s.Lights.Lights.Clear();
            ScriptWorld w = new ScriptWorld(s);
            w.Engine.AddFile(ScriptFile.Parse("VIG T FALSE\r\n\tFX_Lava a 321\r\n\tFX_Lava nosuchrect 321\r\nEND\r\n", "t.s"));
            w.Engine.RunBlock(w.Engine.FindVig("T"));
            Assert.Single(s.Lights.Lights);
            PointLight l = s.Lights.Lights[0];
            Formats.Level.PointRecord a = s.FindPoint("a");
            int x = (int)(a.X + a.W * 0.5), y = (int)(a.Y + a.H * 0.5);
            Assert.Equal(x, l.X);
            Assert.Equal(y, l.Y);
            Assert.Equal(TerrainHeight.HeightAt(level.Map, level.Features, x, y) + 321, l.Z);
            Assert.True(l.Flicker);
            Assert.Equal(LightGrid.FireIntensity, l.Intensity);
            Assert.InRange(l.Remaining, 10, 19);
            for (int i = 0; i < 25; i++) s.Lights.Update(1.0);
            Assert.Empty(s.Lights.Lights);
        }

        // A level fire (eriv's hearth, AddBigFire 1416 2712, light at ground + 25) adds the flicker formula at a vertex.
        [GameDataFact]
        public void LevelFireAddsTheFlickerFormulaAtItsVertices()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Lights.Lights.Clear();
            // The level's own TempSetup vignette places the fire.
            ScriptWorld w = new ScriptWorld(s);
            w.Engine.AddFile(ScriptFile.Parse(fs.ReadAllBytes("data/script/eriv.s"), "eriv.s"));
            w.Engine.RunBlock(w.Engine.FindVig("TempSetup"));
            PointLight fire = null;
            foreach (PointLight l in s.Lights.Lights)
                if (l.Source == "AddBigFire" && l.X == 1416 && l.Y == 2712) fire = l;
            Assert.NotNull(fire);
            Assert.True(fire.Flicker);
            Assert.Equal(TerrainHeight.HeightAt(level.Map, level.Features, 1416, 2712) + LightGrid.FireHeight, fire.Z);
            s.Lights.Lights.Clear();
            s.Lights.Lights.Add(fire);
            int ground = TerrainHeight.HeightAt(level.Map, level.Features, 1416, 2712);
            int vx = 1416 / 256, vy = 2712 / 256;     // the fire's own cell corner
            int index = vy * s.Lights.Width + vx;
            int dx = vx * 256 - 1416, dy = vy * 256 - 2712;
            int seenMin = 999, seenMax = -999;
            for (int i = 0; i < 2000; i++)
            {
                s.Lights.Apply();
                int add = s.Lights.Shade[index] - s.Lights.Base[index];
                seenMin = Math.Min(seenMin, add);
                seenMax = Math.Max(seenMax, add);
            }
            // I = 28..35 (flicker), weakened by the 25 units over the ground, then the 4x4 falloff; clamp 127.
            int lo = 999, hi = -999;
            for (int flick = 28; flick <= 35; flick++)
            {
                int diff = fire.Z - ground;
                int I = diff > 0 ? (int)(flick - 0.0009765625 * diff * flick) : flick;
                int v = Math.Min(127, s.Lights.Base[index] + LightGrid.Falloff(dx, dy, I)) - s.Lights.Base[index];
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
            Assert.Equal(lo, seenMin);
            Assert.Equal(hi, seenMax);
            Assert.True(hi > 0);
        }
    }
}
