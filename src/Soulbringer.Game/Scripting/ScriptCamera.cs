// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;

namespace Soulbringer.Scripting
{
    // The scripted camera of CamCut/CamPan <cam.dat node>: while Active it holds eye (A) and look-at (B) goals and
    // replaces the follow camera. CamCut/CamPan <person> instead points the follow camera at that person (Follow). A cut sets the current vectors at once; a pan approaches the goals each 30 ms
    // tick, either by a fraction of the remaining distance (SetCamMoveNormal [percent], default 10 %) or at a
    // constant speed in units per tick (SetCamMoveConstant [speed]). docs/mechanics/camera.md A3, A8.
    // was: gfx_camera_set_target_node (0x4508a8), script_handler_camera_commands (0x5f0990)
    public class ScriptCamera
    {
        public const float DefaultFraction = 0.1f;

        public bool Active;
        // The person the follow camera tracks instead of the hero after CamCut/CamPan/CamCentre <person>
        // (g_camera_target_obj_id 0x3575f84); null = the hero. Only used while Active is false.
        // was: gfx_camera_focus_on_named_target (0x44e094), gfx_camera_snap_to_named_target (0x44e254)
        public Soulbringer.Combat.Fighter Follow;
        public Vec3 Eye, Target;
        public Vec3 GoalEye, GoalTarget;
        public bool Constant;           // SetCamMoveConstant
        public float Fraction = DefaultFraction;
        public float Speed = 5.0f;      // units per 30 ms tick (0x6b811c)

        public void Cut(Vec3 eye, Vec3 target)
        {
            Active = true;
            Eye = GoalEye = eye;
            Target = GoalTarget = target;
        }

        // Pan from `fromEye/fromTarget` (the camera now) to the goals.
        public void Pan(Vec3 fromEye, Vec3 fromTarget, Vec3 eye, Vec3 target)
        {
            if (!Active)
            {
                Eye = fromEye;
                Target = fromTarget;
            }
            Active = true;
            GoalEye = eye;
            GoalTarget = target;
        }

        public bool Settled()
        {
            return !Active || (Dist(Eye, GoalEye) < 1.0f && Dist(Target, GoalTarget) < 1.0f);
        }

        // Jumps to the goals (fast-forward).
        public void Finish()
        {
            Eye = GoalEye;
            Target = GoalTarget;
        }

        // Advances by `ticks` 30 ms ticks of real time (g_frame_dt).
        public void Update(float ticks)
        {
            if (!Active)
                return;
            if (Constant)
            {
                StepTogether(Speed * ticks);
                return;
            }
            Eye = Step(Eye, GoalEye, ticks);
            Target = Step(Target, GoalTarget, ticks);
        }

        // SetCamMoveConstant: eye and look-at cover the same fraction of what is left and arrive together; `move` is how
        // far the middle of the two goes. Moving each at the raw speed made shadpass's BaneRalliesTroops pan 45 s long
        // instead of 26 s (playtest 2026-12-17). Not modelled: the original skips a step of 1 unit or less in a frame.
        // was: gfx_camera_coupled_smooth_step (0x454480)
        void StepTogether(float move)
        {
            float mx = (GoalEye.X - Eye.X + GoalTarget.X - Target.X) * 0.5f;
            float my = (GoalEye.Y - Eye.Y + GoalTarget.Y - Target.Y) * 0.5f;
            float mz = (GoalEye.Z - Eye.Z + GoalTarget.Z - Target.Z) * 0.5f;
            float left = (float)Math.Sqrt(mx * mx + my * my + mz * mz);
            if (left == 0)
                return;   // as the original: at the goals, or the two would move exactly against each other
            if (move >= left)
            {
                Finish();
                return;
            }
            float k = move / left;
            Eye = Toward(Eye, GoalEye, k);
            Target = Toward(Target, GoalTarget, k);
        }

        static Vec3 Toward(Vec3 cur, Vec3 goal, float k)
        {
            return new Vec3(cur.X + (goal.X - cur.X) * k, cur.Y + (goal.Y - cur.Y) * k, cur.Z + (goal.Z - cur.Z) * k);
        }

        Vec3 Step(Vec3 cur, Vec3 goal, float ticks)
        {
            float d = Dist(cur, goal);
            if (d < 0.01f)
                return goal;
            return Toward(cur, goal, 1.0f - (float)Math.Pow(1.0f - Fraction, ticks));
        }

        static float Dist(Vec3 a, Vec3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
