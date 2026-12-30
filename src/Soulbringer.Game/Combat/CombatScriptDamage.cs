// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // The scripts' elemental damage commands (FireDamage, WaterDamage ... and their NA forms).
    // was: script_handler_world_fx_sound_commands (0x5beb90) -> npc_find_by_name_then_act_2 (0x457e58, Fire) /
    // game_obj_find_by_name_act_alt (0x457de8, Earth) / obj_unknown_action_by_name (0x457d78, Water) /
    // obj_find_by_name_then_call (0x457d08, Air) / npc_find_by_name_then_act (0x457c98, Spirit); the NA forms
    // 0x457b88 / 0x457af8 / 0x457a68 / 0x4579d8 / 0x457948 set the bypass flag 0x3557ba4 around the same call.
    // Each ends in an at-object burst wrapper: 0x480ce8 (Fire, obj +0x90), 0x459c48 (Earth, +0x9c), 0x459448
    // (Water, +0xa0), 0x45a438 (Air, +0x98), 0x5b38f8 (Spirit, +0x94).
    public partial class CombatSystem
    {
        public void ScriptElementDamage(Fighter target, int element, int amount, bool bypass)
        {
            if (target == null || !target.Alive())
                return;
            bool oldBypass = BypassArmour;
            BypassArmour = bypass;
            try
            {
                AtObjectBurst(target, element, amount, null);
            }
            finally
            {
                BypassArmour = oldBypass;
            }
        }

        // One at-object burst wrapper (0x480ce8 / 0x459c48 / 0x459448 / 0x45a438 / 0x5b38f8): nothing at hp 0.
        public void AtObjectBurst(Fighter target, int element, int amount, Fighter from)
        {
            if (target == null || !target.Alive())
                return;
            bool oldSuppress = target.SuppressDamageNumbers;
            // 0x459c48 (Earth) is the one wrapper without the GameObj flags & 2 test: its number always shows.
            if (element == SpellRules.Earth)
                target.SuppressDamageNumbers = false;
            try
            {
                AreaBurst(target, element, amount, from);
            }
            finally
            {
                target.SuppressDamageNumbers = oldSuppress;
            }
        }
    }
}
