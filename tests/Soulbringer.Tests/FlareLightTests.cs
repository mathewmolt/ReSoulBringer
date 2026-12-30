// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Flare's point light and the elemental arrow trail lights (docs/mechanics/lighting.md A9).
    public class FlareLightTests
    {
        // Reads a 32-bit immediate from the shipped executable's image (data only; nothing is run).
        static uint OriginalDword(byte[] image, uint address)
        {
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream))
            {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders)
                {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    return BitConverter.ToUInt32(image, (int)(section.PointerToRawData + rva - section.VirtualAddress));
                }
            }
            throw new Exception("Address is not in the original image");
        }

        [GameDataFact]
        public void FlareAndArrowLightConstantsMatchTheShippedExecutable()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            // 0x5b6949: C7 44 24 0C 40 00 00 00  mov [esp+0xc], 0x40 (intensity arg of map_add_point_light_shade)
            Assert.Equal(0x0c2444c7u, OriginalDword(image, 0x5b6949));
            Assert.Equal((uint)CombatSystem.FlareLightIntensity, OriginalDword(image, 0x5b694d));
            // 0x5b66e4: C7 40 48 00 00 7A 44  mov [eax+0x48], 1000.0f (marker timer)
            Assert.Equal(0x48u, OriginalDword(image, 0x5b66e6) & 0xff);
            Assert.Equal(CombatSystem.FlareMarkerLifetime, BitConverter.ToSingle(BitConverter.GetBytes(OriginalDword(image, 0x5b66e7)), 0));
            // 0x5748d9: the Fire arrow trail's intensity 0x20
            Assert.Equal((uint)CombatSystem.ArrowTrailLightIntensity, OriginalDword(image, 0x5748dd));
        }

        [Fact]
        public void FlareLightAtAVertexFollowsTheOriginalFormula()
        {
            MapFile m = new MapFile();
            m.Width = m.Height = 16;
            m.Cells = new MapCell[256];
            for (int i = 0; i < 256; i++) m.Cells[i] = new MapCell();
            LightGrid g = new LightGrid(m, new MapCellFeature[0]);
            // Flare 256 above flat ground at (1380, 1330): I = trunc(64 - 64 * 256 / 1024) = 48.
            g.Add(1380, 1330, 256, CombatSystem.FlareLightIntensity);
            Assert.Equal(48 - (100 * 100 + 50 * 50 >> 11), g.Shade[5 * 16 + 5]);    // 42
            Assert.Equal(48 - (156 * 156 + 50 * 50 >> 11), g.Shade[5 * 16 + 6]);    // 35
            Assert.Equal(Math.Max(0, 48 - (100 * 100 + 206 * 206 >> 11)), g.Shade[6 * 16 + 5]);
            // On the ground the full 64: radius sqrt(2048 * 64) = 362 units.
            g.Apply();
            g.Add(1280, 1280, 0, CombatSystem.FlareLightIntensity);
            Assert.Equal(64, g.Shade[5 * 16 + 5]);
            Assert.Equal(64 - (256 * 256 >> 11), g.Shade[5 * 16 + 6]);              // 32
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Hero.Z = s.Ground.GroundHeight(2000, 2000);
            s.World.Mana = 10000;
            s.World.Player.Stats.Base[4] = 100;
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            s.Lights.Lights.Clear();   // only the flare's light
            return s;
        }

        static void Tick(PlaySession s)
        {
            s.Combat.Think(1f / 60);
            s.HeroAnim.Tick(1f / 60, s.Hero);
            s.Combat.AfterHero();
            s.Lights.Apply();
            s.Combat.LightEffects();
        }

        static sbyte[] Expected(PlaySession s, int x, int y, int z)
        {
            LightGrid g = new LightGrid(s.Level.Map, s.Level.Features);
            Array.Copy(s.Lights.Base, g.Base, g.Base.Length);
            g.Apply();
            g.Add(x, y, z, 0x40);
            // Fountain sparks that hit the ground leave pulse lights (0x4f5bd0 -> 0x575630).
            foreach (var l in s.Combat.Particles.PulseLights)
                g.Add(l.X, l.Y, l.Z, Soulbringer.Fx.ParticleSystem.PulseIntensity(l.Timer));
            return g.Shade;
        }

        [GameDataFact]
        public void FlareLightFollowsTheFlareThenStaysAtItsMarkerUntilTheTimerRunsOut()
        {
            PlaySession s = Session();
            ActionDef flare = null;
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == 0x10b) flare = a;
            Assert.True(s.Combat.StartSpell(s.Combat.Hero, flare, null, 2900, 2000));
            int flying = 0;
            float lastX = -1;
            for (int i = 0; i < 2000 && (s.Combat.MagicProjectiles.Count == 0 || !s.Combat.MagicProjectiles[0].Resting); i++)
            {
                Tick(s);
                if (s.Combat.MagicProjectiles.Count == 0 || s.Combat.MagicProjectiles[0].Resting) continue;
                MagicProjectile p = s.Combat.MagicProjectiles[0];
                Assert.Equal(Expected(s, (int)p.X, (int)p.Y, (int)p.Height), s.Lights.Shade);
                if (p.X != lastX) flying++;
                lastX = p.X;
            }
            Assert.True(flying > 5);
            MagicProjectile marker = s.Combat.MagicProjectiles[0];
            Assert.True(marker.Resting);
            // The marker lights where the flare died (0x5b6640 copies the dying entry's xyz), not at its drawn height.
            sbyte[] atMarker = Expected(s, (int)marker.X, (int)marker.Y, (int)marker.LightHeight);
            Assert.Equal(atMarker, s.Lights.Shade);
            Assert.NotEqual(s.Lights.Base, s.Lights.Shade);
            Tick(s);
            float step = marker.Age;                 // frame-time units per tick
            Assert.True(step > 0);
            int ticks = 1;
            while (s.Combat.MagicProjectiles.Count > 0 && ticks < 5000)
            {
                Tick(s);
                ticks++;
                if (s.Combat.MagicProjectiles.Count > 0) Assert.Equal(Expected(s, (int)marker.X, (int)marker.Y, (int)marker.LightHeight), s.Lights.Shade);
            }
            // Removed once 1000 frame-time units have run out (0x47c920), and the light with it.
            int expected = (int)Math.Ceiling(CombatSystem.FlareMarkerLifetime / step);
            Assert.InRange(ticks, expected - 1, expected + 1);
            Assert.Equal(s.Lights.Base, s.Lights.Shade);
        }
    }
}
