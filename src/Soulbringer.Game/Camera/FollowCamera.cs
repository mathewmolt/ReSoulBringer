// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Camera
{
    // The follow camera of docs/mechanics/camera.md B2: a smoothed look-at point at the hero's ground + 100, an
    // eye on a rigid arc (fixed pitch 26.03 degrees, distance 2279.1) at the smoothed yaw, frame-rate independent
    // exponential smoothing. Yaw 0 puts the eye south of the target (+y), looking north. World units, z up.
    // Region pull-in (A6 c) when Regions is set. Not yet: the terrain ray and map-edge shortening of B5 (only the
    // eye clearance), occluder fade (B6).
    // was: gfx_camera_update_follow_goals -- replaced
    public class FollowCamera
    {
        public Vec3 Target;
        public Vec3 Eye;
        public float Yaw;
        public float Pitch = CameraSettings.DefaultPitch;
        public float Distance = CameraSettings.BaseDistance;
        public float GoalYaw;
        public float GoalPitch = CameraSettings.DefaultPitch;
        public float GoalZoom = 1.0f;
        // Mouse wheel zoom (rebuild design, docs/mechanics/camera.md B7): 0 = the normal follow distance,
        // ZoomSteps = the original's Z-key zoom (half distance and height, same pitch). Smoothed by TauZoom.
        public const int ZoomSteps = 4;
        public int ZoomStep;
        // NormalCam / FreeCam (0x6b8130, initially 1; not saved): while set the eye is kept above the terrain
        // (gfx_camera_update_frame 0x4518b0 -> gfx_camera_keep_above_terrain). FreeCam lets it pass below.
        public bool KeepAboveTerrain = true;
        public LevelTerrain Regions;        // .rom regions for the pull-in; null = none
        // The drunken roll (ale / booze, camera.md A9): the view is turned by Shake.Roll about its axis.
        public CameraShake Shake = new CameraShake();
        // Boulder's camera bump (0x4e9ae0: g_camera_b_cur[2] += size): the look-at's current height jumps and the B
        // smoothing brings it back to its goal. The eye goal A is derived from B's goal (0x44e864), not its current
        // value, so the eye does not move with it: BumpZ is the part of Target.Z above the follow path.
        public float BumpZ;

        public void Bump(float height)
        {
            if (height == 0)
                return;
            Target.Z += height;
            BumpZ += height;
        }

        // Wheel notches: positive zooms in.
        public void StepZoom(int notches)
        {
            ZoomStep = Math.Clamp(ZoomStep + notches, 0, ZoomSteps);
        }

        public float ZoomGoal(bool zHeld)
        {
            if (zHeld)
                return CameraSettings.ZoomedFactor;
            return 1.0f - (1.0f - CameraSettings.ZoomedFactor) * ZoomStep / ZoomSteps;
        }

        // Level entry / cut: state = goals, no smoothing.
        public void SnapTo(Vec3 heroGround, float yaw, IGroundHeight ground)
        {
            Target = new Vec3(heroGround.X, heroGround.Y, heroGround.Z + CameraSettings.TargetHeight);
            BumpZ = 0;
            Yaw = yaw;
            GoalYaw = yaw;
            Pitch = GoalPitch;
            Distance = CameraSettings.BaseDistance * GoalZoom;
            UpdateEye(ground);
        }

        // The numpad camera keys, in the original's else-if order (only the first held key acts; Z zooms only when no
        // numpad key is held, so turning while zoomed goes back out to the normal distance). Returns whether Z zooms.
        // was: gfx_camera_update_frame (0x4518b0) key block
        public bool ApplyKeys(CameraInput input, float heroHeading, float dt)
        {
            if (input.Behind)
                SetGoalYaw(heroHeading + CameraSettings.BehindOffset);
            else if (input.Front)
                SetGoalYaw(heroHeading);
            else if (input.TurnLeft)
                GoalYaw += CameraSettings.KeyTurnPerTick * dt / CameraSettings.KeyTurnTickSeconds;
            else if (input.TurnRight)
                GoalYaw -= CameraSettings.KeyTurnPerTick * dt / CameraSettings.KeyTurnTickSeconds;
            else
                return input.ZoomHeld;
            return false;
        }

        // A yaw goal by the shortest way from the current yaw (the smoothing never takes the long way round).
        public void SetGoalYaw(float yaw)
        {
            GoalYaw = Yaw + ShortestAngle(yaw - Yaw);
        }

        // Level entry, door arrival, teleport: the camera yaw beside the hero's front, on a random side.
        // `rand` is one C-runtime rand() value (0..32767). was: gfx_camera_place_near_player_random_side (0x450f04)
        // NF-029: the original places the camera 36 degrees off the hero's FRONT, which turns WASD (NF-014)
        // around on arrival; the rebuild puts it straight behind the hero (heading + pi, no side offset) so
        // the player keeps walking into the new area with W. The rand value is still consumed by the caller,
        // so the random stream is the same either way. Set OriginalEntryCamera for the original placement.
        public static bool OriginalEntryCamera;
        public static float EntryYaw(float heading, int rand) => EntryYaw(heading, rand, OriginalEntryCamera);

        public static float EntryYaw(float heading, int rand, bool original)
        {
            int side = (int)(rand * 2.0f * (1.0f / 32768.0f));
            float yaw = heading + (side == 1 ? CameraSettings.EntrySideOffset : -CameraSettings.EntrySideOffset);
            return original ? yaw : heading + (float)Math.PI;
        }

        public void Tick(float dt, CameraInput input, Vec3 heroGround, IGroundHeight ground)
        {
            GoalYaw -= input.YawDelta * CameraSettings.Sensitivity;   // mouse right => yaw decreases
            GoalZoom = ZoomGoal(input.ZoomHeld);
            Vec3 goal = new Vec3(heroGround.X, heroGround.Y, heroGround.Z + CameraSettings.TargetHeight);
            float a = 1.0f - (float)Math.Exp(-dt / CameraSettings.TauTarget);
            Target.X += (goal.X - Target.X) * a;
            Target.Y += (goal.Y - Target.Y) * a;
            Target.Z += (goal.Z - Target.Z) * a;
            BumpZ -= BumpZ * a;
            if (Math.Abs(BumpZ) < 1e-3f)
                BumpZ = 0;
            Yaw += ShortestAngle(GoalYaw - Yaw) * (1.0f - (float)Math.Exp(-dt / CameraSettings.TauYaw));
            float z = 1.0f - (float)Math.Exp(-dt / CameraSettings.TauZoom);
            Pitch += (GoalPitch - Pitch) * z;
            Distance += (CameraSettings.BaseDistance * GoalZoom - Distance) * z;
            UpdateEye(ground);
            Shake.Tick(dt / CameraShake.TickSeconds);
        }

        void UpdateEye(IGroundHeight ground)
        {
            float h = Distance * (float)Math.Cos(Pitch);
            float v = Distance * (float)Math.Sin(Pitch);
            Eye = new Vec3(Target.X + h * (float)Math.Sin(Yaw), Target.Y + h * (float)Math.Cos(Yaw), Target.Z - BumpZ + v);
            if (Regions != null)
                PullInToRegion();
            if (ground != null && KeepAboveTerrain)
            {
                float g = ground.GroundHeight(Eye.X, Eye.Y) + CameraSettings.EyeClearance;
                if (Eye.Z < g)
                    Eye.Z = g;
            }
        }

        // Inside a building the eye may not leave the look-at point's region: march from the target toward the eye in
        // 64-unit steps along the 3D line (|A-B|/64 - 1 samples); at the first cell of another region the eye moves to
        // the last sample inside, at the same distance (raised: z = B.z + sqrt(d^2 - h^2)). So indoors the camera looks
        // down steeply from inside the room instead of from beyond its walls.
        // was: gfx_camera_pull_eye_in_to_region_boundary (0x452160), gfx_camera_set_a_goal_xy_keep_dist (0x452f74)
        void PullInToRegion()
        {
            float dx = Eye.X - Target.X, dy = Eye.Y - Target.Y, dz = Eye.Z - (Target.Z - BumpZ);
            float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            float len = d / 64.0f;
            float m = len - 1.0f;
            if (m <= 0)
                return;
            float sx = dx / len, sy = dy / len;
            byte home = Regions.RegionAt((int)Target.X, (int)Target.Y);
            float x = Target.X, y = Target.Y;
            for (int i = 0; i < m; i++)
            {
                x += sx;
                y += sy;
                if (Regions.RegionAt((int)x, (int)y) != home)
                {
                    float px = x - sx, py = y - sy;
                    float hx = px - Target.X, hy = py - Target.Y;
                    float h2 = hx * hx + hy * hy;
                    Eye = new Vec3(px, py, Target.Z - BumpZ + (float)Math.Sqrt(Math.Max(0.0f, d * d - h2)));
                    return;
                }
            }
        }

        public static float ShortestAngle(float a)
        {
            float twoPi = (float)(2 * Math.PI);
            a %= twoPi;
            if (a > Math.PI) a -= twoPi;
            if (a < -Math.PI) a += twoPi;
            return a;
        }
    }
}
