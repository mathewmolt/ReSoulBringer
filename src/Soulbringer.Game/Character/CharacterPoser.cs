// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // Places every body part of a character for one motion-capture frame: limb i of the skeleton gives
    // part i its two end points and twist reference; parts are returned far to near (painter's order).
    // Proportions (proportions.dat) are not applied yet (see the spec's open questions).
    public static class CharacterPoser
    {
        public static List<PartQuad> Pose(CharacterAsset asset, LimbSkeleton skeleton, MotionClip clip, int frame,
                                          Vec3 camera, Vec3 viewDir, int[] previousViews)
        {
            Vec3[] points = new Vec3[clip.PointCount];
            float[] p = new float[3];
            for (int i = 0; i < clip.PointCount; i++)
            {
                clip.GetPoint(frame, i, p);
                points[i] = new Vec3(p[0], p[1], p[2]);
            }
            return Pose(asset, skeleton, points, camera, viewDir, previousViews);
        }

        // Same for already posed points (any y-up space shared with `camera`, e.g. the world in render order
        // x, height, y as HeroAnimator.World gives it).
        public static List<PartQuad> Pose(CharacterAsset asset, LimbSkeleton skeleton, Vec3[] points,
                                          Vec3 camera, Vec3 viewDir, int[] previousViews)
        {
            List<PartQuad> quads = new List<PartQuad>();
            List<float> depth = new List<float>();
            for (int i = 0; i < asset.Parts.Count && i < skeleton.Limbs.Count; i++)
            {
                CharacterAssetPart part = asset.Parts[i];
                if (asset.Wing != null && (string.Equals(part.Name, "wng0", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(part.Name, "wng1", System.StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (!part.HasViews)
                    continue;
                Limb l = skeleton.Limbs[i];
                if (l.EndA >= points.Length || l.EndB >= points.Length)
                    continue;
                Vec3 a = points[l.EndA];
                Vec3 b = points[l.EndB];
                Vec3 up = new Vec3(0, 0, 0);
                bool hasUp = l.UpRef >= 0 && l.UpRef < points.Length;
                if (hasUp)
                    up = points[l.UpRef];
                int prev = previousViews == null ? -1 : previousViews[i];
                PartQuad q = BillboardView.Place(part, a, b, up, hasUp, camera, 0, prev);
                if (q.View < 0)
                    continue;
                if (previousViews != null)
                    previousViews[i] = q.View;
                q.Part = i;
                float dz = VecMath.Dot(VecMath.Sub(q.Centre, camera), viewDir);
                int at = 0;
                while (at < depth.Count && depth[at] >= dz)
                    at++;
                depth.Insert(at, dz);
                quads.Insert(at, q);
            }
            return quads;
        }
    }
}
