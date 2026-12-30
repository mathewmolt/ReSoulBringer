// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // Billboard view selection and placement of a body part between two skeleton points
    // (docs/formats/characters.md, "Drawing a part"). Float math, not bit-exact with the x87 original.
    public static class BillboardView
    {
        // Constants of the original (.rdata): pi and 2 pi as stored, the pole limits and the hysteresis.
        const float Pi = 3.1412598f;            // 0x3676df0 / 0x3676ea8
        const float TwoPi = 6.2825196f;         // 0x3676eb8
        const float PoleLow = 0.1f;             // 0x3676ef0 / 0x368c238
        const float PoleHigh = 3.0412598f;      // 0x3676ec0 / 0x368c240
        const float Hysteresis = 0.7f;          // 0x368c220: the previous view's distance is scaled by this

        // Unit direction of (rotation, elevation), as stored per view (TyRender +0xc).
        public static Vec3 Direction(float rotation, float elevation)
        {
            float se = (float)Math.Sin(elevation);
            return new Vec3((float)Math.Sin(rotation) * se, (float)Math.Cos(rotation) * se, (float)Math.Cos(elevation));
        }

        // Nearest view by direction (squared distance between unit vectors); `previous` (or -1) wins
        // unless another is clearly nearer. Equivalent to the original's bracket search over its
        // elevation groups (each group sorted by rotation) for the shipped data.
        // was: gfx_ty_renders_select_nearest_view (0x54fff4)
        public static int SelectNearest(List<CharacterAssetView> views, float rotation, float elevation, int previous)
        {
            Vec3 t = Direction(rotation, elevation);
            int best = previous >= 0 && previous < views.Count ? previous : 0;
            float bestD = Dist2(views[best], t);
            if (best == previous)
                bestD *= Hysteresis;
            for (int i = 0; i < views.Count; i++)
            {
                float d = Dist2(views[i], t);
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            return best;
        }

        static float Dist2(CharacterAssetView v, Vec3 t)
        {
            Vec3 d = VecMath.Sub(Direction(v.Rotation, v.Elevation), t);
            return VecMath.Dot(d, d);
        }

        // Elevation-only choice: the first (lowest rotation) view of the elevation group nearest to
        // `elevation`. was: gfx_ty_draw_segment_impostor (0x40f2b0), view search part
        public static int SelectByElevation(List<CharacterAssetView> views, float elevation)
        {
            List<float> groups = new List<float>();
            for (int i = 0; i < views.Count; i++)
            {
                if (!groups.Contains(views[i].Elevation))
                    groups.Add(views[i].Elevation);
            }
            groups.Sort();
            float chosen = groups[0];
            if (elevation > groups[0])
            {
                chosen = groups[groups.Count - 1];
                for (int g = 1; g < groups.Count; g++)
                {
                    if (groups[g] >= elevation)
                    {
                        float above = groups[g] - elevation;
                        float below = elevation - groups[g - 1];
                        chosen = below > above ? groups[g] : groups[g - 1];
                        break;
                    }
                }
            }
            int best = -1;
            for (int i = 0; i < views.Count; i++)
            {
                if (views[i].Elevation == chosen && (best < 0 || views[i].Rotation < views[best].Rotation))
                    best = i;
            }
            return best;
        }

        // Places part `part` between skeleton points a (end a) and b (end b), seen from `camera`.
        // upRef: the limb's third point (twist reference), when hasUpRef; oriented parts with one use the
        // full rotation + elevation choice, the rest elevation only. `extraRotation` is the head's
        // look-around angle (0 otherwise); `previous` the view drawn last frame (hysteresis) or -1.
        // was: gfx_ty_draw_segment_impostor_oriented (0x410bb0), gfx_ty_draw_segment_impostor (0x40f2b0),
        //      gfx_draw_actor_model_parts (0x4f9de4)
        public static PartQuad Place(CharacterAssetPart part, Vec3 a, Vec3 b, Vec3 upRef, bool hasUpRef, Vec3 camera,
                                     float extraRotation, int previous)
        {
            PartQuad q = new PartQuad();
            if (!part.HasViews || part.Views.Count == 0)
                return q;
            Vec3 d = VecMath.Sub(a, b);
            Vec3 ctr = VecMath.Add(b, VecMath.Scale(d, part.CentreFraction));
            Vec3 ax = VecMath.Scale(d, part.AxisScale);
            Vec3 v = VecMath.Sub(camera, ctr);
            float axisLen = VecMath.Length(ax);
            q.Centre = ctr;
            if (axisLen == 0)
                return q;
            float elev = Pi - VecMath.Angle(ax, v);

            Vec3 bv, cv;
            if (part.Oriented && hasUpRef)
            {
                Vec3 w = VecMath.RemoveComponent(VecMath.Sub(upRef, a), ax);   // twist reference, across the axis
                Vec3 p = VecMath.RemoveComponent(v, ax);                             // camera, across the axis
                float ang = VecMath.Angle(w, p);
                Vec3 cr = VecMath.Cross(w, ax);
                if (ang > 0 && VecMath.Dot(cr, p) < 0)
                    ang = TwoPi - ang;
                q.View = SelectNearest(part.Views, ang + extraRotation, elev, previous);
                float ve = part.Views[q.View].Elevation;
                if (ve >= PoleLow && ve <= PoleHigh)
                    bv = VecMath.RemoveComponent(ax, v);                    // axis as seen on screen
                else if (ve < PoleLow)
                    bv = VecMath.RemoveComponent(w, v);                     // looking down the axis: twist ref is "up"
                else
                    bv = VecMath.Scale(VecMath.RemoveComponent(w, v), -1);
            }
            else
            {
                q.View = SelectByElevation(part.Views, elev);
                bv = VecMath.RemoveComponent(ax, v);
            }
            cv = VecMath.Cross(bv, v);
            bv = VecMath.WithLength(bv, axisLen);
            cv = VecMath.WithLength(cv, axisLen);
            float[] k = part.Views[q.View].Corner;
            for (int i = 0; i < 4; i++)
                q.Corners[i] = VecMath.Add(ctr, VecMath.Add(VecMath.Scale(bv, k[i * 2 + 1]), VecMath.Scale(cv, k[i * 2])));
            return q;
        }
    }
}
