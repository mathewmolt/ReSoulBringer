// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Character;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Where a held item's model goes on the skeleton: the original's frame on the sword limb (tip = point 29,
    // base = point 30 (model origin, not the hand), up = point 31). The frame is orthonormal (the limb length is divided out), so a
    // model vertex (x, y, z) in its loaded units (item models at 1/100 of the file, PlaySession.ItemModelScale)
    // lands at Origin + x * X + y * Y + z * Z. Points are in render order (x, height, y).
    // was: gfx_draw_actor_held_item_model (0x41c91c)
    public struct HeldItemFrame
    {
        public Vec3 Origin, X, Y, Z;

        public const float PullBack = 20.0f;   // 0x36778a4: non-weapons hang this far behind the base point

        // group / kind56 / charges: obj.dat group of the template (5 = weapons), its +0x56 kind, the item's charges.
        public static bool Build(Vec3 tip, Vec3 baseP, Vec3 upRef, int group, int kind56, int charges, out HeldItemFrame f)
        {
            f = new HeldItemFrame();
            Vec3 axis = VecMath.Sub(tip, baseP);
            float len = VecMath.Length(axis);
            if (len < 1e-3f)
                return false;
            axis = VecMath.Scale(axis, 1.0f / len);
            Vec3 up = VecMath.RemoveComponent(VecMath.Sub(upRef, baseP), axis);
            if (VecMath.Length(up) < 1e-4f)
                return false;
            up = VecMath.WithLength(up, 1.0f);
            Vec3 side = VecMath.Cross(axis, up);   // math_vec3_cross (0x46a69c): the usual a x b
            bool weaponLayout = group == 5 || charges != 0;
            f.Origin = weaponLayout ? baseP : VecMath.Sub(baseP, VecMath.Scale(axis, PullBack));
            if (kind56 != 2 && weaponLayout)
            {
                // weapons: model x along the blade (base -> tip), y to the side, z against the up reference
                f.X = axis;
                f.Y = side;
                f.Z = VecMath.Scale(up, -1);
            }
            else
            {
                // other items (and kind 2): model y along the limb, z toward the up reference, x to the side
                f.X = side;
                f.Y = axis;
                f.Z = up;
            }
            return true;
        }
    }
}
