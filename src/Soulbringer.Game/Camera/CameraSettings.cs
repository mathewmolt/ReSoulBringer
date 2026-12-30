// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Camera
{
    // Follow-camera constants (docs/mechanics/camera.md B2).
    public static class CameraSettings
    {
        public const float BaseDistance = 2279.1f;     // sqrt(2048^2 + 1000^2)
        public const float DefaultPitch = 0.45431f;    // 26.03 degrees (atan(1000 / 2048))
        public const float TargetHeight = 100.0f;      // g_camera_target_height
        public const float TauTarget = 0.134f;
        public const float TauYaw = 0.06f;
        public const float TauZoom = 0.15f;
        public const float Sensitivity = 0.004f;       // rad per mouse count
        public const float ZoomedFactor = 0.5f;
        public const float FovY = 0.73827f;            // 42.3 degrees vertical
        public const float Near = 64.0f;
        public const float Far = 200000.0f;
        // Numpad 4 / 6: gfx_camera_orbit_by_mouse(-+W/40) per frame = (1/40) * 1.6 * 4.0 = 0.16 rad, applied here per
        // 30 ms game tick (the original frame unit, g_frame_dt) so the rate does not depend on the frame rate.
        public const float KeyTurnPerTick = 0.16f;
        public const float KeyTurnTickSeconds = 0.03f;
        // Numpad 2: yaw = hero heading + 3.1412598 (double 0x367abf0, not quite pi); numpad 8: yaw = heading.
        public const float BehindOffset = 3.1412598f;
        // Level entry / teleport (gfx_camera_place_near_player_random_side 0x450f04): yaw = heading +- 0.62825197
        // (floats 0x367ab54 / 0x367ab6c), side = (int)(rand() * 2.0 * (1 / 32768.0)) == 1 ? + : -.
        public const float EntrySideOffset = 0.62825197f;
        public const float EyeClearance = 50.0f;       // eye stays this far above the ground under it (B5 4)
    }
}
