// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Items;

namespace Soulbringer.Progress
{
    // A timed stat modifier (MISCSTART: n x 0x4c records, the list 0x35559a4): added to the named person's
    // effective attributes and armour every recompute. Raw bytes kept; offsets as obj_recompute_stats_with_modifiers
    // (0x46ab60) reads them. docs/mechanics/stats.md 3.
    public class StatModifier
    {
        public const int Size = 0x4c;
        public byte[] Raw;

        public StatModifier(byte[] raw)
        {
            Raw = raw;
        }

        public string Name { get { return Soulbringer.Formats.Save.SaveBytes.GetString(Raw, 0, 0x10); } }
        // +0x10.. : strength, speed, health, combat, magic (effective attrs 5, 6, 7, 8, 9)
        public short Attr(int i) { return Soulbringer.Formats.Save.SaveBytes.GetShort(Raw, AttrOffset[i]); }
        // +0x1a.. : armour shorts +0x3c, +0x4e, +0x5e, +0x6e
        public short Armour(int part) { return Soulbringer.Formats.Save.SaveBytes.GetShort(Raw, 0x1a + part * 2); }

        static readonly int[] AttrOffset = { 0x10, 0x12, 0x14, 0x16, 0x18 };
    }

    // The hero's attributes, as the original keeps them in the GameObj (docs/mechanics/stats.md):
    //   base attr 0..4 at +0x18..+0x20: strength, speed, health, combat, magic (spent on the character screen);
    //   effective attr 5..9 at +0x22..+0x2a: rebuilt every frame = base + equipment bonuses + timed modifiers,
    //   clamped at 0. was: obj_snapshot_prev_frame (0x689790), inv_player_recalc_equipment_armour (0x46b1e0),
    //   obj_recompute_stats_with_modifiers (0x46ab60)
    // Every derived number (carry limit, armour rating, damage ratings) reads the effective values from here.
    public class HeroStats
    {
        public const int Strength = 0, Speed = 1, Health = 2, Combat = 3, Magic = 4, Count = 5;
        // The save attribute index of base attribute i is i, of its effective value 5 + i.
        public readonly short[] Base = { 9, 9, 9, 9, 9 };
        // The player's timed modifiers (records named "P"; order kept).
        public List<StatModifier> Modifiers = new List<StatModifier>();
        // The effective values computed when loaded from a save (null: not from a save); OriginalSave rewrites the
        // save's effective attributes only when they differ.
        public short[] SavedEffective;

        public HeroStats Clone()
        {
            HeroStats s = new HeroStats();
            System.Array.Copy(Base, s.Base, Count);
            s.Modifiers = new List<StatModifier>(Modifiers);
            return s;
        }

        // Effective attribute i (0..4) with the given equipment: the snapshot copy of base, the equipment's attr
        // bonuses (short adds), each modifier's add (short), then the clamp at 0. All arithmetic in 16 bits, as the
        // original stores after every add.
        public short Effective(int i, Armour equip)
        {
            short v = Base[i];
            if (equip != null)
                v = (short)(v + equip.AttrBonus[5 + i]);
            foreach (StatModifier m in Modifiers)
                v = (short)(v + m.Attr(i));
            return v < 0 ? (short)0 : v;
        }

        public short Effective(int i, Inventory inv)
        {
            return Effective(i, inv != null ? Armour.Compute(inv) : null);
        }

        // The four armour shorts as combat and the rating read them (+0x3c, +0x4e, +0x5e, +0x6e): the equipment's
        // +0x3a/+0x4c/+0x5c/+0x6c copied, modifiers added, clamped at 0. Part order as Armour.Part.
        public short ArmourPart(int part, Armour equip)
        {
            short v = equip.Part[part];
            foreach (StatModifier m in Modifiers)
                v = (short)(v + m.Armour(part));
            return v < 0 ? (short)0 : v;
        }

        // The carry limit: (s*s + s + 110) / 2 + 100 of effective strength (+0x22), int arithmetic.
        // was: misc_stat_triangular_bonus (0x46a760)
        public static int CarryLimitOf(int strength)
        {
            return (strength * strength + strength + 110) / 2 + 100;
        }

        public int CarryLimit(Inventory inv)
        {
            return CarryLimitOf(Effective(Strength, inv));
        }

        // The armour number (inventory shield disc, character screen): rating(effective speed) * 5 + the four armour
        // shorts, +0x4e (the torso) twice. was: game_obj_calc_derived_stat (0x46a6d4)
        public int ArmourRating(Inventory inv)
        {
            Armour a = Armour.Compute(inv);
            return Armour.StatRating(Effective(Speed, a)) * 5 + ArmourPart(2, a) + ArmourPart(3, a) + ArmourPart(0, a) + ArmourPart(1, a) * 2;
        }

        // Ratings that combat uses: strength -> the random extra damage of a hit (combat_apply_move_table_damage
        // 0x415a0c: dmg + trunc(rand() * rating / 32768)); speed -> the random share a defender takes off
        // (combat_calc_damage_after_armor 0x45ce20). was: game_obj_get_extrapolated_strength (0x41ad94),
        // game_obj_get_extrapolated_stat (0x466154)
        public int StrengthRating(Inventory inv)
        {
            return Armour.StatRating(Effective(Strength, inv));
        }

        public int SpeedRating(Inventory inv)
        {
            return Armour.StatRating(Effective(Speed, inv));
        }

        // hp / mana gained when health / magic reaches value v (lost when it leaves v): float table 0x6b8148[v]
        // = 0 for v < 9, v + 1 for 9..69 (index 69 = 70.0), truncated to int. Values >= 69 bypass the table in the
        // caller (70 per point). was: char_player_adjust_attribute (0x62ef78)
        public static int LevelGain(int v)
        {
            if (v < 9)
                return 0;
            return v >= 69 ? 70 : v + 1;
        }
    }
}
