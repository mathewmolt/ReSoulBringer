// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Character
{
    // was: gfx_draw_actor_flapping_wings (0x40eaf0), gfx_draw_actor_bone_waving_chain (0x54d1f4).
    // Phase is the original 0..511 counter. The actor's torso (limb 11) supplies the local frame.
    public static class WingMesh
    {
        static Vec3 Transform(Vec3 p, Vec3 x, Vec3 y, Vec3 z)
        {
            return VecMath.Add(VecMath.Add(VecMath.Scale(x, p.X), VecMath.Scale(y, p.Y)), VecMath.Scale(z, p.Z));
        }

        public static List<SkirtQuad> Quads(CharacterAsset asset, LimbSkeleton skeleton, Vec3[] points,
                                            Vec3 camera, uint phase, int state = 0)
        {
            List<SkirtQuad> result = new List<SkirtQuad>();
            if (asset.Wing == null || skeleton.Limbs.Count <= 11)
                return result;
            Limb torso = skeleton.Limbs[11];
            if (torso.UpRef < 0 || Math.Max(torso.EndA, Math.Max(torso.EndB, torso.UpRef)) >= points.Length)
                return result;
            WingDat s = asset.Wing.Shape;
            uint p = phase & 511;
            uint a = p & 31;
            // Preserve the original unsigned subtraction on the descending half of the ramp.
            double w = Math.Sin((a > 16 ? unchecked(16u - a) : a) * 0.125) * 0.031412598;
            double angleA = 2.35594485 - w;
            double angleB = 0.78531495 - w;
            double t = p > 128 ? 0 : (p > 64 ? 128 - p : p) * 0.015625;
            float fanPhase = (float)Math.Sin(t);
            double q = 0.62825196 * fanPhase + 0.78531495;
            Vec3 oa = new Vec3((float)Math.Cos(angleA), (float)(Math.Cos(q) * Math.Sin(angleA)),
                               (float)(Math.Sin(q) * Math.Sin(angleA)));
            oa = VecMath.Scale(oa, s.SectionLengths[0]);
            double g = angleA - 1.5706299;
            Vec3 ob = new Vec3((float)Math.Cos(g), (float)(Math.Cos(q) * Math.Sin(g)), (float)(Math.Sin(q) * Math.Sin(g)));
            Vec3 cross = VecMath.WithLength(VecMath.Cross(oa, ob), 1);
            ob = VecMath.Add(VecMath.Scale(ob, (float)Math.Cos(angleB)), VecMath.Scale(cross, (float)Math.Sin(angleB)));
            if (state == 2)
            {
                double hold = Math.Sin(Math.Min(phase, 64) * 0.015625);
                double u = 1.88475588 * hold + 0.78531495;
                double v = 0.94237794 * hold + 0.78531495;
                oa = new Vec3((float)Math.Cos(2.355944871902466),
                    (float)(Math.Cos(u) * Math.Sin(2.355944871902466)),
                    (float)(Math.Sin(u) * Math.Sin(2.355944871902466)));
                oa = VecMath.Scale(oa, s.SectionLengths[0]);
                ob = new Vec3((float)Math.Cos(0.7853149719024659),
                    (float)(Math.Cos(u) * Math.Sin(0.7853149719024659)),
                    (float)(Math.Sin(u) * Math.Sin(0.7853149719024659)));
                cross = VecMath.WithLength(VecMath.Cross(oa, ob), 1);
                ob = VecMath.Add(VecMath.Scale(ob, (float)Math.Cos(v)), VecMath.Scale(cross, (float)Math.Sin(v)));
                fanPhase = 0;
            }
            Vec3 origin = points[torso.EndA];
            Vec3 x = VecMath.Sub(points[torso.EndB], origin);
            Vec3 y = VecMath.Sub(origin, points[torso.UpRef]);
            x = VecMath.RemoveComponent(x, y);
            float length = VecMath.Length(x);
            y = VecMath.WithLength(y, length);
            for (int side = -1; side <= 1; side += 2)
            {
                Vec3 z = VecMath.WithLength(VecMath.Cross(x, y), side * length);
                Vec3 root = VecMath.Add(origin, Transform(new Vec3(s.Base[0], s.Base[1], s.Base[2]), x, y, z));
                Vec3 av = Transform(oa, x, y, z);
                Vec3 bv = Transform(ob, x, y, z);
                Vec3 hinge = VecMath.Add(root, av);
                Vec3 up = VecMath.Add(root, bv);
                AddBone(result, asset.Part("wng0"), hinge, root, up, camera);
                av = VecMath.WithLength(av, length);
                bv = VecMath.WithLength(bv, length);
                Vec3 prev = root;
                double angle = 0;
                for (int i = 0; i < s.Sections; i++)
                {
                    angle += Math.Min(1, 0.4 / s.Sections * (s.Sections - i) + fanPhase) * s.FanAngleRange + s.MinFanAngle;
                    Vec3 tip = VecMath.Add(VecMath.Sub(hinge, VecMath.Scale(av, (float)Math.Cos(angle) * s.SectionLengths[i + 1])),
                                           VecMath.Scale(bv, (float)Math.Sin(angle) * s.SectionLengths[i + 1]));
                    AddBone(result, asset.Part("wng1"), hinge, tip, up, camera);
                    // The first two corners coincide: the original maps the whole quad onto a fan triangle.
                    SkirtQuad membrane = new SkirtQuad();
                    membrane.Corners = new Vec3[] { hinge, hinge, tip, prev };
                    membrane.Uv = asset.Wing.AtlasUv;
                    membrane.Centre = VecMath.Scale(VecMath.Add(VecMath.Add(hinge, hinge), VecMath.Add(tip, prev)), 0.25f);
                    result.Add(membrane);
                    prev = tip;
                }
            }
            return result;
        }

        static void AddBone(List<SkirtQuad> result, CharacterAssetPart part, Vec3 a, Vec3 b, Vec3 up, Vec3 camera)
        {
            if (part == null || !part.HasViews) return;
            PartQuad posed = BillboardView.Place(part, a, b, up, true, camera, 0, -1);
            if (posed.View < 0) return;
            SkirtQuad bone = new SkirtQuad();
            bone.Corners = posed.Corners;
            bone.Centre = posed.Centre;
            bone.Uv = part.Views[posed.View].AtlasUv;
            result.Add(bone);
        }
    }
}
