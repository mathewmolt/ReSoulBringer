// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;

namespace Soulbringer.Interaction
{
    // One pick clip of a character type's NORM set (Info.txt "pickl pick 146"): the clip, its event frame and where
    // the picking hand is at that frame, in the frame of the clip's start (forward, right, height above the ground
    // under the actor). was: ai_parse_pick_action_line_add_entry (ai 0x1003d900): entry +8 frame, +0xc height (the
    // motion-group key), +0x10 / +0x14 the hand's planar offset, +0x18 / +0x1c the clip
    public class PickEntry
    {
        public string Name;       // "pickl", "pickm", "pickh"
        public ClipRef Clip;
        public int Frame;         // the item leaves the world when the playhead's integer frame reaches this
        public float Height;      // hand height at Frame: the key the clip is chosen by
        public float Forward;     // hand offset at Frame from the actor's start position, along its start heading
        public float Right;       // ... and to its right
    }

    // The hero's pick-up / search / reach action (docs/mechanics/world-items.md A4): the clip whose hand height at
    // its event frame is closest to the target's height above the actor's ground, played once; the callback (pick up,
    // search, read a sign) runs at the event frame.
    // was: ai_actor_install_two_record_list_child_130 (ai 0x10008ad0), ai_task_start_closest_anim_entry_once
    //      (ai 0x100258d0), ai_obj_get_anim_key_float (ai 0x10059b70)
    public static class PickMotion
    {
        // The picking hand: point 10 (the left hand; 9 holds the weapon). The original takes the point index from
        // its type data (+0xa0 of the set object, not traced); point 10 is the hand that reaches the item in all
        // three male clips (pickl: 19.6 above the ground, 79 units ahead).
        public const int HandPoint = 10;
        // The original's walk-to arrive tolerances (ai 0x10008ad0 -> ai_two_interface_owner_ctor_at_pos): 60 units
        // and 0x3eb2b3ea = 0.349 rad (20 degrees).
        public const float ArriveTolerance = 60.0f;
        public const float ArriveAngle = 0.349f;

        // The pick entries of a character type's NORM set, in Info.txt order.
        public static List<PickEntry> Load(IFileSystem fs, MotionLibrary lib, string type)
        {
            List<PickEntry> l = new List<PickEntry>();
            string path = "mcap/" + type + "/norm/Info.txt";
            if (fs == null || lib == null || !fs.Exists(path))
                return l;
            foreach (MotionInfoEntry e in MotionInfo.Parse(fs.ReadAllText(path)).Entries)
            {
                if (!string.Equals(e.Action, "pick", StringComparison.OrdinalIgnoreCase) || e.Start < 0)
                    continue;
                ClipRef c;
                try { c = lib.Resolve("norm", e.Clip, false); }
                catch (Exception) { continue; }
                if (c == null || c.FrameCount < 2)
                    continue;
                PickEntry p = new PickEntry();
                p.Name = e.Clip.ToLowerInvariant();
                p.Clip = c;
                p.Frame = Math.Min(e.Start, c.FrameCount - 1);
                HandAt(c, p.Frame, out p.Forward, out p.Right, out p.Height);
                l.Add(p);
            }
            return l;
        }

        // The hand point at `frame` seen from the clip's start: the root's forward/sideways travel plus the point
        // turned by the heading channel (the points are stored in the frame of the clip's yaw; animation.md A4).
        // The original's entry computation does the same (ai_vcall_rotated_offset_vec ai 0x10043c60 with the
        // heading channel added to the angle).
        public static void HandAt(ClipRef c, int frame, out float forward, out float right, out float height)
        {
            PointAt(c, frame, HandPoint, out forward, out right, out height);
        }

        // ... for any point of the clip (TDCapture's point b at frame a, ai_obj_motion_get_heading_and_distance 0x100595f0).
        public static void PointAt(ClipRef c, int frame, int point, out float forward, out float right, out float height)
        {
            float[] pts = new float[MotionLibrary.HumanoidPoints * 3];
            AnimationPlayer.SampleRaw(c, frame, pts);
            float[] r = c.Clip.Root;
            float a = r[frame * 3 + 1] - r[1];
            float px = pts[point * 3], py = pts[point * 3 + 1], pz = pts[point * 3 + 2];
            float s = (float)Math.Sin(a), co = (float)Math.Cos(a);
            forward = (r[frame * 3] - r[0]) + px * co + pz * s;
            right = (r[frame * 3 + 2] - r[2]) + pz * co - px * s;
            height = py;
        }

        // TDCapture's offset of point `point` at `frame` (the stand point is the scripted point minus this, turned by the
        // point's angle). The same rotated point as PointAt, but both root reads pass channel 0 (ai 0x1005965a and
        // 0x1005966a push 0; the pick entries read channel 2 for the sideways part, ai 0x1003d900): the forward travel
        // is added to the sideways offset as well, in place of the sideways travel.
        // was: ai_obj_motion_get_heading_and_distance (ai 0x100595f0)
        public static void CaptureOffset(ClipRef c, int frame, int point, out float forward, out float right)
        {
            float height;
            PointAt(c, frame, point, out forward, out right, out height);
            float[] r = c.Clip.Root;
            right = right - (r[frame * 3 + 2] - r[2]) + (r[frame * 3] - r[0]);
        }

        // The entry whose key is closest to the target's height above the actor's ground (the first on a tie).
        // was: ai_task_start_closest_anim_entry_once (ai 0x100258d0)
        public static PickEntry Choose(List<PickEntry> entries, float height)
        {
            PickEntry best = null;
            float bestD = 0;
            foreach (PickEntry e in entries)
            {
                float d = Math.Abs(e.Height - height);
                if (best == null || d < bestD)
                {
                    best = e;
                    bestD = d;
                }
            }
            return best;
        }

        // Where the hero stands, facing `heading`, so that the entry's hand lands on (tx, ty) at the event frame.
        // Pass the mean of the type's entries for the original walk-to approach (type record +0xc angle,
        // +0x10 distance); its 60 units / 20 degrees tolerances mean the hand only comes near the item.
        public static void StandPoint(PickEntry e, float tx, float ty, float heading, out float x, out float y)
        {
            float s = (float)Math.Sin(heading), c = (float)Math.Cos(heading);
            // forward = (sin h, cos h), right = (-cos h, sin h) (HeroAnimator.Pose)
            x = tx - (e.Forward * s - e.Right * c);
            y = ty - (e.Forward * c + e.Right * s);
        }

        // The heading from (x, y) that puts the hand on (tx, ty): the bearing to the target minus the hand's angle
        // off the forward axis, so a stand point in line with the approach direction is used.
        public static float FacingFor(PickEntry e, float x, float y, float tx, float ty)
        {
            float bearing = Soulbringer.Actors.PlayerMover.HeadingOf(tx - x, ty - y);
            float off = (float)Math.Atan2(-e.Right, e.Forward);   // the hand's bearing off the heading
            return AnimationPlayer.NormalizeAngle(bearing - off);
        }
    }
}
