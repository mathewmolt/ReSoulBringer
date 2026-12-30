// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;

namespace Soulbringer.Tests
{
    // The procedural skirt of skirt.ty9 characters (Andrus, Melissa, the merchants ...): fx_skirt_*.
    public class SkirtTests
    {
        static Limb L(int a, int b)
        {
            Limb l = new Limb();
            l.EndA = a;
            l.EndB = b;
            return l;
        }

        // The humanoid limbs 0..8 with the male SET.TY8 point indices; a person standing at the origin, facing +z.
        static void Standing(out LimbSkeleton sk, out Vec3[] pts)
        {
            sk = new LimbSkeleton();
            int[,] ab = { { 0, 3 }, { 5, 7 }, { 7, 9 }, { 6, 8 }, { 8, 10 }, { 12, 15 }, { 15, 17 }, { 13, 16 }, { 16, 18 } };
            for (int i = 0; i < 9; i++)
                sk.Limbs.Add(L(ab[i, 0], ab[i, 1]));
            pts = new Vec3[35];
            pts[5] = new Vec3(-20, 140, 0);   // right shoulder
            pts[6] = new Vec3(20, 140, 0);
            pts[12] = new Vec3(-10, 90, 0);   // right hip, knee, ankle
            pts[15] = new Vec3(-10, 50, 0);
            pts[17] = new Vec3(-10, 8, 0);
            pts[13] = new Vec3(10, 90, 0);
            pts[16] = new Vec3(10, 50, 0);
            pts[18] = new Vec3(10, 8, 0);
        }

        [Fact]
        public void SkirtDatDefaultsAndParse()
        {
            SkirtDat d = new SkirtDat();
            Assert.Equal(11.0f, d.TopRadius);
            Assert.Equal(12, d.Rotations);
            Assert.Equal(9, d.DrawnSections);
            SkirtDat s = SkirtDat.Parse("topradius=13\r\nmidradius=28\r\nbottomradius=34\r\ntopadjust=-0.12\r\nbottomadjust=0.3\r\n" +
                "verticalsections=10\r\nrotations=10\r\nstartsection=0\r\ndrawnsections=9\r\nstartrotation=0\r\ndrawnrotations=10\r\ntwist=0.35\r\n");
            Assert.Equal(13.0f, s.TopRadius);
            Assert.Equal(10, s.DrawnRotations);
            Assert.Equal(0.3f, s.BottomAdjust);
        }

        [Fact]
        public void RingsHangFromHipsToAnklesAroundTheLegs()
        {
            LimbSkeleton sk;
            Vec3[] pts;
            Standing(out sk, out pts);
            SkirtDat s = new SkirtDat();
            Vec3[] grid = SkirtMesh.Build(s, sk, pts);
            Assert.Equal(s.VerticalSections * s.Rotations, grid.Length);
            // First ring a little above the hips (top adjust -0.08 of the thigh), last near the ankles.
            for (int k = 0; k < s.Rotations; k++)
            {
                Assert.InRange(grid[k].Y, 90.0f, 95.0f);
                Assert.InRange(grid[(s.VerticalSections - 1) * s.Rotations + k].Y, 5.0f, 20.0f);
            }
            // Every point stays within the bottom radius of the leg line, and the hem ring encloses both legs.
            float maxX = -1000, minX = 1000;
            foreach (Vec3 p in grid)
                Assert.InRange(System.Math.Abs(p.Z), 0.0f, s.BottomRadius + 0.5f);
            for (int k = 0; k < s.Rotations; k++)
            {
                Vec3 p = grid[(s.VerticalSections - 1) * s.Rotations + k];
                maxX = System.Math.Max(maxX, p.X);
                minX = System.Math.Min(minX, p.X);
            }
            Assert.True(maxX > 10 + 20 && minX < -10 - 20);
        }

        [Fact]
        public void OnlyTheFacingHalfIsDrawnWithTexelsInsideTheQuad()
        {
            LimbSkeleton sk;
            Vec3[] pts;
            Standing(out sk, out pts);
            CharacterAssetSkirt skirt = new CharacterAssetSkirt();
            skirt.PageUv = new int[] { 253, 126, 253, 253, 190, 253, 190, 126 };
            skirt.AtlasUv = new float[] { 63, 0, 63, 127, 0, 127, 0, 0 };
            List<SkirtQuad> q = SkirtMesh.Quads(skirt, SkirtMesh.Build(skirt.Shape, sk, pts), new Vec3(0, 60, 1000));
            int all = skirt.Shape.DrawnSections * skirt.Shape.DrawnRotations;
            Assert.InRange(q.Count, all / 3, all * 2 / 3);
            foreach (SkirtQuad x in q)
            {
                for (int k = 0; k < 4; k++)
                {
                    Assert.True(x.Corners[k].Z > -1.0f || x.Shade < 0);
                    Assert.InRange(x.Uv[k * 2], 0.0f, 63.0f);
                    Assert.InRange(x.Uv[k * 2 + 1], 0.0f, 127.0f);
                }
                Assert.InRange(x.Shade, -18, 6);
            }
            // Far to near.
            for (int i = 1; i < q.Count; i++)
                Assert.True(q[i - 1].Depth >= q[i].Depth);
        }

        [GameDataFact]
        public void SkirtCharactersShipNoThighViews()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            CharacterDir andrus = CharacterDir.Load(fs, "levels/nforest/NF1/UncleAndrus", null);
            Assert.NotNull(andrus.Skirt);
            Assert.NotNull(andrus.SkirtShape);   // no skirt.dat: the constructor defaults
            Assert.Equal(11.0f, andrus.SkirtShape.TopRadius);
            Assert.Contains(34, andrus.PagesUsed());
            foreach (CharacterPart p in andrus.Parts)
                Assert.False(p.Name.ToLowerInvariant() == "uleg" || p.Name.ToLowerInvariant() == "ruleg");
            CharacterDir ls = CharacterDir.Load(fs, "levels/blood/BD1/Lightstealer", null);
            Assert.Equal(-0.5f, ls.SkirtShape.TopAdjust);   // its own skirt.dat (note the tab after midradius)
            Assert.Equal(28.0f, ls.SkirtShape.MidRadius);
        }
    }
}
