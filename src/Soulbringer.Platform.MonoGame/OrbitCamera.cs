// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Microsoft.Xna.Framework;

namespace Soulbringer.Platform.MonoGame
{
    // Free debug camera orbiting a target point given in original world units (x, y map, z height).
    // Projection: vertical FOV 42.3 degrees, Hor+ (docs/mechanics/camera.md A10). For comparison shots it can
    // instead use the original's projection: focal length and projection centre in 640x480 pixels.
    public class OrbitCamera
    {
        public const float DefaultFovY = 42.3f;    // degrees, the original 3D viewport (398 px at focal 514.6)
        public const float OriginalFocal = 514.6f; // px at 640x480, zoom 1 (camera.md A10)

        public float TargetX;
        public float TargetY;
        public float TargetZ;
        public float Lift = 100.0f; // target height above the ground while panning (the follow camera uses ground + 100)
        public float Yaw;        // radians, 0 = looking towards +y (south on the map)
        public float Pitch = 0.7f; // radians above the horizon
        public float Distance = 3000.0f;
        public float FovY = MathHelper.ToRadians(DefaultFovY);
        public bool TopDown;     // orthographic straight-down view
        public float OrthoUnitsPerPixel = 16.0f;

        // Original projection (comparison shots): when OriginalFocal640 > 0 the frustum is built from a focal length
        // and centre given in 640x480 pixels and scaled to the target width, like the original's screen maths.
        public float OriginalFocal640;
        public float OriginalCenterX = 266.667f;
        public float OriginalCenterY = 210.0f;

        public Vector3 Target()
        {
            return new Vector3(TargetX, TargetZ, TargetY);
        }

        public Vector3 Eye()
        {
            float c = (float)Math.Cos(Pitch);
            float dx = -(float)Math.Sin(Yaw) * c;
            float dy = -(float)Math.Cos(Yaw) * c;
            float dz = (float)Math.Sin(Pitch);
            return Target() + new Vector3(dx, dz, dy) * Distance;
        }

        // Places the camera at an original eye/look-at pair (world units, z up), e.g. a cam.dat node.
        public void SetLookAt(float eyeX, float eyeY, float eyeZ, float atX, float atY, float atZ)
        {
            TargetX = atX;
            TargetY = atY;
            TargetZ = atZ;
            float dx = eyeX - atX;
            float dy = eyeY - atY;
            float dz = eyeZ - atZ;
            Distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (Distance < 1.0f)
                Distance = 1.0f;
            Pitch = (float)Math.Asin(Math.Clamp(dz / Distance, -1.0f, 1.0f));
            Yaw = (float)Math.Atan2(-dx, -dy);
            TopDown = false;
        }

        public Matrix View()
        {
            if (TopDown)
                return Matrix.CreateLookAt(Target() + new Vector3(0, 100000, 0), Target(), new Vector3(0, 0, -1));
            Vector3 up = Vector3.Up;
            if (Math.Abs(Math.Sin(Pitch)) > 0.999)
            {
                // Straight down: screen up is the horizontal view direction (the original's degenerate look-at).
                up = new Vector3((float)Math.Sin(Yaw), 0, (float)Math.Cos(Yaw));
            }
            return Matrix.CreateLookAt(Eye(), Target(), up);
        }

        public Matrix Projection(int width, int height)
        {
            float near = 10.0f;
            float far = 200000.0f;
            if (TopDown)
                return Matrix.CreateOrthographic(width * OrthoUnitsPerPixel, height * OrthoUnitsPerPixel, 1.0f, 300000.0f);
            if (OriginalFocal640 > 0)
            {
                float scale = width / 640.0f;
                float f = OriginalFocal640 * scale;
                float cx = OriginalCenterX * scale;
                float cy = OriginalCenterY * scale;
                return Matrix.CreatePerspectiveOffCenter(-cx / f * near, (width - cx) / f * near,
                    -(height - cy) / f * near, cy / f * near, near, far);
            }
            // Hor+: the vertical FOV is fixed, wider windows see more sideways.
            return Matrix.CreatePerspectiveFieldOfView(FovY, (float)width / height, near, far);
        }

        // Moves the target in the camera's ground plane: forward along the view direction, right across it.
        public void Pan(float forward, float right)
        {
            float s = (float)Math.Sin(Yaw);
            float c = (float)Math.Cos(Yaw);
            TargetX += s * forward - c * right;
            TargetY += c * forward + s * right;
        }
    }
}
