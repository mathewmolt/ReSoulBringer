// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Character;
using Soulbringer.Maths;
using Xunit;

namespace Soulbringer.Tests
{
    public class HeldItemAttachmentTests
    {
        [GameDataFact]
        public void StaffTagAndWeaponWrapperMatchOriginalEndpointsAndRenderedVertices()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary library = new MotionLibrary(fs, "male");
            var items = ObjDat.Parse(fs.ReadAllText("data/obj.dat"));
            foreach (string name in new[] { "lore_staff", "knife", "broadsword" })
            {
                ItemDef item = items.Find(name);
                bool staff = name == "lore_staff";
                var model = Soulbringer.Formats.Model.ObModel.Parse(fs.ReadAllText("data/" + item.Model + ".ob"), item.Model);
                foreach (string capture in new[] { "AHR1", "ALL1", "MSP_OFF2", "MSP_2LB1", "MSP_PER2" })
                {
                    bool special = capture.StartsWith("MSP_");
                    if (!staff && !special) continue;
                    string path = special ? "mcap/SPECIAL/" + capture : "mcap/male/staff/" + capture;
                    MotionClip raw = MotionClip.ReadCc0(fs.ReadAllBytes(path + ".cc0"), 35);
                    ClipRef clip = special ? library.Special(capture) : library.Resolve("staff", capture, false);
                    AnimationPlayer player = new AnimationPlayer();
                    player.StaffWeapon = staff;
                    player.Play(clip, 0);
                    float[] pose = new float[105];
                    for (int frame = 0; frame < raw.FrameCount; frame++)
                    {
                        player.Time = frame + .25f;
                        player.SamplePose(pose);
                        Vec3 a = RawPoint(raw, player.Time, 29);
                        Vec3 b = RawPoint(raw, player.Time, 30);
                        Vec3 c = RawPoint(raw, player.Time, 31);
                        Vec3 d = VecMath.Sub(a, b);
                        // Independent transcription: ai:0x10049770 (<stafffix>) then
                        // ai:0x10049600 with ai:0x100531d0's -185/265 or 0/160.
                        if (!special) b = VecMath.Add(b, VecMath.Scale(d, 1.1799999475479126f));
                        Vec3 axis = VecMath.WithLength(d, 1);
                        Vec3 origin = VecMath.Add(b, VecMath.Scale(axis, staff ? -185 : 0));
                        Vec3 tip = VecMath.Add(b, VecMath.Scale(axis, staff ? 265 : 160));
                        Near(origin, Point(pose, 90));
                        Near(tip, Point(pose, 87));
                        Near(c, Point(pose, 93));
                        Assert.True(HeldItemFrame.Build(Point(pose, 87), Point(pose, 90), Point(pose, 93), item.Group, item.Kind56, 0, out HeldItemFrame rendered));
                        Vec3 up = VecMath.WithLength(VecMath.RemoveComponent(VecMath.Sub(c, origin), axis), 1);
                        Vec3 side = VecMath.Cross(axis, up);
                        foreach (var vertex in model.Vertices)
                        {
                            // game:0x5410d4 loads .ob at .01; game:0x41c91c's weapon branch.
                            Vec3 expected = VecMath.Add(origin, VecMath.Add(VecMath.Scale(axis, vertex.X * .01f),
                                VecMath.Add(VecMath.Scale(side, vertex.Y * .01f), VecMath.Scale(up, -vertex.Z * .01f))));
                            Vec3 actual = VecMath.Add(rendered.Origin, VecMath.Add(VecMath.Scale(rendered.X, vertex.X * .01f),
                                VecMath.Add(VecMath.Scale(rendered.Y, vertex.Y * .01f), VecMath.Scale(rendered.Z, vertex.Z * .01f))));
                            Near(expected, actual);
                        }
                    }
                }
            }
        }

        [GameDataFact]
        public void MirroredStaffCaptureAppliesStaffFixOnceBeforeMirror()
        {
            var library = new MotionLibrary(GameFileSystem.FromEnvironment(), "male");
            var plain = library.Resolve("staff", "AHR1", false).Clip;
            var mirrored = library.Resolve("staff", "AHR1", true).Clip;
            var expected = MotionClip.Flip(plain, MotionClip.HumanoidMirror);
            Assert.Equal(expected.Points, mirrored.Points);
        }

        static Vec3 RawPoint(MotionClip clip, float time, int point)
        {
            int a = Math.Min((int)time, clip.FrameCount - 1);
            int b = Math.Min(a + 1, clip.FrameCount - 1);
            float t = time - a;
            Vec3 start = Point(clip.Points, (a * 35 + point) * 3);
            Vec3 end = Point(clip.Points, (b * 35 + point) * 3);
            return VecMath.Add(start, VecMath.Scale(VecMath.Sub(end, start), t));
        }

        static Vec3 Point(float[] points, int offset)
        {
            return new Vec3(points[offset], points[offset + 1], points[offset + 2]);
        }

        static void Near(Vec3 expected, Vec3 actual)
        {
            Assert.InRange(VecMath.Length(VecMath.Sub(expected, actual)), 0, .001f);
        }
    }
}
