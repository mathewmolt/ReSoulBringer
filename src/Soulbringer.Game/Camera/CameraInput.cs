// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Camera
{
    // Camera input accumulated since the last tick (docs/mechanics/camera.md B3). YawDelta in mouse counts,
    // only while the right button is held (the platform layer decides).
    public struct CameraInput
    {
        public float YawDelta;
        public float PitchSteps;
        public bool ZoomHeld;
        // The original's numpad camera keys (gfx_camera_update_frame 0x4518b0), held state. One of them acts per
        // tick, in the original's else-if order: Behind (numpad 2), Front (numpad 8), TurnLeft (numpad 4),
        // TurnRight (numpad 6), then ZoomHeld (Z).
        public bool Behind;
        public bool Front;
        public bool TurnLeft;
        public bool TurnRight;
    }
}
