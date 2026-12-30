// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Soulbringer.Formats.Gfx;
using Xunit;
namespace Soulbringer.Tests
{
    public class SpellWeatherTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            return s;
        }
        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing spell " + id);
        }
        static float OriginalFloat(byte[] image, uint address)
        {
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders) {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    return BitConverter.ToSingle(image, (int)(section.PointerToRawData + rva - section.VirtualAddress));
                }
            }
            throw new Exception("Address is not in the original initialized image");
        }

        [GameDataFact]
        public void WeatherConstantsMatchShippedOriginalImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(1000f, OriginalFloat(image, 0x36769e4)); // Frost box half-size
            Assert.Equal(0.5f, OriginalFloat(image, 0x36769f4)); // Frost rate
            Assert.Equal(1000f, OriginalFloat(image, 0x3676a20)); // Firestorm box
            Assert.Equal(0.1f, OriginalFloat(image, 0x3676a30)); // Firestorm rate
            Assert.Equal(2048f, OriginalFloat(image, 0x3676a04)); // Stone Rain height
            Assert.Equal(512f, OriginalFloat(image, 0x3676a08)); // Stone Rain box
            Assert.Equal(0.1f, OriginalFloat(image, 0x3676a18)); // Stone Rain rate
            Assert.Equal(64f, OriginalFloat(image, 0x3686b78)); // Frost z jitter
            Assert.Equal(10f, OriginalFloat(image, 0x3686b80)); // Frost size random
            Assert.Equal(2048f, OriginalFloat(image, 0x3686b94)); // Firestorm drop height
            Assert.Equal(ParticleSystem.FrostSpark.SizeRandom, OriginalFloat(image, 0x3686b80));
        }

        static void Release(PlaySession s, int id, float x, float y)
        {
            s.Combat.ReleaseSharedSpellForTest(s.Combat.Hero, new SpellCast { Action = Spell(s, id), X = x, Y = y });
        }

        [GameDataFact]
        public void FrostSpawnsStaticSparksInTwoThousandBoxForFourHundredNinetyFiveUnits()
        {
            PlaySession s = Session();
            Release(s, 0x13f, 5000, 5000);
            Assert.Single(s.Combat.WeatherEmitters);
            WeatherEmitter e = s.Combat.WeatherEmitters[0];
            Assert.Equal(4000, e.X0); Assert.Equal(6000, e.X1); Assert.Equal(495, e.Remaining);
            int total = 0;
            for (int i = 0; i < 600; i++) {
                int before = s.Combat.Particles.Particles.Count;
                s.Combat.TickWeatherForTest(1);
                total += s.Combat.Particles.Particles.Count - before;
            }
            Assert.Empty(s.Combat.WeatherEmitters);
            Assert.Equal(247, total);
            foreach (FxParticle p in s.Combat.Particles.Particles) {
                Assert.InRange(p.X, 4000, 6000); Assert.InRange(p.Y, 4000, 6000);
                Assert.InRange(p.Height, 0, 63); Assert.InRange(p.Size, 15, 24);
            }
        }

        [GameDataFact]
        public void FrostSparkOnABodyDealsWaterBurst()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("VICTIM", new Soulbringer.Formats.Text.CharacterProfile { Name = "victim" }, 5000, 5000, 0);
            npc.Hp = npc.HpMax = 1000; npc.Ai = FighterAi.None;
            Release(s, 0x13f, 5000, 5000);
            // Shrink the box so every spark lands on the victim.
            WeatherEmitter e = s.Combat.WeatherEmitters[0];
            e.X0 = e.X1 = 5000; e.Y0 = e.Y1 = 5000;
            for (int i = 0; i < 20; i++) s.Combat.TickWeatherForTest(1);
            Assert.True(npc.Hp != 1000 || !ScrollAllowed(s, npc));
        }
        static bool ScrollAllowed(PlaySession s, Fighter f) { return (Spell(s, 0x13f).Flags & 0x100) != 0 && f.Profile.Ints[7] == 0; }

        [GameDataFact]
        public void FirestormDropsFireballsFromTwoThousandAboveTheGround()
        {
            PlaySession s = Session();
            Release(s, 0x127, 5000, 5000);
            s.Combat.TickWeatherForTest(10);
            Assert.Single(s.Combat.MagicProjectiles);
            MagicProjectile f = s.Combat.MagicProjectiles[0];
            Assert.Equal(0x121, f.ActionId); Assert.Equal(2048, f.Height); Assert.Equal(-64, f.Vz); Assert.Equal(0, f.Gravity);
            Assert.InRange(f.X, 4000, 6000);
        }

        [GameDataFact]
        public void StoneRainDropsBouldersFromFlatBoxAboveTarget()
        {
            PlaySession s = Session();
            Release(s, 0x114, 5000, 5000);
            for (int i = 0; i < 100; i++) s.Combat.TickWeatherForTest(1);
            Assert.Equal(9, s.Combat.MagicProjectiles.Count);
            foreach (MagicProjectile b in s.Combat.MagicProjectiles) {
                Assert.Equal(0x11e, b.ActionId); Assert.Equal(2148, b.Height); Assert.Equal(-2, b.Gravity);
                Assert.InRange(b.X, 4488, 5512); Assert.InRange(b.Magnitude, 50, 149);
            }
            Assert.Empty(s.Combat.WeatherEmitters);
        }
    }
}
