// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Gallery
{
    // A gallery model vertex: position (render order x, up, z) and page texture coordinates (0..1).
    public struct GalleryVertex
    {
        public Vec3 Position;
        public float U;
        public float V;
    }
}
