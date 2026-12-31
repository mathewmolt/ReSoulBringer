// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Combat
{
    // How a blade or a missile was moving when it struck: map x, map y, height. Damage without one (area blasts, falls,
    // poison, scripts) draws no blood. Only its direction shows: the drops' speed is cut to 32 units a tick.
    // was: the vector after the position in combat_apply_damage_to_obj (0x41b4e0) and the elemental wrappers
    public class Blow
    {
        public float X, Y, Height;

        public Blow(float x, float y, float height)
        {
            X = x;
            Y = y;
            Height = height;
        }
    }
}
