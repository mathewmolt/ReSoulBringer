// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Animation
{
    // Plays motion-capture clips for one actor (docs/mechanics/animation.md Part B). Clip time runs at a fixed
    // 120 frames per second times Rate; poses are sampled at the fractional frame (B4). The transition correction
    // (A6) is kept exactly. Root motion is not applied here: the movement code owns the hero's position; the
    // clip's heading channel only feeds Sway (the body's swing around the course, A4).
    // was: ai_obj_advance_anim_and_root_motion (ai 0x10053f00), ai_entity_apply_root_motion (ai 0x100543c0),
    //      ai_obj_set_motion_wrapper (ai 0x10055220)
    public class AnimationPlayer
    {
        public const float FramesPerSecond = 120.0f;
        // A clip that itself started by cutting its predecessor short and is cut again within this many frames of
        // its start is a re-cut: its carried offset is capped (Play, CarryCap). Rebuild constant: the original never
        // cuts a clip. Walk / turn-in-place flips every 1..8 ticks grew the offset without bound, 15 or more not.
        public const float RecutFrames = 30.0f;
        bool startedByCut;           // Current began by cutting the clip before it short of its last frame
        const int Points = MotionLibrary.HumanoidPoints;

        public bool StaffWeapon;      // ai:0x100531d0: weapon class 3 uses base -185, tip 265
        public ClipRef Current;
        public float Time;           // playhead in frames (fractional)
        public float Rate = 1.0f;    // playback rate (GaitMeasure.Rate for NPCs; speed / clip speed for the hero)
        public bool Ended;           // holding the last frame
        public bool WalkType;        // walk/run clips report a footstep at their end
        public float Sway;           // accumulated clip heading at boundaries (radians), A4
        public float Delay;          // frames the clip waits at frame 0 before it runs (ai actor +0x5c)
        public bool Reverse;         // the part played so far runs back to frame 0, which is then held (Recoil)
        public float Turn;           // turn spread evenly over the clip (radians); Play takes it into Sway (ai actor +0x184)
        public bool DrawHeading;     // the owner turns Current's points by its heading channel (HeadingNow); Play clears it
        public TransitionBlend Blend = new TransitionBlend();
        // Whether the actor is within the camera view radius when a clip starts (game vtable +0xd0 =
        // misc_actor_in_camera_view_radius 0x530f30: |actor - camera B| < 0x6b8140 cells * 256). Only then does the
        // original wrap the new clip in a transition bundle; an actor out of view snaps to the new clip's pose
        // (ai_obj_set_motion_wrapper, ai 0x10055220). The owner refreshes it (CombatSystem.UpdateInView).
        public bool InView = true;

        float[] tmp = new float[Points * 3];
        float[] tmp2 = new float[Points * 3];
        float[] newLength = new float[Points];

        // Starts `next` at frame 0. With a current clip, the jump between its pose now and next's first pose
        // becomes the transition offset (A6); `lead` is TransitionBlend.WalkLead for walk-type changes, else 0.
        public void Play(ClipRef next, float lead)
        {
            // Sway takes the old clip's turn: the new clip is drawn that much further round, unless the old pose was already.
            Play(next, lead, Current == null || DrawHeading ? 0 : Current.Heading(Math.Min((int)Time, Current.FrameCount - 1)));
        }

        // turn: how much further round the new clip is drawn than the pose now is.
        public void Play(ClipRef next, float lead, float turn)
        {
            if (next.Clip.PointCount != Points)
                Blend.Active = false;
            if (InView && Current != null && Current.Clip.PointCount == Points && next.Clip.PointCount == Points)
            {
                bool recut = Blend.Active && startedByCut && !Reverse && Time < RecutFrames;
                SamplePose(tmp);
                // Old pose seen from the new clip's frame
                float s = (float)Math.Sin(turn);
                float c = (float)Math.Cos(turn);
                SampleWeaponPose(next, 0, tmp2);
                // A re-cut (the clip being left began by a cut and is cut again within RecutFrames): the
                // whole offset is scaled down (one factor, so the points keep their relation and no limb is pulled
                // apart) until every point is within CarryCap.
                float scale = 1.0f;
                for (int i = 0; i < Points; i++)
                {
                    float x = tmp[i * 3];
                    float z = tmp[i * 3 + 2];
                    float rx = x * c - z * s;      // rotate by -turn about y
                    float rz = x * s + z * c;
                    float ox = rx - tmp2[i * 3];
                    float oy = tmp[i * 3 + 1] - tmp2[i * 3 + 1];
                    float oz = rz - tmp2[i * 3 + 2];
                    float len = (float)Math.Sqrt(ox * ox + oy * oy + oz * oz);
                    if (recut)
                    {
                        float cap = CarryCap(i, s, c, Blend.Length[i], Blend.Lead);
                        if (len > cap)
                            scale = Math.Min(scale, cap / len);
                    }
                    Blend.Offset[i * 3] = ox;
                    Blend.Offset[i * 3 + 1] = oy;
                    Blend.Offset[i * 3 + 2] = oz;
                    newLength[i] = len;
                }
                for (int i = 0; i < Points; i++)
                {
                    Blend.Offset[i * 3] *= scale;
                    Blend.Offset[i * 3 + 1] *= scale;
                    Blend.Offset[i * 3 + 2] *= scale;
                    Blend.Length[i] = newLength[i] * scale;
                }
                // Preserve the existing short-weapon rotation easing; staff origins are far
                // from the grip and must retain the original point-wise transition instead.
                if (!StaffWeapon)
                {
                    for (int limb = 29; limb < Points; limb += 3)
                    {
                        int grip = limb + 1;
                        {
                            // blade frame of the old pose (in the new clip's frame) and of the new clip's first frame
                            float[] ot = new float[3], ow = new float[3], nt = new float[3], nw = new float[3];
                            for (int k = 0; k < 3; k++)
                            {
                                float og = tmp2[grip * 3 + k] + Blend.Offset[grip * 3 + k];
                                ot[k] = tmp2[limb * 3 + k] + Blend.Offset[limb * 3 + k] - og;
                                ow[k] = tmp2[(limb + 2) * 3 + k] + Blend.Offset[(limb + 2) * 3 + k] - og;
                                nt[k] = tmp2[limb * 3 + k] - tmp2[grip * 3 + k];
                                nw[k] = tmp2[(limb + 2) * 3 + k] - tmp2[grip * 3 + k];
                            }
                            float[] fo = new float[9], fn = new float[9];
                            int side = limb < 32 ? 0 : 1;
                            Blend.BladeAngle[side] = Frame(ot, ow, fo) && Frame(nt, nw, fn) ? AxisAngle(fo, fn, Blend.BladeAxis, side * 3) : 0;
                        }
                    }
                }
                Blend.Active = true;
                Blend.Lead = lead;
                Sway = NormalizeAngle(Sway + Current.Heading(Math.Min((int)Time, Current.FrameCount - 1)) + TurnNow());
            }
            else
            {
                Blend.Active = false;
            }
            startedByCut = Current != null && !Reverse && Time < Current.FrameCount - 1;
            Current = next;
            Time = 0;
            Ended = false;
            Delay = 0;
            Reverse = false;
            Turn = 0;
            DrawHeading = false;
        }

        // The clip's heading at the playhead, from its first frame. was: root channel 1 in ai_obj_angle_0_2pi (ai 0x10054700)
        public float HeadingNow()
        {
            float forward, now, side, first;
            SampleRoot(Time, out forward, out now, out side);
            SampleRoot(0, out forward, out first, out side);
            return Soulbringer.Actors.PlayerMover.AngleDiff(now, first);
        }

        // The share of Turn reached at the playhead. was: ai_source_cursor_ctor's wrapper over the clip (ai 0x10055440)
        public float TurnNow()
        {
            return Turn == 0 || Current == null || Current.FrameCount < 2 ? 0 : Turn * Time / (Current.FrameCount - 1);
        }

        // The clip stops here and plays back to its first frame. was: ai.dll's end-of-tick pass ai 0x10053570: the wrapper
        // 0x1007ed04 (the first `frame` + 1 frames of the clip) under the reversing one 0x1007e4c4
        public void Recoil()
        {
            Reverse = true;
            Ended = false;
        }

        // Longest offset point i may get at a re-cut (rebuild choice; Play scales the whole offset by the tightest
        // point). The original changes motion only at a clip end (ai_obj_select_next_motion ai 0x10055440) and reads
        // the old wrapper at its last frame (ai_obj_set_motion_wrapper ai 0x10055220 passes its frame count - 1 to
        // ai_named_resource_bundle_variant_ctor ai 0x100461f0), where the old offset is used up to at most its lead:
        // its new offset is never longer than the raw pose jump plus that lead. The rebuild cuts clips mid-way and
        // carries the old offset at its weight now (continuity), about 1 for a leg whose foot has not lifted yet: a
        // person whose mover flipped between walk and turn-in-place every tick added the clips' first-frame motion to
        // it each tick, without bound (a thard townswoman's leg card several times her height, playtest 2026-12-06).
        // Here the offset may stay as long as the old one was, or reach the raw jump (old clip now -> new clip's
        // frame 0, turned as in Play) plus the old lead, whichever is longer.
        float CarryCap(int i, float s, float c, float oldLength, float oldLead)
        {
            float x = raw[i * 3];
            float z = raw[i * 3 + 2];
            float dx = x * c - z * s - tmp2[i * 3];
            float dy = raw[i * 3 + 1] - tmp2[i * 3 + 1];
            float dz = x * s + z * c - tmp2[i * 3 + 2];
            float jump = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return Math.Max(oldLength, jump + oldLead);
        }

        // Advances the playhead by dt seconds. At the clip end it reports the footstep (walk-type clips) and
        // ClipEnded; if that plays a new clip the leftover time carries into it, else the last frame is held.
        public void Advance(float dt, IAnimationEvents events)
        {
            if (Current == null || Ended)
                return;
            float frames = dt * FramesPerSecond * Rate;
            if (Reverse)
            {
                Time = Math.Max(0, Time - frames);
                Ended = Time <= 0;
                return;
            }
            if (Delay > 0)
            {
                float wait = Math.Min(Delay, frames);
                Delay -= wait;
                frames -= wait;
            }
            Time += frames;
            int guard = 0;
            while (!Ended && Time >= Current.FrameCount - 1 && guard++ < 8)
            {
                float carry = Time - (Current.FrameCount - 1);
                ClipRef before = Current;
                if (WalkType && events != null)
                    events.Footstep(this, Current.SwingFoot());
                if (events != null)
                    events.ClipEnded(this);
                if (Current == before && Time >= Current.FrameCount - 1)
                {
                    Time = Current.FrameCount - 1;
                    Ended = true;
                }
                else if (Current != before)
                {
                    Time = carry;
                }
            }
        }

        // Root channels (forward, heading, sideways) of the current clip at a fractional frame (lerp).
        public void SampleRoot(float ft, out float fwd, out float heading, out float side)
        {
            float[] r = Current.Clip.Root;
            int last = Current.FrameCount - 1;
            if (ft < 0) ft = 0;
            if (ft > last) ft = last;
            int f0 = (int)ft;
            int f1 = Math.Min(f0 + 1, last);
            float u = ft - f0;
            fwd = r[f0 * 3] + (r[f1 * 3] - r[f0 * 3]) * u;
            float h0 = r[f0 * 3 + 1], h1 = r[f1 * 3 + 1];
            float dh = h1 - h0;
            if (dh > Math.PI) dh -= (float)(2 * Math.PI);
            if (dh < -Math.PI) dh += (float)(2 * Math.PI);
            heading = h0 + dh * u;
            side = r[f0 * 3 + 2] + (r[f1 * 3 + 2] - r[f0 * 3 + 2]) * u;
        }

        // The integer frame (what the original samples; events and root motion use it).
        public int Frame()
        {
            int f = (int)Math.Floor(Time);
            if (f < 0)
                f = 0;
            if (Current != null && f > Current.FrameCount - 1)
                f = Current.FrameCount - 1;
            return f;
        }

        // Pose at the fractional playhead, in the clip's frame (x forward, y up, z right; capture units = world
        // units), with the transition offset applied. out3 holds 35 x 3 floats.
        public void SamplePose(float[] out3)
        {
            float ft = Math.Min(Math.Max(Time, 0), Current.FrameCount - 1);
            SampleWeaponPose(Current, ft, out3);
            if (!Blend.Active || Current.Clip.PointCount != Points)
                return;
            float rawFoot0 = Dist(out3, 17, 19), rawFoot1 = Dist(out3, 18, 20);
            Array.Copy(out3, raw, Points * 3);
            int n = Current.FrameCount;
            float d0 = Current.FootTravel(0, ft), d1 = Current.FootTravel(1, ft);
            float e0 = Current.FootTravel(0, n - 1), e1 = Current.FootTravel(1, n - 1);
            for (int i = 0; i < Points; i++)
            {
                int k = TransitionBlend.PointClass(i);
                int track = k < 0 ? 0 : k % 2;
                float w = TransitionBlend.Weight(k, ft, n, track == 0 ? d0 : d1, track == 0 ? e0 : e1, Blend.Length[i], Blend.Lead);
                out3[i * 3] += w * Blend.Offset[i * 3];
                out3[i * 3 + 1] += w * Blend.Offset[i * 3 + 1];
                out3[i * 3 + 2] += w * Blend.Offset[i * 3 + 2];
            }
            if (!StaffWeapon)
            {
                // Weapon tip and twist: the clip's blade frame turned about its model origin by the part w of the fixed rotation
                // from the new clip's first frame to the old pose (Play), instead of moved in a straight line, which passed
                // the blade through zero length and flipped it when the two directions were far apart (rebuild; the
                // model origin carries its own offset, Play).
                float wb = TransitionBlend.Weight(-1, ft, n, 0, 0, 0, 0);
                for (int limb = 29, side = 0; limb + 2 < Points; limb += 3, side++)
                {
                    int grip = limb + 1;
                    float ang = Blend.BladeAngle[side] * wb;
                    for (int e = 0; e < 2; e++)
                    {
                        int pt = limb + 2 * e;
                        float rx, ry, rz;
                        Rotate(raw[pt * 3] - raw[grip * 3], raw[pt * 3 + 1] - raw[grip * 3 + 1], raw[pt * 3 + 2] - raw[grip * 3 + 2],
                            Blend.BladeAxis, side * 3, ang, out rx, out ry, out rz);
                        out3[pt * 3] = out3[grip * 3] + rx;
                        out3[pt * 3 + 1] = out3[grip * 3 + 1] + ry;
                        out3[pt * 3 + 2] = out3[grip * 3 + 2] + rz;
                    }
                }
            }
            // Rebuild choice: the ankle and the toe of a foot get different weights (their offsets differ), which
            // stretched the foot card up to a third longer during transitions ("enlarged feet"). The toe is put back
            // at the clip's own ankle-toe distance along the blended direction, so a foot keeps its length.
            KeepLength(out3, 17, 19, rawFoot0);
            KeepLength(out3, 18, 20, rawFoot1);
        }

        // ai:0x10049600, installed by ai:0x10054f60 before transition blending.
        // Both endpoints are measured from the child's point30, not from the hand.
        void SampleWeaponPose(ClipRef clip, float time, float[] points)
        {
            SampleRaw(clip, time, points);
            if (clip.Clip.PointCount != Points) return;
            float dx = points[29 * 3] - points[30 * 3];
            float dy = points[29 * 3 + 1] - points[30 * 3 + 1];
            float dz = points[29 * 3 + 2] - points[30 * 3 + 2];
            float len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (len < 0.001f) return;
            float tip = StaffWeapon ? StaffTip : WeaponTip;
            float origin = StaffWeapon ? StaffOrigin : 0;
            for (int k = 0; k < 3; k++)
            {
                float axis = (k == 0 ? dx : k == 1 ? dy : dz) / len;
                float b = points[30 * 3 + k];
                points[29 * 3 + k] = b + tip * axis;
                points[30 * 3 + k] = b + origin * axis;
            }
        }

        // The wrapper's weapon points along the blade from the clip's point 30 (ai:0x100531d0 actor +0x20 / +0x24):
        // every weapon 0 .. 160, a class 3 weapon (staff) -185 .. 265. This pair is also the weapon's contact
        // segment (ai_get_selected_joint_pair_positions ai:0x100585e0, swept by ai:0x10002490 / ai:0x10035ac0).
        public const float WeaponTip = 160.0f;
        public const float StaffTip = 265.0f;
        public const float StaffOrigin = -185.0f;

        float[] raw = new float[Points * 3];

        // Rodrigues: v turned by `angle` about the unit axis ax[o..o+2].
        static void Rotate(float vx, float vy, float vz, float[] ax, int o, float angle, out float x, out float y, out float z)
        {
            float kx = ax[o], ky = ax[o + 1], kz = ax[o + 2];
            float c = (float)Math.Cos(angle), sn = (float)Math.Sin(angle);
            float dot = kx * vx + ky * vy + kz * vz;
            float cx = ky * vz - kz * vy, cy = kz * vx - kx * vz, cz = kx * vy - ky * vx;
            x = vx * c + cx * sn + kx * dot * (1 - c);
            y = vy * c + cy * sn + ky * dot * (1 - c);
            z = vz * c + cz * sn + kz * dot * (1 - c);
        }

        // Orthonormal blade frame (columns: blade, twist, side) from the tip and twist vectors off the grip.
        static bool Frame(float[] tip, float[] tw, float[] m)
        {
            float l = (float)Math.Sqrt(tip[0] * tip[0] + tip[1] * tip[1] + tip[2] * tip[2]);
            if (l < 1e-4f) return false;
            float ax = tip[0] / l, ay = tip[1] / l, az = tip[2] / l;
            float d = tw[0] * ax + tw[1] * ay + tw[2] * az;
            float ux = tw[0] - d * ax, uy = tw[1] - d * ay, uz = tw[2] - d * az;
            float ul = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz);
            if (ul < 1e-4f) return false;
            ux /= ul; uy /= ul; uz /= ul;
            m[0] = ax; m[1] = ay; m[2] = az;
            m[3] = ux; m[4] = uy; m[5] = uz;
            m[6] = ay * uz - az * uy; m[7] = az * ux - ax * uz; m[8] = ax * uy - ay * ux;
            return true;
        }

        // The rotation taking frame b to frame a (R = A B^T) as axis (into axis[o..]) and angle.
        static float AxisAngle(float[] a, float[] b, float[] axis, int o)
        {
            float[] r = new float[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i * 3 + j] = a[i] * b[j] + a[3 + i] * b[3 + j] + a[6 + i] * b[6 + j];
            float tr = r[0] + r[4] + r[8];
            float angle = (float)Math.Acos(Math.Max(-1.0, Math.Min(1.0, (tr - 1) * 0.5)));
            float x = r[7] - r[5], y = r[2] - r[6], z = r[3] - r[1];
            float l = (float)Math.Sqrt(x * x + y * y + z * z);
            if (l < 1e-5f)
            {
                if (angle < 0.1f) { axis[o] = 1; axis[o + 1] = 0; axis[o + 2] = 0; return 0; }
                // 180 degrees: the axis is the column of R + I with the largest norm
                int best = 0; float bl = -1;
                for (int j = 0; j < 3; j++)
                {
                    float cx = r[j] + (j == 0 ? 1 : 0), cy = r[3 + j] + (j == 1 ? 1 : 0), cz = r[6 + j] + (j == 2 ? 1 : 0);
                    float cl = cx * cx + cy * cy + cz * cz;
                    if (cl > bl) { bl = cl; best = j; }
                }
                x = r[best] + (best == 0 ? 1 : 0); y = r[3 + best] + (best == 1 ? 1 : 0); z = r[6 + best] + (best == 2 ? 1 : 0);
                l = (float)Math.Sqrt(x * x + y * y + z * z);
            }
            axis[o] = x / l; axis[o + 1] = y / l; axis[o + 2] = z / l;
            return angle;
        }

        static float Dist(float[] p, int a, int b)
        {
            float x = p[b * 3] - p[a * 3], y = p[b * 3 + 1] - p[a * 3 + 1], z = p[b * 3 + 2] - p[a * 3 + 2];
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }

        static void KeepLength(float[] p, int a, int b, float length)
        {
            float d = Dist(p, a, b);
            if (d < 1e-3f)
                return;
            float k = length / d;
            for (int c = 0; c < 3; c++)
                p[b * 3 + c] = p[a * 3 + c] + (p[b * 3 + c] - p[a * 3 + c]) * k;
        }

        // Clip pose at a fractional frame: lerp between the two integer frames (B4).
        public static void SampleRaw(ClipRef clip, float ft, float[] out3)
        {
            int last = clip.FrameCount - 1;
            int f0 = (int)Math.Floor(ft);
            if (f0 < 0) f0 = 0;
            if (f0 > last) f0 = last;
            int f1 = Math.Min(f0 + 1, last);
            float u = ft - f0;
            if (u < 0) u = 0;
            if (u > 1) u = 1;
            float[] p = clip.Clip.Points;
            int pc = clip.Clip.PointCount;
            for (int i = 0; i < out3.Length / 3; i++)
            {
                if (i >= pc)
                {
                    out3[i * 3] = out3[i * 3 + 1] = out3[i * 3 + 2] = 0;
                    continue;
                }
                int a = (f0 * pc + i) * 3;
                int b = (f1 * pc + i) * 3;
                for (int c = 0; c < 3; c++)
                    out3[i * 3 + c] = p[a + c] + (p[b + c] - p[a + c]) * u;
            }
        }

        public static float NormalizeAngle(float a)
        {
            const float TwoPi = (float)(Math.PI * 2);
            a %= TwoPi;
            if (a < 0)
                a += TwoPi;
            return a;
        }
    }
}
