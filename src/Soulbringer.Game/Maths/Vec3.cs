// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Maths
{
    // World position in the original's units: x = map column axis, y = map row axis (256 per cell),
    // z = height (up).
    public struct Vec3
    {
        public float X;
        public float Y;
        public float Z;

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
}
