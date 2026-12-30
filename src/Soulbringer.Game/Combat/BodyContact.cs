// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Which body part a weapon sweep touches: the blade between two poses, as two triangles, against the body's
    // segments between the same two poses, each two triangles as well, in the original's test order; then the torso
    // capsule in this pose. There is no reach, arc or slack: a blow that crosses nothing misses.
    // The part (a SET.TY8 limb index, or 14..16 for the extra torso segments) selects the armour that the blow meets
    // (CombatMath.KindOfPart). Points are (x, height, y), as HeroAnimator.World.
    // was: ai_segment_hit_query_visit_obj (ai 0x100357b0)
    public static class BodyContact
    {
        public const int None = -1;
        public const int BodyLimb = 11;             // the spine limb 3-4, also the capsule's segment (skeleton info +0x84 / +0x88)
        public const float CapsuleScale = 0.2f;     // ai_obj_emit_segment_via_callback (ai 0x10058d30): radius 2 x 0.2 x length

        // Limbs a humanoid body is not tested with: lower arms 2 and 4, feet 9 and 10, weapons 12 and 13.
        public static readonly bool[] SkippedLimb = { false, false, true, false, true, false, false, false, false, true, true, false, true, true };
        // Other types are tested with every limb, less a per-type list (skeleton info +0x24 / +0x28, whose first entry is
        // the weapon limb, ai_get_selected_joint_pair_positions ai 0x100585e0) that the rebuild does not have (UNVERIFIED
        // for spiders).
        // The point pairs tested after a humanoid's limbs, and the part each one counts as: 5-6 shoulders, 5-12 and 6-13
        // flanks, 5-9 shoulder to hand, 9-30 hand to grip.
        public static readonly int[] ExtraA = { 5, 5, 6, 5, 9 };
        public static readonly int[] ExtraB = { 6, 12, 13, 9, 30 };
        static readonly int[] ExtraPart = { 14, 15, 16, 2, 2 };

        // Whether the sweep touches a body that moved from `before` to `now`; the first part and the point in the sweep.
        // was: ai_body_call_cached_joint_segments (ai 0x10058a60), then ai_obj_emit_segment_via_callback (ai 0x10058d30)
        public static bool Touches(BladeSweep sweep, Vec3[] now, Vec3[] before, LimbSkeleton skeleton, bool humanoid)
        {
            for (int i = 0; i < skeleton.Limbs.Count; i++)
            {
                if (humanoid && i < SkippedLimb.Length && SkippedLimb[i])
                    continue;
                if (Crosses(sweep, now, before, skeleton.Limbs[i].EndA, skeleton.Limbs[i].EndB, i))
                    return true;
            }
            if (!humanoid)
                return false;
            for (int i = 0; i < ExtraA.Length; i++)
            {
                if (Crosses(sweep, now, before, ExtraA[i], ExtraB[i], ExtraPart[i]))
                    return true;
            }
            Vec3 top = now[skeleton.Limbs[BodyLimb].EndA], bottom = now[skeleton.Limbs[BodyLimb].EndB];
            if (!InCapsule(top, bottom, sweep.A, sweep.B))
                return false;
            sweep.Part = BodyLimb;
            sweep.Point = top;   // the original stores the segment's first end here, not the nearest point
            return true;
        }

        // The body segment a-b between its two poses against the sweep, two triangles each.
        // was: ai_quad_intersects_two_stored_triangles (ai 0x100355d0); the sweep's triangles as
        // ai_obj_test_path_blocked (ai 0x10035ac0) builds them
        static bool Crosses(BladeSweep s, Vec3[] now, Vec3[] before, int a, int b, int part)
        {
            if (a >= now.Length || b >= now.Length || a >= before.Length || b >= before.Length)
                return false;
            Vec3 point;
            if (TrianglesCross(s.LastA, s.LastB, s.A, now[a], now[b], before[b], out point)
                || TrianglesCross(s.A, s.B, s.LastB, now[a], now[b], before[b], out point)
                || TrianglesCross(s.LastA, s.LastB, s.A, before[a], before[b], now[b], out point)
                || TrianglesCross(s.A, s.B, s.LastB, before[a], before[b], now[b], out point))
            {
                s.Part = part;
                s.Point = point;
                return true;
            }
            return false;
        }

        // Triangle t0-t1-t2 against triangle o0-o1-o2: the line where the second one passes the first one's plane, cut
        // to the first triangle. `point`: the end of that line inside the triangle, else where it enters.
        // was: ai_triangle_intersects_triangle (ai 0x10071ad0), ai_triangle_segment_test (ai 0x10071550)
        public static bool TrianglesCross(Vec3 t0, Vec3 t1, Vec3 t2, Vec3 o0, Vec3 o1, Vec3 o2, out Vec3 point)
        {
            point = t0;
            if (Apart(t0.X, t1.X, t2.X, o0.X, o1.X, o2.X) || Apart(t0.Y, t1.Y, t2.Y, o0.Y, o1.Y, o2.Y)
                || Apart(t0.Z, t1.Z, t2.Z, o0.Z, o1.Z, o2.Z))
                return false;
            Vec3 n = Cross(Sub(t1, t0), Sub(t2, t0));
            float d0 = Dot(Sub(o0, t0), n), d1 = Dot(Sub(o1, t0), n), d2 = Dot(Sub(o2, t0), n);
            bool below = d0 < 0 || d1 < 0 || d2 < 0, above = d0 > 0 || d1 > 0 || d2 > 0;
            if (!below || !above)
                return false;   // the whole triangle on one side of the plane
            Vec3 p, q;
            if ((d0 < 0) != (d1 < 0) && (d0 < 0) != (d2 < 0))
            {
                p = OnPlane(o0, o1, d0, d1);
                q = OnPlane(o0, o2, d0, d2);
            }
            else if ((d1 < 0) != (d0 < 0) && (d1 < 0) != (d2 < 0))
            {
                p = OnPlane(o0, o1, d0, d1);
                q = OnPlane(o1, o2, d1, d2);
            }
            else
            {
                p = OnPlane(o0, o2, d0, d2);
                q = OnPlane(o1, o2, d1, d2);
            }
            // cut p-q by the triangle's three edges
            float enter = 0, leave = 1;
            if (!Cut(t0, t1, n, p, q, ref enter, ref leave) || !Cut(t1, t2, n, p, q, ref enter, ref leave)
                || !Cut(t2, t0, n, p, q, ref enter, ref leave))
                return false;
            float t = enter <= 0 ? 0 : leave >= 1 ? 1 : enter;
            point = new Vec3(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Z + (q.Z - p.Z) * t);
            return true;
        }

        static bool Apart(float a0, float a1, float a2, float b0, float b1, float b2)
        {
            float lo = Math.Min(a0, Math.Min(a1, a2)), hi = Math.Max(a0, Math.Max(a1, a2));
            return (b0 <= lo && b1 <= lo && b2 <= lo) || (b0 >= hi && b1 >= hi && b2 >= hi);
        }

        static Vec3 OnPlane(Vec3 a, Vec3 b, float da, float db)
        {
            float t = da / (da - db);
            return new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        }

        // Keeps the part of p-q on the inner side of the edge a-b of a triangle with normal n.
        static bool Cut(Vec3 a, Vec3 b, Vec3 n, Vec3 p, Vec3 q, ref float enter, ref float leave)
        {
            Vec3 inward = Cross(n, Sub(b, a));
            float dp = Dot(Sub(p, a), inward), dq = Dot(Sub(q, a), inward);
            if (dp < 0 && dq < 0)
                return false;
            if (dp < 0)
                enter = Math.Max(enter, dp / (dp - dq));
            else if (dq < 0)
                leave = Math.Min(leave, dp / (dp - dq));
            return enter <= leave;
        }

        // The blade passes within the radius of the spine segment, measured both ways from one segment's line to the
        // other segment. was: ai_segment_near_test_store_start (ai 0x10035500)
        static bool InCapsule(Vec3 top, Vec3 bottom, Vec3 tip, Vec3 grip)
        {
            float radius = 2 * CapsuleScale * Length(Sub(top, bottom));
            return LineToSegment(top, bottom, tip, grip) <= radius && LineToSegment(tip, grip, top, bottom) <= radius;
        }

        // Seen along the line: the distance from the line to the segment's projection on the plane across it.
        // was: math_line_to_segment_distance_3d (ai 0x10072240)
        static float LineToSegment(Vec3 lineA, Vec3 lineB, Vec3 segA, Vec3 segB)
        {
            Vec3 d = Sub(lineA, lineB);
            Vec3 p = Across(Sub(segA, lineB), d), q = Across(Sub(segB, lineB), d);
            Vec3 pq = Sub(q, p);
            float l2 = Dot(pq, pq);
            float t = l2 > 0 ? Math.Max(0.0f, Math.Min(1.0f, -Dot(p, pq) / l2)) : 0;
            return Length(new Vec3(p.X + pq.X * t, p.Y + pq.Y * t, p.Z + pq.Z * t));
        }

        static Vec3 Across(Vec3 v, Vec3 axis)
        {
            float l2 = Dot(axis, axis);
            float t = l2 > 0 ? Dot(v, axis) / l2 : 0;
            return new Vec3(v.X - axis.X * t, v.Y - axis.Y * t, v.Z - axis.Z * t);
        }

        static Vec3 Sub(Vec3 a, Vec3 b)
        {
            return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        static Vec3 Cross(Vec3 a, Vec3 b)
        {
            return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }

        static float Dot(Vec3 a, Vec3 b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        static float Length(Vec3 v)
        {
            return (float)Math.Sqrt(Dot(v, v));
        }
    }
}
