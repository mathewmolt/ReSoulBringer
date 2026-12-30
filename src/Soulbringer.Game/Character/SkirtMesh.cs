// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // One quad of a skirt: four world corners with atlas texel coordinates, in the original's vertex order
    // (a1, a0, b0, b1: ring r col c+1, ring r col c, ring r+1 col c, ring r+1 col c+1), and the shade offset
    // from its facing.
    public class SkirtQuad
    {
        public Vec3[] Corners = new Vec3[4];
        public float[] Uv = new float[8];
        public int Shade;
        public Vec3 Centre;
        public float Depth;
    }

    // The procedural skirt (robe) of characters with skirt.ty9: a tube of rings hung from the hips to the knees
    // and on to the ankles, each ring a "stadium" round the two legs, twisted part way towards the shoulders.
    // Characters with a skirt ship no upper-leg views (uleg/ruleg): without it they have no trousers.
    // was: fx_skirt_render (0x54c860), fx_skirt_build_and_draw_mesh (0x54dde4),
    //      math_arc_points_between_3d (0x54e720), math_push_point_to_segment_radius (0x54eb90),
    //      gfx_draw_actor_wrapped_grid_mesh (0x54ed44)
    public static class SkirtMesh
    {
        const float Pi = 3.1412598f;        // the original's pi and 2 pi constants
        const float TwoPi = 6.2825196f;
        const float RingStart = 4.7118897f; // 3/2 pi': the first point of a ring

        // Limb indices queried by fx_skirt_render: ruleg, rlleg, uleg, lleg, ruarm, uarm.
        const int RUpperLeg = 5, RLowerLeg = 6, UpperLeg = 7, LowerLeg = 8, RUpperArm = 1, UpperArm = 3;

        // The ring points: grid[section * rotations + k]. Null when the skeleton lacks the leg limbs.
        public static Vec3[] Build(SkirtDat s, LimbSkeleton skeleton, Vec3[] points)
        {
            if (skeleton == null || skeleton.Limbs.Count <= LowerLeg || s.VerticalSections < 2 || s.Rotations < 1)
                return null;
            Vec3 a0 = points[skeleton.Limbs[RUpperLeg].EndA];   // right hip
            Vec3 a1 = points[skeleton.Limbs[RLowerLeg].EndA];   // right knee
            Vec3 a2 = points[skeleton.Limbs[RLowerLeg].EndB];   // right ankle
            Vec3 b0 = points[skeleton.Limbs[UpperLeg].EndA];    // left hip
            Vec3 b1 = points[skeleton.Limbs[LowerLeg].EndA];
            Vec3 b2 = points[skeleton.Limbs[LowerLeg].EndB];
            Vec3 axis = VecMath.Sub(points[skeleton.Limbs[UpperArm].EndA], points[skeleton.Limbs[RUpperArm].EndA]);

            int cols = s.VerticalSections;
            int rows = s.Rotations;
            int h = cols / 2;
            int rest = cols - h;
            Vec3[] pa = new Vec3[cols];
            Vec3[] pb = new Vec3[cols];

            // Control pairs: hips -> knees (top adjust lifts the first ring), knees -> ankles (bottom adjust).
            Vec3 v1 = VecMath.Sub(a1, a0), v2 = VecMath.Sub(b1, b0);
            for (int j = 0; j < h; j++)
            {
                float f = (float)j / h + (h > 1 ? (h - 1 - j) * s.TopAdjust / (h - 1) : 0);
                pa[j] = VecMath.Add(a0, VecMath.Scale(v1, f));
                pb[j] = VecMath.Add(b0, VecMath.Scale(v2, f));
            }
            Vec3 w1 = VecMath.Sub(a2, a1), w2 = VecMath.Sub(b2, b1);
            for (int j = 0; j < rest; j++)
            {
                float f = (rest > 1 ? s.BottomAdjust / (rest - 1) * j : 0) + (float)j / rest;
                pa[h + j] = VecMath.Add(a1, VecMath.Scale(w1, f));
                pb[h + j] = VecMath.Add(b1, VecMath.Scale(w2, f));
            }

            Vec3[] grid = new Vec3[cols * rows];
            Vec3 up = VecMath.Sub(VecMath.Add(b0, a0), VecMath.Add(a1, b1));
            for (int j = 0; j < h; j++)
            {
                float r = s.TopRadius + (h > 1 ? j * (s.MidRadius - s.TopRadius) / (h - 1) : 0);
                Ring(pa[j], pb[j], up, s.Twist, axis, r, rows, grid, j * rows);
            }
            up = VecMath.Sub(VecMath.Add(b1, a1), VecMath.Add(a2, b2));
            for (int j = 0; j < rest; j++)
            {
                float r = s.MidRadius + (rest > 1 ? j * (s.BottomRadius - s.MidRadius) / (rest - 1) : 0);
                Ring(pa[h + j], pb[h + j], up, s.Twist, axis, r, rows, grid, (h + j) * rows);
            }

            // Seam (global 0x6b80a0, always 1): the rings either side of the knees meet at their midpoint pushed
            // out to the mid radius round the knee pair, and both halves are blended towards it.
            if (h > 0 && rest > 0)
            {
                Vec3[] seam = new Vec3[rows];
                for (int k = 0; k < rows; k++)
                {
                    Vec3 m = VecMath.Scale(VecMath.Add(grid[(h - 1) * rows + k], grid[h * rows + k]), 0.5f);
                    seam[k] = PushToSegmentRadius(pa[h], pb[h], m, s.MidRadius);
                }
                for (int i = 0; i < h; i++)
                {
                    float fd = h > 1 ? (float)i / (h - 1) : 0;
                    for (int k = 0; k < rows; k++)
                    {
                        Vec3 d = VecMath.Sub(seam[k], grid[(h - 1) * rows + k]);
                        grid[i * rows + k] = VecMath.Add(grid[i * rows + k], VecMath.Scale(d, fd));
                    }
                }
                Vec3[] diff = new Vec3[rows];
                for (int k = 0; k < rows; k++)
                    diff[k] = VecMath.Sub(seam[k], grid[h * rows + k]);
                for (int i = 0; i < rest; i++)
                {
                    float fd = (float)(rest - 1 - i) / rest;
                    for (int k = 0; k < rows; k++)
                        grid[(h + i) * rows + k] = VecMath.Add(grid[(h + i) * rows + k], VecMath.Scale(diff[k], fd));
                }
            }
            return grid;
        }

        // `count` points round the pair a..b: a stadium of two circles of `radius` centred on the leg points,
        // joined by straight flanks, starting at 3/2 pi plus the twist toward `refDir` (the shoulder line).
        // was: math_arc_points_between_3d (0x54e720)
        static void Ring(Vec3 a, Vec3 b, Vec3 up, float phase, Vec3 refDir, float radius, int count,
                         Vec3[] outp, int at)
        {
            Vec3 m = VecMath.Scale(VecMath.Add(a, b), 0.5f);
            Vec3 d = VecMath.Sub(b, a);
            Vec3 e = VecMath.RemoveComponent(up, d);
            Vec3 side = VecMath.Cross(d, e);
            Vec3 rp = VecMath.RemoveComponent(refDir, e);
            double dl = VecMath.Length(d);
            double hc = 0.5 * dl;
            double sl = VecMath.Length(side);
            double tw = Angle0To2Pi(d, rp, side);
            if (!(Pi >= tw))
                tw -= TwoPi;
            if (dl == 0 || sl == 0)
            {
                for (int i = 0; i < count; i++)
                    outp[at + i] = m;
                return;
            }
            Vec3 dr = VecMath.Scale(d, (float)(radius / dl));
            Vec3 sd = VecMath.Scale(side, (float)(radius / sl));
            double twd = tw * (1.0 - phase);
            double step = TwoPi / (double)count;
            double r = radius;
            for (int i = 0; i < count; i++)
            {
                double ang = i * step + RingStart + twd;
                double t = Math.Tan(ang);
                double sn = Math.Sin(ang);
                double th = t * hc;
                Vec3 p = m;
                if (th > r || -r > th)
                {
                    // On a flank: the line at `radius` off the leg axis.
                    if (sn > 0)
                        p = VecMath.Add(VecMath.Add(p, sd), VecMath.Scale(dr, (float)(1.0 / t)));
                    else
                        p = VecMath.Sub(VecMath.Sub(p, sd), VecMath.Scale(dr, (float)(1.0 / t)));
                }
                else
                {
                    // On one of the end circles round a leg point.
                    double c = Math.Cos(ang);
                    double sq = Math.Sqrt(Math.Max(0.0, r * r - sn * sn * hc * hc));
                    double A = 0 >= c ? sq - hc * c : hc * c + sq;
                    double w = sn * A / r;
                    double v = A * c / dl;
                    p = VecMath.Add(VecMath.Add(p, VecMath.Scale(sd, (float)w)), VecMath.Scale(d, (float)v));
                }
                outp[at + i] = p;
            }
        }

        // Angle of a to b in [0, 2pi'), the far side when b . reference < 0. was: math_vec3_angle_0_2pi_by_ref_dot
        static double Angle0To2Pi(Vec3 a, Vec3 b, Vec3 reference)
        {
            double prod = (double)VecMath.Length(a) * VecMath.Length(b);
            if (prod == 0)
                return 0;
            double c = VecMath.Dot(a, b) / prod;
            if (c > 1) c = 1;
            if (c < -1) c = -1;
            double r = Math.Atan2(Math.Sqrt((1 + c) * (1 - c)), c);
            if (r == 0)
                return r;
            if (!(VecMath.Dot(b, reference) >= 0))
                r = TwoPi - r;
            return r;
        }

        // The point moved to `radius` from its nearest point on segment a..b. was: math_push_point_to_segment_radius
        static Vec3 PushToSegmentRadius(Vec3 a, Vec3 b, Vec3 p, float radius)
        {
            Vec3 d = VecMath.Sub(b, a);
            Vec3 l = VecMath.Sub(p, a);
            float den = VecMath.Dot(d, d);
            float t = den == 0 ? 0 : VecMath.Dot(d, l) / den;
            if (0 >= t)
                return VecMath.Add(a, VecMath.WithLength(l, radius));
            if (1 > t)
            {
                Vec3 n = VecMath.Sub(l, VecMath.Scale(d, t));
                return VecMath.Add(VecMath.Sub(p, n), VecMath.WithLength(n, radius));
            }
            return VecMath.Add(b, VecMath.WithLength(VecMath.Sub(p, b), radius));
        }

        // The drawn quads facing `camera`, with texel coordinates spread over the skirt's texture quad (rows
        // from corner 0 to corner 3, columns from corner 0 to corner 1, integer steps as the original) and the
        // facing shade (cos of the normal to the eye * 24 - 18, clamped to +-18). Far to near.
        // was: gfx_draw_actor_wrapped_grid_mesh (0x54ed44)
        public static List<SkirtQuad> Quads(CharacterAssetSkirt skirt, Vec3[] grid, Vec3 camera)
        {
            List<SkirtQuad> quads = new List<SkirtQuad>();
            SkirtDat s = skirt.Shape;
            int sections = s.VerticalSections;
            int rot = s.Rotations;
            int rowCount = s.DrawnSections;
            int colCount = s.DrawnRotations;
            if (grid == null || rowCount <= 0 || colCount <= 0)
                return quads;
            int[] uv = skirt.PageUv;
            float du = skirt.AtlasUv[0] - uv[0], dv = skirt.AtlasUv[1] - uv[1];
            for (int r = s.StartSection; r < sections - 1 && r < s.StartSection + rowCount; r++)
            {
                int e = r - s.StartSection;
                Vec3 ringA = Centre(grid, r, rot);
                Vec3 ringB = Centre(grid, r + 1, rot);
                Vec3 mid = VecMath.Scale(VecMath.Add(ringA, ringB), 0.5f);
                for (int j = 0; j < colCount; j++)
                {
                    int c0 = j + s.StartRotation;
                    int c1 = c0 + 1;
                    if (c0 >= rot) c0 -= rot;
                    if (c1 >= rot) c1 -= rot;
                    SkirtQuad q = new SkirtQuad();
                    q.Corners[0] = grid[r * rot + c1];
                    q.Corners[1] = grid[r * rot + c0];
                    q.Corners[2] = grid[(r + 1) * rot + c0];
                    q.Corners[3] = grid[(r + 1) * rot + c1];
                    Vec3 qc = VecMath.Scale(VecMath.Add(VecMath.Add(q.Corners[0], q.Corners[1]),
                                                        VecMath.Add(q.Corners[2], q.Corners[3])), 0.25f);
                    Vec3 toEye = VecMath.Sub(camera, qc);
                    Vec3 across = VecMath.Add(VecMath.Sub(q.Corners[0], q.Corners[1]), VecMath.Sub(q.Corners[3], q.Corners[2]));
                    Vec3 down = VecMath.Add(VecMath.Sub(q.Corners[3], q.Corners[0]), VecMath.Sub(q.Corners[2], q.Corners[1]));
                    Vec3 n = VecMath.Cross(across, down);
                    // Outward = away from the ring axis; the original culls back faces in screen space.
                    if (VecMath.Dot(n, VecMath.Sub(qc, mid)) < 0)
                        n = VecMath.Scale(n, -1);
                    if (VecMath.Dot(n, toEye) <= 0)
                        continue;
                    double cos = Math.Cos(VecMath.Angle(n, toEye));
                    int sh = (int)(cos * 24.0 - 18.0);
                    q.Shade = Math.Clamp(sh, -18, 18);
                    UvAt(uv, du, dv, e, j + 1, rowCount, colCount, q.Uv, 0);
                    UvAt(uv, du, dv, e, j, rowCount, colCount, q.Uv, 2);
                    UvAt(uv, du, dv, e + 1, j, rowCount, colCount, q.Uv, 4);
                    UvAt(uv, du, dv, e + 1, j + 1, rowCount, colCount, q.Uv, 6);
                    q.Centre = qc;
                    q.Depth = VecMath.Length(toEye);
                    int at = 0;
                    while (at < quads.Count && quads[at].Depth >= q.Depth)
                        at++;
                    quads.Insert(at, q);
                }
            }
            return quads;
        }

        static Vec3 Centre(Vec3[] grid, int ring, int rot)
        {
            Vec3 c = new Vec3(0, 0, 0);
            for (int k = 0; k < rot; k++)
                c = VecMath.Add(c, grid[ring * rot + k]);
            return VecMath.Scale(c, 1.0f / rot);
        }

        // Row edge e of rowCount from corner 0 to corner 3, column k of colCount from corner 0 to corner 1;
        // C integer division on the page texels as the original, then moved into the atlas by (du, dv).
        static void UvAt(int[] uv, float du, float dv, int e, int k, int rowCount, int colCount, float[] outp, int o)
        {
            int u0 = uv[0], v0 = uv[1], u1 = uv[2], v1 = uv[3], u3 = uv[6], v3 = uv[7];
            outp[o] = ((rowCount - e) * u0 + e * u3) / rowCount + ((u1 - u0) * k) / colCount + du;
            outp[o + 1] = ((rowCount - e) * v0 + e * v3) / rowCount + ((v1 - v0) * k) / colCount + dv;
        }
    }
}
