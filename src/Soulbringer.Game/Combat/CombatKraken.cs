// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public const int KrakenHitDamage = 50;
        public const int KrakenHitSound = 0x2ea;    // 746WAV_FX_KrakHit (wi_blf5.wav)
        public const int KrakenSlamSound = 0x2eb;   // 747WAV_FX_KrakTent (Krak-T1.wav)

        // The kraken's blow (its controller's host +0xc8 call: the body within 130 of the target, or the struck tentacle's
        // tip at frame 110 of state 8): 50 damage after armour kind 1 with fractions 0 / 1 / 0, then the KrakHit sound
        // at the kraken.
        // was: combat_actor_event_state4_damage50_state2_lobbed_projectile (game 0x530dc0), the source's renderer +0x25c
        // (ai 0x1000a600, actor type +0x13c) is 4 -> combat_apply_damage_number_at_target_ground (0x45ac40) with float
        // 0x3689cf0 (0.0), 1.0, 0.0; snd_3d_request_indexed_sound_at_ground (0x2ea) at the source
        public void KrakenHit(Fighter kraken, Fighter target)
        {
            if (target != null && target.Alive())
            {
                int level, afterSpeed;
                float r0, r1, r2;
                ArmourOf(target, 1, out level, out r0, out r1, out r2);
                int loss = CombatMath.RangedLoss(Play.Rand, KrakenHitDamage, target.Speed, level, r0, r1, r2,
                    0.0f, 1.0f, 0.0f, out afterSpeed, BypassArmour);
                if (target.IsHero) WearArmour(1, Math.Abs(afterSpeed) - Math.Abs(loss));
                Damage(target, loss, kraken, NumberPosition(target, 200));
            }
            Sound(kraken, KrakenHitSound);
        }

        // A 3D sound on the ground at (x, y). was: snd_3d_request_indexed_sound_at_ground_stdcall (game 0x5346a0), host +0x1b8
        public void KrakenSoundAt(float x, float y, int index)
        {
            SoundAt(x, y, index);
        }
    }
}
