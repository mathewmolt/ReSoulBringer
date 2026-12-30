// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.Model;
using Soulbringer.Play;

namespace Soulbringer.Combat
{
    // How far a move's weapon tip reaches in front of the attacker at the move's hit frame, from the clip and the
    // held model (docs/mechanics/combat-melee.md A1b "Spacing"). The original has no per-weapon approach range
    // (ai_check_attack_approach_clear ai 0x10024090 approaches to the map's grid value [ai 0x10085524]+0x50, the
    // same for every weapon) and hits by contact (combat_handle_weapon_contact 0x45c8cc), so the spacing in
    // its fights comes from where the drawn weapon ends up. The rebuild derives it the same way:
    // tip = grip (point 30) + blade direction (30 -> 29) * model length, where the held model is drawn in an
    // orthonormal frame at item-model scale (gfx_draw_actor_held_item_model 0x41c91c), so the model's +x extent is
    // the visible grip-to-tip length (knife 27, broadsword 184, greatsword 218, mace 70 units).
    public static class WeaponReach
    {
        // The model's grip -> tip length in world units: its largest +x (blade axis) at ItemModelScale.
        public static float ModelLength(ObModel m)
        {
            if (m == null || m.Vertices == null || m.Vertices.Length == 0)
                return -1;
            int best = int.MinValue;
            foreach (ObVertex v in m.Vertices)
                best = Math.Max(best, v.X);
            return best * PlaySession.ItemModelScale;
        }

        // The tip (grip point 30 + blade direction 30 -> 29 x blade) in the clip's pose frame at a frame:
        // x forward, z right (AnimationPlayer.SamplePose).
        public static void Tip(ClipRef clip, int frame, float blade, out float x, out float z)
        {
            float[] p = new float[MotionLibrary.HumanoidPoints * 3];
            AnimationPlayer.SampleRaw(clip, Math.Max(0, Math.Min(frame, clip.FrameCount - 1)), p);
            float gx = p[30 * 3], gy = p[30 * 3 + 1], gz = p[30 * 3 + 2];
            float ax = p[29 * 3] - gx, ay = p[29 * 3 + 1] - gy, az = p[29 * 3 + 2] - gz;
            float l = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            x = gx;
            z = gz;
            if (l < 1e-3f)
                return;
            x += ax / l * blade;
            z += az / l * blade;
        }

        // The clip's root travel (forward, right, turn) from its first frame. Attack clips carry a large step:
        // knife DAHR1 reaches forward 177 / right 225 / turned -1.17 rad mid-clip and returns to about 0 at the
        // end. The rebuild plays attacks in place (docs/mechanics/combat-melee.md A1b "Attack root track").
        public static void Root(ClipRef clip, int frame, out float fwd, out float side, out float turn)
        {
            float[] r = clip.Clip.Root;
            fwd = side = turn = 0;
            if (r == null || r.Length < clip.FrameCount * 3)
                return;
            frame = Math.Max(0, Math.Min(frame, clip.FrameCount - 1));
            fwd = r[frame * 3] - r[0];
            side = r[frame * 3 + 2] - r[2];
            turn = PlayerMover.AngleDiff(r[frame * 3 + 1], r[1]);
        }

        // Grip and tip in the pose frame (x forward, y up, z right) at a fractional frame.
        public static void Blade(ClipRef clip, float frame, float blade, float[] grip, float[] tip)
        {
            float[] p = new float[MotionLibrary.HumanoidPoints * 3];
            AnimationPlayer.SampleRaw(clip, Math.Max(0, Math.Min(frame, clip.FrameCount - 1)), p);
            float ax = p[29 * 3] - p[30 * 3], ay = p[29 * 3 + 1] - p[30 * 3 + 1], az = p[29 * 3 + 2] - p[30 * 3 + 2];
            float l = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            if (l < 1e-3f)
                l = 1;
            for (int c = 0; c < 3; c++)
            {
                grip[c] = p[30 * 3 + c];
                tip[c] = grip[c] + (c == 0 ? ax : c == 1 ? ay : az) / l * blade;
            }
        }

        // The furthest point the tip reaches over the clip toward the target, played in place: along the pose frame's
        // direction `aim` radians right of forward (the stance angle, angle.txt: the stance heading is target + aim).
        public static float MaxTipForward(ClipRef clip, float blade, float aim = 0)
        {
            float best = float.MinValue;
            float ca = (float)Math.Cos(aim), sa = (float)Math.Sin(aim);
            for (int f = 0; f < clip.FrameCount; f++)
            {
                float x, z;
                Tip(clip, f, blade, out x, out z);
                best = Math.Max(best, x * ca + z * sa);
            }
            return best;
        }

        // The centre distance at which the move's tip, at its furthest forward point, comes TipContact short of the
        // target's centre (on its torso): reach + contact.
        public static float Standoff(ClipRef clip, float blade, float contact, float aim = 0)
        {
            return MaxTipForward(clip, blade, aim) + contact;
        }
    }
}
