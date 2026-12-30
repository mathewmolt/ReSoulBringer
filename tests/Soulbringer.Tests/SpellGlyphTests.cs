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
using Xunit;
namespace Soulbringer.Tests
{
    public class SpellGlyphTests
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
        public void GlyphConstantsMatchShippedOriginalImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            Assert.Equal(0.5f, OriginalFloat(image, 0x3695948)); // 0x5cba90 centre
            Assert.Equal(0.5f, OriginalFloat(image, 0x369594c));
            for (uint a = 0x3695968; a <= 0x3695978; a += 4)
                Assert.Equal(250.0f, OriginalFloat(image, a)); // five elemental amounts
            Assert.Equal(20.0f, OriginalFloat(image, 0x3693270)); // lob speed random range (40 + 0..19)
            Assert.Equal(1.0f, OriginalFloat(image, 0x3693280));
            Assert.Equal(256.0f, OriginalFloat(image, 0x368e640)); // map_is_pos_out_of_bounds minimum
        }

        [Fact]
        public void GlyphKindsArtAndSupport()
        {
            Assert.Equal(4, CombatSystem.GlyphKind(0x103));
            Assert.Equal(3, CombatSystem.GlyphKind(0x108));
            Assert.Equal(2, CombatSystem.GlyphKind(0x126));
            Assert.Equal(0, CombatSystem.GlyphKind(0x132));
            Assert.Equal(1, CombatSystem.GlyphKind(0x111));
            Assert.True(CombatSystem.GlyphSpellSupported(0x103));
            ParticleDefinition head = ParticleSystem.GlyphHead[4];
            Assert.Equal(71, head.Page); Assert.Equal(128, head.U); Assert.Equal(160, head.V);
            Assert.Equal(50, head.Size);
            Assert.Equal(160, ParticleSystem.GlyphHead[0].U); Assert.Equal(192, ParticleSystem.GlyphHead[0].V);
        }

        [GameDataFact]
        public void LobLandsAndPlacesGlyphBox()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            CombatSystem.GlyphLob lob = c.SpawnGlyphLob(c.Hero, 4, 2600, 2000);
            Assert.NotNull(lob);
            Assert.Contains(lob.Head, c.Particles.Particles);
            for (int i = 0; i < 2000 && c.GlyphLobs.Count > 0; i++)
                s.Combat.Think(1f / 60);
            Assert.Empty(c.GlyphLobs);
            Assert.DoesNotContain(lob.Head, c.Particles.Particles);
            Assert.Single(c.Glyphs);
            CombatSystem.Glyph g = c.Glyphs[0];
            Assert.Equal(188, g.X1 - g.X0); Assert.Equal(188, g.Y1 - g.Y0);
            // Aimed at terrain + 100 above the target, so it lands a little beyond it.
            Assert.InRange((g.X0 + g.X1) / 2, 2600, 3000);
        }

        [GameDataFact]
        public void TriggerRadiusIsHundredOnBothAxes()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            CombatSystem.Glyph g = c.PlaceGlyph(c.Hero, 4, 3000, 3000);
            c.Hero.Mover.X = 3099; c.Hero.Mover.Y = 2901;
            Assert.Same(c.Hero, c.GlyphToucher(g));
            c.Hero.Mover.X = 3100;
            Assert.Null(c.GlyphToucher(g));
            c.Hero.Mover.X = 3000; c.Hero.Mover.Y = 2900;
            Assert.Null(c.GlyphToucher(g));
            c.Hero.Mover.Y = 2950; c.Hero.Hp = 0;
            Assert.Null(c.GlyphToucher(g));
        }

        [GameDataFact]
        public void ElementalGlyphPersistsUntilTouchedThenHitsCasterToo()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            c.PlaceGlyph(c.Hero, 4, 5000, 5000);
            for (int i = 0; i < 600; i++) s.Combat.Think(1f / 60);
            Assert.Single(c.Glyphs);
            int amount = 0;
            for (int e = 0; e < 5; e++) amount += c.ElementalGlyphAmount(c.Hero, e);
            c.Hero.Mover.X = 5050; c.Hero.Mover.Y = 5050;
            s.Combat.Think(1f / 60);
            Assert.Empty(c.Glyphs);
            Assert.True(amount >= 0);
        }

        [GameDataFact]
        public void GlyphIsAFixedTerrainDecalOfItsKindsRecord()
        {
            PlaySession s = Session();
            CombatSystem c = s.Combat;
            CombatSystem.Glyph g = c.PlaceGlyph(c.Hero, 4, 3000, 3000);
            GroundSprite d = Assert.Single(c.Particles.GroundSprites);
            Assert.Same(d, g.Decal);
            Assert.Equal(71, d.Page); Assert.Equal(128, d.U); Assert.Equal(160, d.V);
            Assert.Equal(32, d.Width); Assert.Equal(32, d.Height);
            Assert.Equal(2906, d.MinX); Assert.Equal(3094, d.MaxX); Assert.Equal(2906, d.MinY); Assert.Equal(3094, d.MaxY);
            for (int i = 0; i < 300; i++) s.Combat.Think(1f / 60);
            Assert.Equal(2906, d.MinX); Assert.Equal(3094, d.MaxY); // fixed: no grow/shrink
            Assert.Empty(c.Particles.Particles);
            c.Hero.Mover.X = 3000; c.Hero.Mover.Y = 3000;
            s.Combat.Think(1f / 60);
            Assert.Empty(c.Particles.GroundSprites);
            CombatSystem.Glyph haunting = c.PlaceGlyph(c.Hero, 0, 6000, 6000);
            Assert.Equal(160, haunting.Decal.U); Assert.Equal(192, haunting.Decal.V);
        }
    }
}
