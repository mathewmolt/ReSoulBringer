// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;

namespace Soulbringer.Magic
{
    // Item specials (actions.dat 400..0x19b, `spell_init_def_record_kind40`): the item does a spell's work through its own
    // Special clip, gated only by "alive and carrying the item" (spell_can_cast), at the record's cost (0 for these).
    // The two blade chains throw their ball instead (Combat.ThrownChain). docs/mechanics/hud-actions.md A3.
    // was: g_spell_defs (0x3669638, 0x20-byte records, handler at +0x18) filled by spell_init_all_defs (0x68f430)
    public static class ItemSpecials
    {
        public const int BlueChain = 410, YellowChain = 411;

        static readonly Dictionary<int, int> Spells = new Dictionary<int, int> {
            { 400, 0x122 },   // firesword     0x40a8f0 -> 0x5bbb3c, Fire Bolt
            { 401, 0x129 },   // firesword     0x40a910 -> 0x407c0c, Flaming Sword
            { 402, 0x11e },   // katana        0x40a930 -> 0x5b00bc, Boulder
            { 403, 0x144 },   // mess4         0x40a950 -> 0x4073fc, Purify
            { 404, 0x13e },   // plaguemace    0x40a970 -> 0x5b62bc, Poison Bolt
            { 405, 0x144 },   // bloodmaster   0x40a990 -> 0x4073fc, Purify
            { 406, 0x133 },   // hexseekstaff  0x40a9b0 -> 0x4096ac, Soul Seeker
            { 407, 0x101 },   // hexseekstaff  0x40a9d0 -> 0x40971c, the seekers of the Passage scroll
            { 408, 0x140 },   // lore_staff    0x40a9f0 -> 0x4074ec, Minor Heal
            { 409, 0x121 },   // lore_staff    0x40aa10 -> 0x5b696c, Fireball
            { BlueChain, BlueChain },       // ebladechain   0x40aa30 -> 0x5a947c
            { YellowChain, YellowChain },   // bladechain    0x40aa50 -> 0x5a92ac
        };

        public static bool Supported(int id)
        {
            return Spells.ContainsKey(id);
        }

        // The spell whose sounds an action makes. A special sounds like its spell; 407 alone borrows 0x13f's.
        // was: the remap tables of snd_play_or_queue_spell_sound (0x41aa38) and 0x41a878
        public static int SoundId(ActionDef action)
        {
            return action.SpecialId == 407 ? 0x13f : action.Id;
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
