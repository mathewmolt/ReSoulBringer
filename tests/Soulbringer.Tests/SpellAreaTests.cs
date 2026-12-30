// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
namespace Soulbringer.Tests
{
    public class SpellAreaTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.World.Mana = 10000; s.World.Player.Stats.Base[4] = 100;
            return s;
        }
        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing spell " + id);
        }
        static byte[] Section(byte[] image, uint address, out int offset)
        {
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint rva = address - 0x400000;
                foreach (var section in pe.PEHeaders.SectionHeaders) {
                    if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                    offset = (int)(section.PointerToRawData + rva - section.VirtualAddress);
                    return image;
                }
            }
            throw new Exception("Address is not in the original initialized image");
        }
        static float OriginalFloat(byte[] image, uint address) { int o; return BitConverter.ToSingle(Section(image, address, out o), o); }
        static double OriginalDouble(byte[] image, uint address) { int o; return BitConverter.ToDouble(Section(image, address, out o), o); }
        static void Release(PlaySession s, int id, float x, float y)
        {
            SpellCast cast = new SpellCast { Action = Spell(s, id), X = x, Y = y };
            Assert.True(s.Combat.ReleaseAreaForTest(s.Combat.Hero, cast));
        }

        [GameDataFact]
        public void AreaConstantsMatchOriginalExecutable()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(0.5f, OriginalFloat(image, 0x36766a0));   // Holy Presence emitter scale
            Assert.Equal(20f, OriginalFloat(image, 0x36766a8));    // Holy Presence hostile intensity
            Assert.Equal(10f, OriginalFloat(image, 0x368e504));    // Wall of Screams hostile intensity
            Assert.Equal(10f, OriginalFloat(image, 0x368e4c8));    // Wall of Elements spirit hostile intensity
            Assert.Equal(256f, OriginalFloat(image, 0x368e4f8));   // wall hit box prefilter
            Assert.Equal(200f, OriginalFloat(image, 0x369237c));   // wall height clamp
            foreach (uint b in new uint[] { 0x3691c30, 0x3692220 }) {
                Assert.Equal(0.1963287375, OriginalDouble(image, b));
                Assert.Equal(1.5706299, OriginalDouble(image, b + 8));
                Assert.Equal(612.0, OriginalDouble(image, b + 0x40));
                Assert.Equal(0.09816436875, OriginalDouble(image, b + 0x70));
                Assert.Equal(512.0, OriginalDouble(image, b + 0x98));
            }
            Assert.Equal(0.028, OriginalDouble(image, 0x3691d20)); // Wall of Elements per-segment threshold
            Assert.Equal(0.028, OriginalDouble(image, 0x3691d28));
        }

        [GameDataFact]
        public void WallOfScreamsBuildsTwoRingsAndRoofThatRiseHoldAndSink()
        {
            PlaySession s = Session();
            Release(s, 0x10f, 3000, 3000);
            Assert.Equal(96, s.Combat.WallEntries.Count);
            CombatSystem.WallEntry inner = s.Combat.WallEntries[0];
            Assert.Equal(3000f, inner.X, 3); Assert.Equal(3512f, inner.Y, 3);
            Assert.Equal(3612f, s.Combat.WallEntries[1].Y, 3);
            Assert.Equal(3562f, s.Combat.WallEntries[2].Y, 1);
            Assert.Equal(96, s.Combat.Particles.Particles.Count); // inner, outer and roof quads
            Assert.All(s.Combat.Particles.Particles, p => Assert.Equal(70, p.Definition.Page));
            s.Combat.TickAreaForTest(10);   // fresh entries skip their first update
            Assert.Equal(0, inner.Top);
            for (int i = 0; i < 30; i++) s.Combat.TickAreaForTest(10);
            Assert.Equal(200, inner.Top);
            for (int i = 0; i < 170; i++) s.Combat.TickAreaForTest(10);
            Assert.Equal(96, s.Combat.WallEntries.Count);
            for (int i = 0; i < 21; i++) s.Combat.TickAreaForTest(10);
            Assert.Empty(s.Combat.WallEntries);
            Assert.Empty(s.Combat.Particles.Particles);
        }

        static void AssertCorner(Soulbringer.Maths.Vec3 c, double x, double y, double z)
        {
            Assert.Equal(x, c.X, 2); Assert.Equal(y, c.Y, 2); Assert.Equal(z, c.Z, 2);
        }

        // 0x52c880: end A = centre + (sin, cos)(a + 1.5706299) * w, top A ground + 0x2c; B opposite, top + 0x44.
        static void AssertUpright(FxParticle p, double x, double y, double a, double w, double topA, double topB)
        {
            double s = Math.Sin(a + 1.5706299) * w, c = Math.Cos(a + 1.5706299) * w;
            Assert.NotNull(p.Corners);
            AssertCorner(p.Corners[0], x + s, y + c, topA);
            AssertCorner(p.Corners[1], x - s, y - c, topB);
            AssertCorner(p.Corners[2], x - s, y - c, 0);
            AssertCorner(p.Corners[3], x + s, y + c, 0);
        }

        [GameDataFact]
        public void WallSegmentsAreUprightQuadsAndRoofsJoinTheirEdges()
        {
            PlaySession s = Session(); // no ground: terrain height 0
            Release(s, 0x10f, 3000, 3000);
            for (int i = 0; i < 6; i++) s.Combat.TickAreaForTest(10);
            CombatSystem.WallEntry inner = s.Combat.WallEntries[0], outer = s.Combat.WallEntries[1], roof = s.Combat.WallEntries[2];
            Assert.Equal(50, inner.Top);
            double w512 = Math.Tan(0.09816436875) * 512, w612 = Math.Tan(0.09816436875) * 612;
            AssertUpright(inner.Sprite, 3000, 3512, 0, w512, 50, 50);
            AssertUpright(outer.Sprite, 3000, 3612, 0, w612, 50, 50);
            // Step 5's segments lean around the ring.
            CombatSystem.WallEntry turned = s.Combat.WallEntries[15];
            double a = 5 * 0.1963287375;
            AssertUpright(turned.Sprite, turned.X, turned.Y, (float)a, w512, 50, 50);
            Assert.Equal(Math.Sin(a) * 512 + 3000, turned.X, 2);
            // 0x56a5f0: inner plus, inner minus, outer minus, outer plus at ground + 0x44.
            Assert.True(roof.Roof);
            Assert.Equal(50, roof.Top2);
            double s0 = Math.Sin(1.5706299);
            Assert.NotNull(roof.Sprite.Corners);
            AssertCorner(roof.Sprite.Corners[0], 3000 + s0 * w512, inner.Sprite.Corners[0].Y, 50);
            AssertCorner(roof.Sprite.Corners[1], 3000 - s0 * w512, inner.Sprite.Corners[1].Y, 50);
            AssertCorner(roof.Sprite.Corners[2], 3000 - s0 * w612, outer.Sprite.Corners[1].Y, 50);
            AssertCorner(roof.Sprite.Corners[3], 3000 + s0 * w612, outer.Sprite.Corners[0].Y, 50);
            int roofs = 0;
            foreach (CombatSystem.WallEntry e in s.Combat.WallEntries) if (e.Roof && e.Sprite != null && e.Sprite.Corners != null) roofs++;
            Assert.Equal(32, roofs);
        }

        [GameDataFact]
        public void TidalWaveAndRadianceDrawUprightQuads()
        {
            PlaySession s = Session();
            Release(s, 0x147, 3000, 3000);
            s.Combat.TickAreaForTest(1); s.Combat.TickAreaForTest(1);
            CombatSystem.WaveEntry w = s.Combat.WaveEntries[0];
            AssertUpright(w.Sprite, w.X, w.Y, 0, 128, w.Top, w.Top2);
            Assert.Equal(w.X + 128, w.Sprite.Corners[0].X, 1);

            PlaySession r = Session();
            SpellCast cast = new SpellCast { Action = Spell(r, 0x12b), Target = r.Combat.Hero };
            Assert.True(r.Combat.ReleaseAreaForTest(r.Combat.Hero, cast));
            for (int i = 0; i < 5; i++) r.Combat.TickAreaForTest(1);
            CombatSystem.RadianceEntry e = r.Combat.RadianceEntries[0]; // list is walked backwards; any entry
            Assert.True(e.Width > 0);
            AssertUpright(e.Sprite, e.X, e.Y, e.Angle, e.Width, e.Top, e.Top2);
            Assert.Equal(91, e.Sprite.Definition.Page);
        }

        [GameDataFact]
        public void WallOfSandHitsAnyBodyOnTheRingOnceForEarth25()
        {
            PlaySession s = Session();
            Fighter npc = new Fighter { Mover = new PlayerMover(), Profile = new Soulbringer.Formats.Text.CharacterProfile(), Good = true };
            npc.Anim = s.Combat.Hero.Anim;
            npc.Mover.X = 3000; npc.Mover.Y = 3512 + 60;
            s.Combat.Npcs.Add(npc);
            Release(s, 0x118, 3000, 3000);
            s.Combat.TickAreaForTest(1);
            Assert.Equal(100, npc.Hp);
            s.Combat.TickAreaForTest(1);
            Assert.True(npc.Hp < 100); // friendly persons are not spared by 0x57a0f0
            Assert.Equal(96 - 3, s.Combat.WallEntries.Count); // inner, outer and roof entries within 100
        }

        [GameDataFact]
        public void WallOfElementsLightsSegmentsByCasterElementValues()
        {
            PlaySession s = Session();
            for (int e = 0; e < 5; e++) s.World.ElementShares[e] = 0;
            s.World.ElementShares[SpellRules.Fire] = 0.1f; // 0.1 / 0.028 -> three Fire steps (12..14)
            Release(s, 0x141, 3000, 3000);
            Assert.Equal(9, s.Combat.WallEntries.Count);
            Assert.All(s.Combat.WallEntries, w => Assert.Equal(SpellRules.Fire, w.Element));
            Assert.Equal(Math.Sin(12 * 0.1963287375) * 512 + 3000, s.Combat.WallEntries[0].X, 2);
        }

        [GameDataFact]
        public void HolyPresenceAddsHealSparkBoxAndSkipsHostileOnHero()
        {
            PlaySession s = Session();
            SpellCast cast = new SpellCast { Action = Spell(s, 0x12f), Target = s.Combat.Hero };
            Assert.True(s.Combat.ReleaseAreaForTest(s.Combat.Hero, cast));
            ParticleSystem.ReleaseEmitter e = Assert.Single(s.Combat.Particles.ReleaseEmitters);
            Assert.Equal(8, e.Behaviour); Assert.Equal(0.5f, e.Rate); Assert.Equal(100, e.Remaining);
            Assert.Equal(0, s.Combat.Hero.ScrollFearSeconds);
        }
    
        [GameDataFact]
        public void TidalWaveAnchorsThreeRowsOnCellsAndMovesNorth()
        {
            PlaySession s = Session();
            Release(s, 0x147, 3000, 3000); // cell 11 - 4 = 7
            Assert.Equal(24, s.Combat.WaveEntries.Count);
            Assert.Equal(7 * 256 + 128, s.Combat.WaveEntries[0].X);
            Assert.Equal(7 * 256, s.Combat.WaveEntries[0].Y);
            Assert.Equal(7 * 256 + 64, s.Combat.WaveEntries[8].Y);
            Assert.Equal(32, s.Combat.WaveEntries[8].Top);
            s.Combat.TickAreaForTest(1); s.Combat.TickAreaForTest(1);
            Assert.Equal(7 * 256 + 20, s.Combat.WaveEntries[0].Y);
            Assert.InRange(s.Combat.WaveEntries[0].Top, 10, 19);
            for (int i = 0; i < 200 && s.Combat.WaveEntries.Count > 0; i++) s.Combat.TickAreaForTest(1);
            Assert.Empty(s.Combat.WaveEntries);
        }

        [GameDataFact]
        public void EarthquakeEmitsBoulderRocksForSixHundredSixtyUnits()
        {
            PlaySession s = Session();
            Release(s, 0x116, 3000, 3000);
            Assert.Single(s.Combat.QuakeEmitters);
            for (int i = 0; i < 67; i++) s.Combat.TickAreaForTest(10); // emission precedes the timer test
            Assert.Empty(s.Combat.QuakeEmitters);
            Assert.Equal(268, s.Combat.MagicProjectiles.Count);
            Assert.All(s.Combat.MagicProjectiles, p => {
                Assert.Equal(0x11e, p.ActionId); Assert.InRange(p.Magnitude, 20, 49);
                Assert.InRange(p.X, 2488, 3511); Assert.InRange(p.Vz, 10, 53); Assert.Equal(-2, p.Gravity);
            });
        }

        [GameDataFact]
        public void HolyRadianceRingExpandsSpinsAndBurstsAroundThePlayer()
        {
            PlaySession s = Session();
            SpellCast cast = new SpellCast { Action = Spell(s, 0x12b), Target = s.Combat.Hero };
            Assert.True(s.Combat.ReleaseAreaForTest(s.Combat.Hero, cast));
            Assert.Equal(32, s.Combat.RadianceEntries.Count);
            CombatSystem.RadianceEntry e = s.Combat.RadianceEntries[0];
            s.Combat.TickAreaForTest(1);
            for (int i = 0; i < 17; i++) s.Combat.TickAreaForTest(1);
            Assert.True(e.Spinning);
            Assert.Equal(4, e.FrameTime);
            int ticks = 0;
            while (s.Combat.RadianceEntries.Count > 0 && ticks < 1000) { s.Combat.TickAreaForTest(1); ticks++; }
            Assert.Empty(s.Combat.RadianceEntries);
            Assert.Empty(s.Combat.Particles.Particles);
        }
    }
}
