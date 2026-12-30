// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;

namespace Soulbringer.Magic
{
    // Item specials (actions.dat 400..0x19b, `spell_init_def_record_kind40`) whose handler is a spell's: the item
    // casts that spell through its own Special clip, gated only by "alive and carrying the item" (spell_can_cast),
    // at the record's cost (0 for these). docs/mechanics/hud-actions.md A3.
    // was: g_spell_defs (0x3669638, 0x20-byte records, handler at +0x18) filled by spell_init_all_defs (0x68f430):
    //   400 firesword "Flame Strike"  -> 0x40a8f0, the same code as Fire Bolt's 0x407530    -> spell 0x122
    //   401 firesword "Flaming Sword" -> 0x40a910 -> 0x407c0c, Flaming Sword's registration  -> spell 0x129
    // (snd_play_or_queue_spell_sound 0x41aa38 remaps the same two ids to those spells' sounds.) The other specials
    // (402..409: katana, mess4, plaguemace, bloodmaster, hexseekstaff, lore_staff) have handlers of their own and
    // are not mapped yet.
    public static class ItemSpecials
    {
        static readonly Dictionary<int, int> Spells = new Dictionary<int, int> {
            { 400, 0x122 },
            { 401, 0x129 },
        };

        public static bool Supported(int id)
        {
            return Spells.ContainsKey(id);
        }

        // The spell action the special casts: its own clip, event frame, target mode, flags and cost, the spell's id
        // for the handler, no school (no attunement or mana gate). Null when `special` is not a mapped special.
        public static ActionDef AsSpell(ActionDef special)
        {
            int spell;
            if (special == null || !Spells.TryGetValue(special.Id, out spell))
                return null;
            return new ActionDef {
                Id = spell, Item = special.Item, LabelKey = special.LabelKey, DescKey = special.DescKey,
                Cost = special.Cost, Flags = special.Flags, WeaponClass = special.WeaponClass, Word16 = special.Word16,
                Anim = special.Anim, Word1C = special.Word1C, TargetMode = special.TargetMode, Word20 = special.Word20,
                Group28 = null, SpecialId = special.Id,
            };
        }
    }
}
