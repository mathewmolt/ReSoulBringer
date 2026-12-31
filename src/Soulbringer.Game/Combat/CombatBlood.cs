// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // The blood of a hit (docs/mechanics/combat-melee.md A8).
    public partial class CombatSystem
    {
        public const int BloodOff = 0, BloodNormal = 1, BloodGore = 2;
        public const int MaxBloodBursts = 5;
        const double BloodShare = 0.2;       // 0x367b758, 0x367bad0: one burst for each fifth of the full health
        const int LastHumanType = 1, GirlType = 3;   // cinfo +0x20; mcap/<type>/ctype.txt ishumanoid=1

        public int Blood = BloodNormal;      // GameSettings.Blood. was: 0x357dbcc, copied from soul.opt's first dword 0x6b80ec

        // Bursts for a loss of `loss` from a full health of `hpMax`. Only "Normal" halves them; "Off" does not.
        public static int BloodBursts(int loss, int hpMax, int option)
        {
            if (hpMax <= 0)
                return 0;
            int count = (int)Math.Min(1000, Math.Abs((double)loss) / (hpMax * BloodShare));
            if (option == BloodNormal)
                count /= 2;
            return Math.Min(MaxBloodBursts, count);
        }

        // Called once the hp are taken off, for a blow that kills as well. The hero never bleeds. Who falls to pieces when
        // killed (cinfo +0x34, the skeletons) and who is no human body (spiders, the kraken) bleeds only while alive.
        // Not ported: the pieces themselves, and the severed limbs and fountains of "Gore" (the rest of 0x45ff3c).
        // was: the ends of combat_apply_hp_delta_to_obj (0x45e1ac) and, for the last blow, fx_spawn_hit_effects (0x45ff3c)
        // behind gfx_renderer_action_if_handle_valid (0x45fe8c)
        void SpillBlood(Fighter t, int loss, Vec3 at, Blow blow)
        {
            if (blow == null || t.IsHero || t.Profile == null)
                return;
            int body = t.Profile.Ints[0];
            if (t.Hp == 0 && (t.Profile.Ints[5] != 0 || (body > LastHumanType && body != GirlType)))
                return;
            int count = BloodBursts(loss, t.HpMax, Blood);
            for (int i = 0; i < count; i++)
                Particles.Bleed(t.Profile.Ints[3], Blood == BloodOff, at.X, at.Y, at.Z, blow);
        }
    }
}
