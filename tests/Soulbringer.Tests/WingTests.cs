// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;
using Soulbringer.Maths;
using Xunit;

namespace Soulbringer.Tests
{
    public class WingTests
    {
        [Fact]
        public void ShapeDefaultsAndOverrides()
        {
            WingDat defaults = new WingDat();
            Assert.Equal(3, defaults.Sections);
            Assert.Equal(new float[] { 1, 1, 1.2f, 1.4f }, defaults.SectionLengths);
            WingDat shape = WingDat.Parse("base[0]=0.3\nbase[1]=0.4\nbase[2]=0.5\nminfanangle=0.1\nfananglerange=0.8\nsections=1\nsectionlength=2\nsectionlength=3\n");
            Assert.Equal(new float[] { 0.3f, 0.4f, 0.5f }, shape.Base);
            Assert.Equal(new float[] { 2, 3 }, shape.SectionLengths);
            Assert.Throws<FormatException>(delegate { WingDat.Parse("sections=2\nsectionlength=1"); });
        }

        [GameDataFact]
        public void EveryShippedWingParsesPacksAndPoses()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int count = 0;
            foreach (string path in Directory.GetFiles(fs.GameDir, "*", SearchOption.AllDirectories))
            {
                if (!string.Equals(Path.GetFileName(path), "wing.ty9", StringComparison.OrdinalIgnoreCase))
                    continue;
                count++;
                Ty9File raw = Ty9File.Parse(File.ReadAllText(path));
                string dir = Path.GetRelativePath(fs.GameDir, Path.GetDirectoryName(path)).Replace('\\', '/');
                GalleryCharacter character = GalleryCharacter.Load(fs, dir);
                Assert.NotNull(character.Asset.Wing);
                Assert.Equal(raw.NormalisedUv(), character.Asset.Wing.PageUv);
                Assert.NotNull(character.Asset.Part("wng0"));
                Assert.NotNull(character.Asset.Part("wng1"));
                Assert.Empty(character.Asset.MissingPages);
                GalleryAnimator anim = new GalleryAnimator(fs, character.Type, character.Skeleton, character.Clips[character.DefaultClip()]);
                Vec3[] points = anim.Points();
                Vec3 camera = new Vec3(0, 200, 1000);
                foreach (uint phase in new uint[] { 0, 16, 17, 31, 64, 128, 511 })
                {
                    System.Collections.Generic.List<SkirtQuad> quads = WingMesh.Quads(character.Asset, character.Skeleton, points, camera, phase);
                    Assert.Equal(2 * (1 + 2 * character.Asset.Wing.Shape.Sections), quads.Count);
                    foreach (SkirtQuad q in quads)
                    {
                        foreach (Vec3 p in q.Corners)
                            Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z));
                        for (int k = 0; k < 4; k++)
                        {
                            Assert.InRange(q.Uv[2 * k], 0, character.Asset.AtlasWidth);
                            Assert.InRange(q.Uv[2 * k + 1], 0, character.Asset.AtlasHeight);
                        }
                    }
                }
            }
            Assert.Equal(12, count);
        }
    }
}
