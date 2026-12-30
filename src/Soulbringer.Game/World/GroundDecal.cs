// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.World
{
    // Height of a flat ground decal's vertex (target ring, blood, glyphs, spider decals). The original lays these
    // on the terrain split at cell edges; in the rebuild walls are often terrain height steps, so a vertex that
    // samples the top/bottom of a step would stretch the decal into a long vertical stripe. Rebuild: the vertex
    // height is clamped to the anchor height (ground under the decal centre) +- MaxSlope * horizontal distance,
    // capped at MaxRise, so gentle slopes are followed and steps are not. Same idea as SnowSplat.CornerHeight.
    public static class GroundDecal
    {
        public const float MaxSlope = 0.5f;
        public const float MaxRise = 32.0f;

        public static float Clamp(float ground, float anchor, float distance)
        {
            float lim = System.Math.Min(MaxRise, MaxSlope * System.Math.Abs(distance));
            if (ground > anchor + lim)
                return anchor + lim;
            if (ground < anchor - lim)
                return anchor - lim;
            return ground;
        }

        public static float Height(IGroundHeight ground, float x, float y, float cx, float cy, float anchor)
        {
            float g = ground.GroundHeight(x, y);
            float dx = x - cx, dy = y - cy;
            return Clamp(g, anchor, (float)System.Math.Sqrt(dx * dx + dy * dy));
        }
    }
}
