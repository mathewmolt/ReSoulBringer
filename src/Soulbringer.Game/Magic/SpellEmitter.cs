// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Magic
{
    // Spirit Knives: owner-attached emitter, 99 FX units at 0.1 emissions/unit (0x407ae0).
    public class SpellEmitter
    {
        public Soulbringer.Combat.Fighter Owner;
        public float X, Y, Height, Age, Accumulator;
    }
}
