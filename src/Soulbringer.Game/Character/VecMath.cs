// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // The few vector operations the billboard code needs.
    public static class VecMath
    {
        public static Vec3 Sub(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec3 Add(Vec3 a, Vec3 b) { return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec3 Scale(Vec3 a, float s) { return new Vec3(a.X * s, a.Y * s, a.Z * s); }
        public static float Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static float Length(Vec3 a) { return (float)Math.Sqrt(Dot(a, a)); }

        // was: math_vec3_cross
        public static Vec3 Cross(Vec3 a, Vec3 b)
        {
            return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }

        // Angle in [0, pi]. was: math_angle_between_vectors
        public static float Angle(Vec3 a, Vec3 b)
        {
            float d = Length(a) * Length(b);
            if (d == 0)
                return 0;
            float c = Dot(a, b) / d;
            if (c > 1) c = 1;
            if (c < -1) c = -1;
            return (float)Math.Acos(c);
        }

        // a minus its component along `along`.
        public static Vec3 RemoveComponent(Vec3 a, Vec3 along)
        {
            float l2 = Dot(along, along);
            if (l2 == 0)
                return a;
            return Sub(a, Scale(along, Dot(a, along) / l2));
        }

        public static Vec3 WithLength(Vec3 a, float length)
        {
            float l = Length(a);
            if (l == 0)
                return a;
            return Scale(a, length / l);
        }
    }
}
