// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.World;

namespace Soulbringer.Items
{
    // Using an item action from the item info screen (docs/mechanics/inventory.md 4c): food, drink, potions and herbs.
    // was: spell_use_by_index (0x4168cc) -> the Special animation -> spell_cast_from_str (0x417fc0) -> the action's
    // handler; spell_consume_current_item_from_actor (0x4817e4), obj_restore_stat_and_spawn_slotted_effect (0x4585a8),
    // npc_add_mana_with_marker (0x458038).
    public static class ItemUse
    {
        // Per action id (handler = the 0x20-stride table at 0x3669638 +0x18, filled by spell_init_all_defs 0x68f430):
        // HP gain, mana gain, units consumed, the handler's sparks (CombatSystem.ItemSparks codes) and its extra effect.
        // docs/mechanics/potions.md has the table with addresses.
        enum Extra { None, Haste, Strength, Cure, Poison10, Poison2, Poison1, DeepPoison, MushA, MushB, MushC, Acid, Trippy, Boom, Shake1, Shake5, Sick }

        struct Effect
        {
            public int Id, Hp, Mana, Consume;
            public string Fx;
            public Extra Extra;
            public Effect(int id, int hp, int mana, int consume, string fx = null, Extra extra = Extra.None)
            {
                Id = id;
                Hp = hp;
                Mana = mana;
                Consume = consume;
                Fx = fx;
                Extra = extra;
            }
        }

        static readonly Effect[] Effects = {
            new Effect(0, 20, 0, 1),                          // apple 0x401050
            new Effect(1, 35, 0, 1),                          // bread 0x401070
            new Effect(2, 50, 0, 1),                          // fish 0x401090
            new Effect(3, 75, 0, 1),                          // chicken 0x4010b0
            new Effect(4, 100, 0, 1),                         // ham 0x4010d0
            new Effect(5, 2, 0, 1, null, Extra.Shake1),       // ale 0x4010f0: camera shake 1
            new Effect(6, 65, 0, 1, "H"),                     // ptn_heal_l 0x401120
            new Effect(7, 125, 0, 1, "HH"),                   // ptn_heal_m 0x401170
            new Effect(8, 225, 0, 1, "HHH"),                  // ptn_heal_g 0x4011f0
            new Effect(9, 2250, 0, 1, "HHHH"),                // ptn_heal_f 0x4012a0
            new Effect(10, 0, 75, 1, "M"),                    // ptn_mana_l 0x401370
            new Effect(11, 0, 150, 1, "MM"),                  // ptn_mana_m 0x4013c0
            new Effect(12, 0, 250, 1, "MMM"),                 // ptn_mana_g 0x401440
            new Effect(13, 0, 2500, 1, "MMMM"),               // ptn_mana_f 0x4014f0
            new Effect(14, 0, 0, 1, "S", Extra.Haste),        // ptn_haste 0x4015c0: auto7 speed +20, 1000
            new Effect(15, 0, 0, 1, "C", Extra.Strength),     // ptn_strength 0x401720: auto8 strength +20, 1000
            new Effect(16, 0, 0, 1, "R", Extra.Cure),         // ptn_curing 0x401880: empties the effect queue
            new Effect(17, 0, -15, 2, "M"),                   // ptn_nomana 0x4019b0: consume, -15 mana, consume
            new Effect(18, 0, 0, 1, "CM", Extra.Poison10),    // ptn_poison 0x401a10: 10 per 5 s
            new Effect(19, 1, 0, 1),                          // ptn_water 0x401b20
            new Effect(20, 0, 0, 1, "HMC"),                   // ptn_trippy 0x401b40: sparks only
            new Effect(21, 0, 0, 1, null, Extra.Shake5),      // ptn_booze 0x401be0: camera shake 5
            new Effect(26, 0, 0, 1, null, Extra.Sick),        // mshrm_sick 0x401cc0: SICKMAN special
            new Effect(27, 0, 20, 1, "M"),                    // mshrm_mana 0x401ce0
            new Effect(28, 0, 0, 1, "CM", Extra.Poison2),     // mshrm_poison 0x401d30: 2 per 10 s, 3960
            new Effect(29, 0, 0, 1),                          // herb_nothing 0x401dd0
            new Effect(30, 20, 0, 1, "H"),                    // herb_heal 0x401de0
            new Effect(31, 0, 0, 1, "R", Extra.Cure),         // herb_cure 0x401e30: as curing
            new Effect(68, 200, 0, 2, "HHH"),                 // herb_bheal 0x403d60: consumes two
            new Effect(69, 15, 15, 1, "HM"),                  // herb_hex 0x403e10
            new Effect(70, 0, 0, 1, "CM", Extra.Poison1),     // herb_poison 0x403ea0: 1 per 10 s, 3960
            new Effect(71, 0, 0, 1),                          // herb_nothing3 0x403f40
            new Effect(72, 0, 0, 1),                          // herb_nothing2 0x403f50
            new Effect(73, 0, 0, 1, null, Extra.MushA),       // herb_str 0x403f60: musha strength +3, 1980
            new Effect(74, 0, 40, 1, "M", Extra.MushB),       // herb_magic 0x404090: mushb magic +2, 1980; +40 mana
            new Effect(75, 0, 0, 1, null, Extra.MushC),       // mshrm_mad 0x4041f0: mushc str/speed/combat +5, 1485
            new Effect(76, 0, 0, 1, null, Extra.Acid),        // mshrm_acid 0x404320: 50 Water-affinity damage
            new Effect(77, 0, 40, 1, "M", Extra.Sick),        // mshrm_bigmana 0x404360: +40 mana, SICKMAN special
            new Effect(78, 0, 0, 1, "CM", Extra.DeepPoison),  // mshrm_dpoison 0x4043c0: 1 per 10 s, 65535
            new Effect(79, 0, 0, 1, null, Extra.Trippy),      // mshrm_trippy 0x404460: 5 damage + daze 10
            new Effect(80, 0, 0, 1, null, Extra.Boom),        // mshrm_boom 0x4044a0: explosion at the user
            new Effect(81, 0, 0, 1),                          // mshrm_nothing 0x404b60
        };

        // The sound spell_cast_from_str plays for an item action (snd_3d_request_event_sound_at_obj 0x41a878): ids
        // <= 0x31 play wavs.dat 0x33 + 2 * id (WAV_DA<id>: eat1/eat2/eat3 for food, glug2 for ale, w-cure* / s-h* /
        // m-h* for potions), after that entry's delay (wavs.dat column 4, 0 for most). -1: none.
        public static int EventSound(int id)
        {
            if (id < 0 || id > 0x31)
                return -1;
            return 0x33 + 2 * id;
        }

        public static bool Supported(ActionDef a)
        {
            return Find(a.Id) >= 0;
        }

        public static bool RestoresHp(ActionDef a)
        {
            int k = Find(a.Id);
            return k >= 0 && Effects[k].Hp != 0;
        }

        static int Find(int id)
        {
            for (int i = 0; i < Effects.Length; i++)
            {
                if (Effects[i].Id == id)
                    return i;
            }
            return -1;
        }

        // Applies the action of a carried item to the hero: HP (capped at the maximum, nothing while dead), mana
        // (clamped to 0..max), then the units consumed from the first carried stack of that template. False when the
        // action is not ported or the hero carries none (spell_can_cast: hp > 0 and the item carried).
        public static bool Use(WorldState w, ActionDef a)
        {
            return Use(w, a, null);
        }

        // With the combat world: also the over-time and combat parts (CombatSystem.Item*). Without one (tests, title)
        // only HP/mana/consume apply.
        public static bool Use(WorldState w, ActionDef a, Soulbringer.Combat.CombatSystem c)
        {
            int k = Find(a.Id);
            if (k < 0 || w.Hp <= 0 || a.Item == null || w.Player.Count(a.Item) <= 0)
                return false;
            Effect e = Effects[k];
            if (e.Hp != 0)
            {
                w.Hp += e.Hp;
                if (w.Hp > w.HpMax)
                    w.Hp = w.HpMax;
            }
            if (e.Mana != 0)
            {
                w.Mana += e.Mana;
                if (w.Mana > w.ManaMax)
                    w.Mana = w.ManaMax;
                if (w.Mana < 0)
                    w.Mana = 0;
            }
            w.Player.Remove(a.Item, e.Consume);
            if (c != null && c.Hero != null)
            {
                Soulbringer.Combat.Fighter hero = c.Hero;
                hero.Hp = w.Hp;
                c.ItemSparks(hero, e.Fx);
                Apply(c, hero, e.Extra);
                w.Hp = hero.Hp;
            }
            return true;
        }
    
        static void Apply(Soulbringer.Combat.CombatSystem c, Soulbringer.Combat.Fighter hero, Extra x)
        {
            switch (x)
            {
                case Extra.Haste:
                    c.ItemModifier(hero, "auto7", new short[] { 0, 20, 0, 0, 0 }, 1000);
                    break;
                case Extra.Strength:
                    c.ItemModifier(hero, "auto8", new short[] { 20, 0, 0, 0, 0 }, 1000);
                    break;
                case Extra.MushA:
                    c.ItemModifier(hero, "musha", new short[] { 3, 0, 0, 0, 0 }, 1980);
                    break;
                case Extra.MushB:
                    c.ItemModifier(hero, "mushb", new short[] { 0, 0, 0, 0, 2 }, 1980);
                    break;
                case Extra.MushC:
                    c.ItemModifier(hero, "mushc", new short[] { 5, 5, 0, 5, 0 }, 1485);
                    break;
                case Extra.Cure:
                    c.CureObjectEffects(hero);
                    break;
                case Extra.Poison10:
                    c.QueueObjectEffect(hero, 10, Soulbringer.Combat.CombatSystem.PotionPoisonTimer(c.Play.Rand.Next()), 1);
                    break;
                case Extra.Poison2:
                    c.QueueObjectEffect(hero, 2, 3960, 2);
                    break;
                case Extra.Poison1:
                    c.QueueObjectEffect(hero, 1, 3960, 2);
                    break;
                case Extra.DeepPoison:
                    c.QueueObjectEffect(hero, 1, 65535, 2);
                    break;
                case Extra.Acid:
                    c.ItemWaterDamage(hero, 50);
                    break;
                case Extra.Trippy:
                    c.ItemWaterDamage(hero, 5);
                    c.ItemDaze(hero, 10);   // 0x47e998, float 0x36765f0
                    break;
                case Extra.Boom:
                    c.ItemExplosion(hero);
                    break;
                case Extra.Shake1:
                    c.ItemCameraShake(1);   // gfx_camera_shake_add_and_maybe_apply_sickman 0x47e084
                    break;
                case Extra.Shake5:
                    c.ItemCameraShake(5);
                    break;
                case Extra.Sick:
                    c.ItemSickman(hero);    // gfx_obj_apply_special_sickman_model 0x4158c4
                    break;
            }
        }
    }
}
