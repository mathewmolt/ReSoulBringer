// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Magic
{
    // 0x4073fc: rate .1 for 165 FX units, invoking 0x4f45cc on each emission.
    public class ScrollBanishEmitter
    {
        public Soulbringer.Combat.Fighter Owner, Target;
        public float Remaining = 165, Fraction;
    }
}
