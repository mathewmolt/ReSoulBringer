// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;

namespace Soulbringer.Interaction
{
    // Ray tests for cursor picking in world units (x east, y south, z up). The original tests the cursor against
    // each projected triangle of an object (gfx_is_mouse_in_triangle 0x509094) and against a character's projected
    // quad (gfx_point_in_screen_quad 0x508f64), keeping the nearest by depth; a world ray against the same
    // triangles, and an upright cylinder for characters, pick the same things.
    public static class Picking
    {
        // Distance along the ray to triangle (a, b, c), both sides; float.MaxValue when missed. Moller-Trumbore.
        public static float RayTriangle(Vec3 o, Vec3 d, Vec3 a, Vec3 b, Vec3 c)
        {
            float e1x = b.X - a.X, e1y = b.Y - a.Y, e1z = b.Z - a.Z;
            float e2x = c.X - a.X, e2y = c.Y - a.Y, e2z = c.Z - a.Z;
            float px = d.Y * e2z - d.Z * e2y, py = d.Z * e2x - d.X * e2z, pz = d.X * e2y - d.Y * e2x;
            float det = e1x * px + e1y * py + e1z * pz;
            if (Math.Abs(det) < 1e-6f)
                return float.MaxValue;
            float inv = 1.0f / det;
            float tx = o.X - a.X, ty = o.Y - a.Y, tz = o.Z - a.Z;
            float u = (tx * px + ty * py + tz * pz) * inv;
            if (u < 0 || u > 1)
                return float.MaxValue;
            float qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
            float v = (d.X * qx + d.Y * qy + d.Z * qz) * inv;
            if (v < 0 || u + v > 1)
                return float.MaxValue;
            float t = (e2x * qx + e2y * qy + e2z * qz) * inv;
            return t > 0 ? t : float.MaxValue;
        }

        // Distance along the ray to an upright cylinder (centre x, y, from z0 to z1); float.MaxValue when missed.
        public static float RayCylinder(Vec3 o, Vec3 d, float cx, float cy, float radius, float z0, float z1)
        {
            float ox = o.X - cx, oy = o.Y - cy;
            float a = d.X * d.X + d.Y * d.Y;
            if (a < 1e-9f)
                return float.MaxValue;
            float b = 2 * (ox * d.X + oy * d.Y);
            float c = ox * ox + oy * oy - radius * radius;
            float disc = b * b - 4 * a * c;
            if (disc < 0)
                return float.MaxValue;
            float s = (float)Math.Sqrt(disc);
            float t0 = (-b - s) / (2 * a), t1 = (-b + s) / (2 * a);
            float[] ts = { t0, t1 };
            foreach (float t in ts)
            {
                if (t <= 0)
                    continue;
                float z = o.Z + d.Z * t;
                if (z >= z0 && z <= z1)
                    return t;
            }
            return float.MaxValue;
        }

        // Distance along the ray (unit direction) to where it comes nearest the segment a-b, when that is within
        // radius; float.MaxValue when missed or behind.
        public static float RayCapsule(Vec3 o, Vec3 d, Vec3 a, Vec3 b, float radius)
        {
            float ex = b.X - a.X, ey = b.Y - a.Y, ez = b.Z - a.Z;
            float wx = o.X - a.X, wy = o.Y - a.Y, wz = o.Z - a.Z;
            float ee = ex * ex + ey * ey + ez * ez;
            float de = d.X * ex + d.Y * ey + d.Z * ez;
            float dw = d.X * wx + d.Y * wy + d.Z * wz;
            float ew = ex * wx + ey * wy + ez * wz;
            float denominator = ee - de * de;
            float along = denominator > 1e-6f ? Math.Clamp((ew - de * dw) / denominator, 0, 1) : 0;
            float t = along * de - dw;
            if (t <= 0)
                return float.MaxValue;
            float x = wx + d.X * t - ex * along, y = wy + d.Y * t - ey * along, z = wz + d.Z * t - ez * along;
            return x * x + y * y + z * z <= radius * radius ? t : float.MaxValue;
        }

        // Distance along the ray to the axis-aligned box (slab test); float.MaxValue when missed or behind.
        public static float RayBox(Vec3 o, Vec3 d, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            float tmin = 0, tmax = float.MaxValue;
            if (!Slab(o.X, d.X, x0, x1, ref tmin, ref tmax) || !Slab(o.Y, d.Y, y0, y1, ref tmin, ref tmax) ||
                !Slab(o.Z, d.Z, z0, z1, ref tmin, ref tmax))
                return float.MaxValue;
            return tmin > 0 ? tmin : float.MaxValue;
        }

        static bool Slab(float o, float d, float lo, float hi, ref float tmin, ref float tmax)
        {
            if (Math.Abs(d) < 1e-9f)
                return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) { float t = a; a = b; b = t; }
            tmin = Math.Max(tmin, a);
            tmax = Math.Min(tmax, b);
            return tmin <= tmax;
        }

        // Ground distance from (x, y) to the axis-aligned box [x0, x1] x [y0, y1].
        public static float DistanceToBox(float x, float y, float x0, float y0, float x1, float y1)
        {
            float dx = x < x0 ? x0 - x : (x > x1 ? x - x1 : 0);
            float dy = y < y0 ? y0 - y : (y > y1 ? y - y1 : 0);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
