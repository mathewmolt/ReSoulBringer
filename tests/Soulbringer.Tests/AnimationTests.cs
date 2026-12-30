// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;

namespace Soulbringer.Tests
{
    // Test vectors of docs/mechanics/animation.md (R31).
    public class AnimationTests
    {
        [Fact]
        public void ParsesRft()
        {
            byte[] d = new byte[8 + 2 * 3 * 4];
            BitConverter.GetBytes(2).CopyTo(d, 0);
            BitConverter.GetBytes(3).CopyTo(d, 4);
            float[] v = { 0, 1.5f, 4, 0, 0, 2 };
            for (int i = 0; i < v.Length; i++)
                BitConverter.GetBytes(v[i]).CopyTo(d, 8 + i * 4);
            MotionDistanceTable t = MotionDistanceTable.ReadRft(d);
            Assert.Equal(2, t.TrackCount);
            Assert.Equal(3, t.FrameCount);
            Assert.Equal(4f, t.Get(0, 2));
            Assert.Equal(2f, t.Get(1, 2));
            Assert.Throws<FormatException>(() => MotionDistanceTable.ReadRft(new byte[12]));
        }

        [Fact]
        public void RateFollowsSpeedAttribute()
        {
            Assert.Equal(0.25f, GaitMeasure.Rate(0, 1f), 5);
            Assert.Equal(0.925f, GaitMeasure.Rate(9, 1f), 5);
            Assert.Equal(1f, GaitMeasure.Rate(10, 1f), 5);
            Assert.Equal(1.15f, GaitMeasure.Rate(25, 1.15f), 5);
            Assert.Equal(2f, GaitMeasure.Rate(10, 3f), 5);
        }

        [Fact]
        public void MirrorMapIsAnInvolution()
        {
            int[] m = MotionClip.HumanoidMirror;
            Assert.Equal(35, m.Length);
            for (int i = 0; i < m.Length; i++)
                Assert.Equal(i, m[m[i]]);
            Assert.Equal(19, m[20]);
            Assert.Equal(4, m[4]);
        }

        static MotionClip Cc0(IFileSystem fs, string path)
        {
            return MotionClip.ReadCc0(fs.ReadAllBytes(path), 35);
        }

        [GameDataFact]
        public void ShippedRftMatchesClipLength()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionDistanceTable t = MotionDistanceTable.ReadRft(fs.ReadAllBytes("mcap/male/RUN/walkl.rft"));
            Assert.Equal(2, t.TrackCount);
            Assert.Equal(50, t.FrameCount);
            Assert.Equal(221.61086f, t.Get(0, 49), 3);
            Assert.Equal(61.06559f, t.Get(1, 49), 3);
            Assert.Equal(Cc0(fs, "mcap/male/RUN/walkl.cc0").FrameCount, t.FrameCount);
            // NORM/startl: the right foot (point 19) stays planted for the whole clip.
            MotionDistanceTable s = MotionDistanceTable.ReadRft(fs.ReadAllBytes("mcap/male/NORM/startl.rft"));
            Assert.Equal(0f, s.Get(1, s.FrameCount - 1));
        }

        [GameDataFact]
        public void GeneratedTableOfMpbWalk()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionClip w = MotionClip.ReadMpb(fs.ReadAllBytes("mcap/male/NORM/walkr.mpb"), fs.ReadAllBytes("mcap/male/NORM/walkr.trk"));
            MotionDistanceTable t = MotionDistanceTable.FromClip(w, MotionDistanceTable.HumanoidFootPoints, MotionDistanceTable.GeneratedScale);
            Assert.Equal(58, t.FrameCount);
            // walkr steps with the right foot: the left foot (point 20) barely moves.
            Assert.InRange(t.Get(0, 57), 17.7f, 17.76f);
            Assert.InRange(t.Get(1, 57), 166.9f, 167.0f);
        }

        [GameDataFact]
        public void FlipMirrorsRootAndPoints()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionClip a = Cc0(fs, "mcap/male/RUN/walkl.cc0");
            MotionClip f = MotionClip.Flip(a, MotionClip.HumanoidMirror);
            int last = (a.FrameCount - 1) * 3;
            Assert.Equal(a.Root[last], f.Root[last]);
            Assert.Equal(-a.Root[last + 1], f.Root[last + 1]);
            Assert.Equal(-a.Root[last + 2], f.Root[last + 2]);
            float[] p = new float[3];
            float[] q = new float[3];
            a.GetPoint(10, 19, p);
            f.GetPoint(10, 20, q);
            Assert.Equal(p[0], q[0]);
            Assert.Equal(-p[2], q[2]);
        }

        // Walk/run ground speeds (world units per second at rate 1.0, actor scale 1.0). The base gait of a set
        // is walkr followed by <flip>walkr (ai_anim_set_init_from_dir); RUN's walkr is <flip>walkl (Derive.txt).
        [GameDataFact]
        public void WalkAndRunSpeeds()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionClip walkr = MotionClip.ReadMpb(fs.ReadAllBytes("mcap/male/NORM/walkr.mpb"), fs.ReadAllBytes("mcap/male/NORM/walkr.trk"));
            MotionClip[] walk = { walkr, MotionClip.Flip(walkr, MotionClip.HumanoidMirror) };
            Assert.InRange(GaitMeasure.Speed(walk, 20), 272.5, 273.5);

            MotionClip runl = Cc0(fs, "mcap/male/RUN/walkl.cc0");
            MotionClip[] run = { MotionClip.Flip(runl, MotionClip.HumanoidMirror), runl };
            Assert.InRange(GaitMeasure.Speed(run, 20), 552.0, 553.2);
            Assert.Equal(49, runl.FrameCount - 1);   // one run step = 49/120 s
            Assert.Equal(57, walkr.FrameCount - 1);  // one walk step = 57/120 s
        }
    }
}
