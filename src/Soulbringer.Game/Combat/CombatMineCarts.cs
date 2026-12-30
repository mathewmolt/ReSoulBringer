// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public const int CartHitDamage = 30;
        public const int CartHitArmourKind = 1;   // 0x45ac40 passes the constant 1 to 0x45ce20 for every caller

        // A cart contact: 30 damage after armour kind 1 with fractions 0.1 (float 0x3689f5c) / 0.1 / 0.8, no attacker.
        // was: combat_on_actor_hit_check_tracked_list (0x5344b0) -> combat_apply_damage_number_at_target_ground
        // (0x45ac40) -> combat_calc_damage_after_armor (0x45ce20, armour kind 1: the chest's level and wear)
        public void CartHit(Fighter target)
        {
            if (!target.Alive()) return;
            int level, afterSpeed;
            float r0, r1, r2;
            ArmourOf(target, CartHitArmourKind, out level, out r0, out r1, out r2);
            int loss = CombatMath.RangedLoss(Play.Rand, CartHitDamage, target.Speed, level, r0, r1, r2,
                0.1f, 0.1f, 0.8f, out afterSpeed, BypassArmour);
            if (target.IsHero) WearArmour(CartHitArmourKind, Math.Abs(afterSpeed)-Math.Abs(loss));
            // 0x5344b0 sets the XP-credit flag unconditionally for a tracked cart contact.
            Damage(target, loss, null, NumberPosition(target, 200), true);
        }
    }
}
