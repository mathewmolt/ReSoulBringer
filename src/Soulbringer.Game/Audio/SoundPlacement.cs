// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;

namespace Soulbringer.Audio
{
    // DirectSound3D rules the original used, as plain gain and pan. Positions are map units (x east, y south,
    // z height); DS3D works in units of 1/256 (one map cell), with min distance 10 and max distance 50 per
    // buffer and the default rolloff 1: full volume within 10 cells, then 10/d, held at 10/50 beyond 50 cells.
    // The listener sits at the midpoint of the camera eye and target.
    // was: snd_3d_start_named_sound (0x5a6f40) pos3d block, snd_listener_update_from_camera (0x593a80)
    public static class SoundPlacement
    {
        public const float UnitsPerDsUnit = 256.0f;
        public const float MinDistance = 10.0f;
        public const float MaxDistance = 50.0f;

        public static float Gain(Vec3 listener, Vec3 source)
        {
            float d = Distance(listener, source) / UnitsPerDsUnit;
            if (d <= MinDistance)
                return 1.0f;
            if (d > MaxDistance)
                d = MaxDistance;
            return MinDistance / d;
        }

        // Pan from the source's bearing against the listener's facing (the camera's look direction on the map):
        // -1 hard left, 1 hard right. A stereo approximation of DS3D's panning; sources near the listener
        // fade towards the centre.
        public static float Pan(Vec3 listener, float forwardX, float forwardY, Vec3 source)
        {
            float dx = source.X - listener.X;
            float dy = source.Y - listener.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            float flen = (float)Math.Sqrt(forwardX * forwardX + forwardY * forwardY);
            if (len < 1.0f || flen < 1e-6f)
                return 0;
            // right of forward (x east, y south): (-fy, fx)
            float rx = -forwardY / flen;
            float ry = forwardX / flen;
            float p = (dx * rx + dy * ry) / len;
            float near = Math.Min(1.0f, len / (MinDistance * UnitsPerDsUnit * 0.25f));
            return Math.Max(-1.0f, Math.Min(1.0f, p * near));
        }

        public static float Distance(Vec3 a, Vec3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
