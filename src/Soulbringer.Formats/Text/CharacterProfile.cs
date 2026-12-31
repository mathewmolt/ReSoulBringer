// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Soulbringer.Formats.Text
{
    public class CharacterItem
    {
        public string Name;
        public int Count;
        // The record slot the entry came from: 0..4 = the lists at +0x74..+0x84, 5..8 = the lists at +0x8c..+0x98.
        // "#" slots are left out of Items, so the slot (not the position in Items) says which list is the first.
        public int Slot;
    }

    // One START ... END record of data/cinfo.dat (a character archetype / "profile"). Only the fields the
    // dialogue needs are kept; "#" in the file means none (null here). was: char_profile_manager_init (0x673820)
    public class CharacterProfile
    {
        public string Name;           // archetype name, e.g. "Mcitizen_AllisHam" (script AddCharacter's profile)
        public string NameId;         // cinfo.uni key of the shown name ("na0007")
        public string TitleId;        // cinfo.uni key of the title ("ukn077")
        public int Known;             // +0xc (copied to +0x10): non-zero = the shown name is NameId, else TitleId
        public string Model;          // character model / voice name ("AllisHam"), may be null
        public string SpeechPrefix;   // +0x18: script ids starting with it are this character's lines ("AH")
        public string Portrait;       // +0x1c: data/ports file ("allis.bin")
        public string HeldItem;       // +0x64: obj.dat name of the held weapon (null = none)
        // Starting inventory: the five (name, count) pairs at +0x74 and the four at +0x8c, in file order, "#" pairs
        // left out ("gold" is money: given to the purse). The single entry between them (+0x88) is Worn.
        public List<CharacterItem> Items = new List<CharacterItem>();
        public string Worn;           // +0x88
        // Combat fields (docs/mechanics/combat-melee.md A8). was: char_profile_load_from_stream (0x644650)
        public int[] Ints = new int[11];      // +0x20..+0x48; +0x30 (Ints[4]) = material kind (hit sounds)
        public int[] Numbers = new int[6];    // +0x4c..+0x60: [0] = XP value, [1] = level; Numbers[2] / [3] = max hp / current hp (+0x54/+0x58)
        public int HeldChance;                // +0x68 (knife 30)
        public string Macro;                  // +0x6c: the attack sequence of script/macros.s ("M_WKNIFE")
        public int KitPercent = 100;          // +0x70: condition percent of the first kit list's item (slot 0, +0x74)
        [JsonIgnore] public string Voice;      // +0xb4: its cries, data/wavs/screams/<voice> ("ML"); null = silent
        public string DeadReaction;            // +0xb8: Death's Recollection script message, without i_
        public List<CharacterAbility> Abilities = new List<CharacterAbility>();
        // cinfo order: Fire, Spirit, Air, Earth, Water (+0xbc..+0xcc).
        public float[] Elements = { 0.2f, 0.2f, 0.2f, 0.2f, 0.2f };
        public int[] Skills = { 10, 10, 10, 10, 10 }; // +0xa0..+0xb0 (10 each by default)
        public int[] ArmourLevel = new int[4];          // per hit kind 0..3: armour level L
        // Per hit kind: r0..r2. Not written to speakers.json (System.Text.Json has no two-dimensional arrays, and the
        // dialogue needs none of it): combat reads its profiles from cinfo.dat itself.
        [JsonIgnore] public float[,] ArmourResist = new float[4, 3];
    }
}
