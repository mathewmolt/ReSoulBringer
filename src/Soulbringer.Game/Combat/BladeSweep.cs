// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // One sweep of a segment of the attacker (the weapon, the arm, or tip to shoulder) from its last pose to this one,
    // and what it touched first (BodyContact.Touches). Points are (x, height, y), as HeroAnimator.World.
    // was: the result block of ai_obj_test_path_blocked (ai 0x10035ac0) and its two triangles at 0x100a8d70 / 0x100a8e50
    public class BladeSweep
    {
        public Vec3 A, B;            // the segment in this pose
        public Vec3 LastA, LastB;    // ... and in the last one
        public int Part = BodyContact.None;   // the touched part of the body
        public Vec3 Point;           // where
    }
}
