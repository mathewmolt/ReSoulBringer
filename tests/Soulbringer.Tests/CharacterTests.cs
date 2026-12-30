// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;

namespace Soulbringer.Tests
{
    public class CharacterTests
    {
        const string OneView = "renders=0001\r\nflags=0000\r\nrotation=0.000000\r\nelevation=0.000000\r\ntpage=34\r\n" +
            "u,v=86,183,86,144,120,144,120,183\r\noriginalu,originalv=54,214,54,115,153,115,153,214\r\nratio=5.657500\r\n";

        [Fact]
        public void ParsesTy7AndDerivesCorners()
        {
            TyFile t = TyFile.Parse(OneView);
            Assert.Single(t.Renders);
            Assert.True(t.Oriented);
            TyRender r = t.Renders[0];
            Assert.Equal(34, r.Page);
            // Frame 99 px wide spans `ratio` axis lengths; centre (103,164).
            // Corner 1 (86,144): k0 along the frame's 0->1 edge (texture up), k1 along 2->1 (texture left).
            Assert.InRange(r.Corner[2], (164 - 144) / (99 / 5.6575f) - 0.01f, (164 - 144) / (99 / 5.6575f) + 0.01f);
            Assert.InRange(r.Corner[3], (103 - 86) / (99 / 5.6575f) - 0.01f, (103 - 86) / (99 / 5.6575f) + 0.01f);
        }

        [Fact]
        public void ParsesScalingAndProportions()
        {
            ScalingDat s = ScalingDat.Parse("1.100000 0.500000 head\r\n1.000000 0.570000 uarm\r\n");
            Assert.Equal(2, s.AxisScale.Count);
            Assert.Equal(0.57f, s.CentreFraction[1]);
            ProportionsDat p = ProportionsDat.Parse("1.000000 upperbody\r\n1 leftarm\r\n1 rightarm\r\n0.1 shoulderwidthoffset\r\n");
            Assert.Equal(4, p.ValuesRead);
            Assert.Equal(0.1f, p.ShoulderWidthOffset);
            Assert.Equal(1.0f, p.Scale);
        }

        [Fact]
        public void NearestViewPrefersPreviousWithinHysteresis()
        {
            List<CharacterAssetView> views = new List<CharacterAssetView>();
            for (int i = 0; i < 8; i++)
            {
                CharacterAssetView v = new CharacterAssetView();
                v.Rotation = i * 0.785398f;
                v.Elevation = 1.570796f;
                views.Add(v);
            }
            Assert.Equal(1, BillboardView.SelectNearest(views, 0.8f, 1.5708f, -1));
            // Slightly nearer to view 1, but view 0 was drawn last frame: kept.
            Assert.Equal(0, BillboardView.SelectNearest(views, 0.42f, 1.5708f, 0));
        }

        [GameDataFact]
        public void AllCharacterFilesParse()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            int ty7 = 0, ty9 = 0;
            foreach (string dir in FindDirs(fs))
            {
                CharacterDir c = CharacterDir.Load(fs, dir, null);
                ty7 += c.Parts.Count + c.ExtraViews.Count;
                if (c.Skirt != null) ty9++;
                if (c.Wing != null) ty9++;
            }
            Assert.Equal(3921, ty7 + ty9);
        }

        [GameDataFact]
        public void AllisStandsWithEveryPart()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            LimbSkeleton s = LimbSkeleton.Parse(fs.ReadAllText("mcap/male/SET.TY8"));
            Assert.Equal(14, s.Limbs.Count);
            Assert.Equal("body", s.Limbs[11].Name);
            CharacterDir c = CharacterDir.Load(fs, "levels/eriv/ER1/AllisHam", s);
            CharacterAtlasBuilder b = CharacterAtlasBuilder.Build(c, new CharacterPageSource(fs, c.Path));
            Assert.Empty(b.Asset.MissingPages);
            MotionClip clip = MotionClip.ReadCc0(fs.ReadAllBytes("mcap/male/NORM/stopl.cc0"), s.PointCount);
            Vec3 cam = new Vec3(100000, 50000, 0);
            List<PartQuad> quads = CharacterPoser.Pose(b.Asset, s, clip, clip.FrameCount - 1, cam, new Vec3(-0.9f, -0.45f, 0), null);
            Assert.Equal(12, quads.Count);
            MotionClip walk = MotionClip.ReadMpb(fs.ReadAllBytes("mcap/male/NORM/walkl.mpb"), fs.ReadAllBytes("mcap/male/NORM/walkl.trk"));
            Assert.Equal(35, walk.PointCount);
            Assert.Equal(60, walk.FrameCount);
        }

        static List<string> FindDirs(IFileSystem fs)
        {
            List<string> r = new List<string>();
            Walk(fs, "data", 0, r);
            Walk(fs, "levels", 0, r);
            return r;
        }

        static void Walk(IFileSystem fs, string dir, int depth, List<string> r)
        {
            if (CharacterDir.IsCharacterDir(fs, dir))
                r.Add(dir);
            if (depth >= 3)
                return;
            foreach (string sub in fs.ListDirectories(dir))
                Walk(fs, dir + "/" + sub, depth + 1, r);
        }
    }
}
