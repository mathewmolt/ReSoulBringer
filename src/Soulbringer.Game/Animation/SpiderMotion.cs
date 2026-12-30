// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Animation
{
    // Procedural animation, not mocap. was: ai_get_indexed_offset_point (ai 0x10045420),
    // ai_anim_parse_tagged_name (0x100395b0), vtables 0x1007e6f4 / 0x1007e73c / 0x1007e78c.
    public static class SpiderMotion
    {
        public const int Points = 61;
        static readonly float[] Angles = { 0.588986218f, 1.177972436f, 1.766958714f, 2.355944872f,
            -0.588986218f, -1.177972436f, -1.766958714f, -2.355944872f };
        static readonly float[] HipX = { 33, 20, 10, 0, 33, 20, 10, 0 };

        public static ClipRef Create(string name)
        {
            bool death = name == "fall1", bite = name == "bite";
            int frames = death ? 48 : bite ? 96 : 42;
            MotionClip c = new MotionClip();
            c.FrameCount = frames;
            c.PointCount = Points;
            c.Points = new float[frames * Points * 3];
            c.Root = new float[frames * 3]; // these procedural objects return zero root channels
            for (int f = 0; f < frames; f++)
            {
                for (int i = 0; i < Points; i++)
                {
                    Vec3 p = Point(f, i, frames, death, bite);
                    int at = (f * Points + i) * 3;
                    c.Points[at] = p.X;
                    c.Points[at + 1] = p.Y;
                    c.Points[at + 2] = p.Z;
                }
            }
            ClipRef r = new ClipRef();
            r.Name = "norm/" + name;
            r.Clip = c;
            r.Feet = new MotionDistanceTable();
            r.Feet.TrackCount = 2;
            r.Feet.FrameCount = frames;
            r.Feet.Values = new float[frames * 2];
            // The companion gate uses parity-half ramps (0x10045fc0): 300 walk/bite, 30 death.
            for (int track = 0; track < 2; track++)
            {
                int start = frames * track / 2, end = frames * (track + 1) / 2;
                for (int f = 0; f < frames; f++)
                    r.Feet.Values[track * frames + f] = (death ? 30 : 300) *
                        Math.Max(0, Math.Min(1, (float)(f - start) / (end - start)));
            }
            return r;
        }

        static Vec3 Rotate(Vec3 p, float a)
        {
            float s = (float)Math.Sin(a), c = (float)Math.Cos(a);
            return new Vec3(c * p.X - s * p.Y, s * p.X + c * p.Y, p.Z);
        }

        static Vec3 Offset(Vec3 p, float yaw, float pitch, float radius, float turn)
        {
            Vec3 d = new Vec3((float)(Math.Cos(yaw) * Math.Cos(pitch) * radius),
                (float)(Math.Sin(pitch) * radius), (float)(-Math.Sin(yaw) * Math.Cos(pitch) * radius));
            d = Rotate(d, turn);
            return new Vec3(p.X + d.X, p.Y + d.Y, p.Z + d.Z);
        }

        // ai_path_segment_turn_angle_at_sample (0x1004d470): two alternating groups for walking,
        // one monotonically curling group for dying; strike uses 0x10045a50's leg-dependent sine.
        static float Pitch(int frame, int group, int frames, bool death, bool bite)
        {
            if (bite)
            {
                float t = (float)frame / frames;
                if (t > 0.5f) t = 1 - t;
                double k = group == 0 || group == 4 ? 1.5 : group == 3 || group == 7 ? 1.8 : group == 2 || group == 6 ? 0.3 : 0;
                return (float)(Math.Sin(t) * 3.1412599086761475f * k);
            }
            if (death)
                return (float)frame / frames * 1.570629954f;
            int member = group & 1;
            int lo = member * frames / 2, hi = (member + 1) * frames / 2;
            if (frame < lo || frame >= hi) return 0;
            float u = (float)(frame - lo) / (hi - lo);
            return (u < 0.5f ? u : 1 - u) * 0.628251970f;
        }

        static Vec3 Point(int frame, int index, int frames, bool death, bool bite)
        {
            float turn = 0;
            if (bite)
            {
                float t = (float)frame / frames;
                turn = (t > 0.5f ? 1 - t : t) * 1.570629954f;
            }
            Vec3 p;
            if (index <= 4)
            {
                p = new Vec3(index == 0 ? 40 : index == 3 ? -80 : 10, index == 2 || index == 4 ? 80 : 50, 0);
                p = Rotate(p, turn);
            }
            else
            {
                int g = index > 44 ? (index - 45) / 2 : index > 28 ? (index - 29) / 2 : (index - 5) / 3;
                bool reference = index > 44 ? (index - 45) % 2 != 0 : index > 28 ? (index - 29) % 2 != 0 : (index - 5) % 3 == 2;
                float a = Angles[g];
                if (reference)
                    p = new Vec3((float)Math.Sin(a) * 512, 2304, (float)Math.Cos(a) * 512);
                else
                {
                    p = Rotate(new Vec3(HipX[g], 50, g < 4 ? -17 : 17), turn);
                    if (index > 28 || (index - 5) % 3 == 1)
                    {
                        float pitch = Pitch(frame, g, frames, death, bite);
                        p = Offset(p, a, death ? 1.177972436f - pitch : 1.177972436f, death ? 64 : 96, turn);
                        if (index > 28)
                        {
                            p = Offset(p, a, pitch * 0.2f - 0.392657489f, 72, turn);
                            if (index > 44)
                                p = Offset(p, a, (float)(pitch * 0.4 - 1.1779724657535553), 112, turn);
                        }
                    }
                }
            }
            // Strike's +0x3c postprocess (0x10045a30) lifts every queried point.
            if (bite) p.Y += (float)Math.Sin(turn) * 100;
            return p;
        }
    }
}
