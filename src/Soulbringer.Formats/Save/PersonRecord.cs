// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Save
{
    // One person of the PSTART section: the 0x1d0-byte GameObj (pointers to map entities stored as indices, -1 =
    // none) followed by its ActualCharacter tail (slot_enabled array, rand seed, one dword). The raw bytes are kept;
    // accessors read/write in place. docs/formats/savegame.md 3.3.
    public class PersonRecord
    {
        public const int Size = 0x1d0;
        public const int BackpackSlots = 25;
        public const int EquipSlots = 19;
        public byte[] Raw;
        public byte[] SlotEnabled;     // ActualCharacter +0x38: one dword per model slot (count written before it)
        public int RandSeed;           // ActualCharacter +0x3c
        public int ActorExtra;         // ActualCharacter +0x40

        public PersonRecord(byte[] raw)
        {
            Raw = raw;
        }

        public string Name { get { return SaveBytes.GetString(Raw, 0, 24); } }
        public short Attr(int i) { return SaveBytes.GetShort(Raw, 0x18 + i * 2); }
        public void SetAttr(int i, short v) { SaveBytes.SetUShort(Raw, 0x18 + i * 2, v); }
        // Armour shorts: +0x3a/+0x4c/+0x5c/+0x6c (from the equipment) and their copies +0x3c/+0x4e/+0x5e/+0x6e
        // (with timed modifiers, what combat reads). part 0..3 in that order.
        public short ArmourPart(int part) { return SaveBytes.GetShort(Raw, ArmourOffset[part]); }
        public short ArmourCopy(int part) { return SaveBytes.GetShort(Raw, ArmourOffset[part] + 2); }
        static readonly int[] ArmourOffset = { 0x3a, 0x4c, 0x5c, 0x6c };
        public short Hp { get { return SaveBytes.GetShort(Raw, 0x2c); } set { SaveBytes.SetUShort(Raw, 0x2c, value); } }
        public short HpMax { get { return SaveBytes.GetShort(Raw, 0x2e); } set { SaveBytes.SetUShort(Raw, 0x2e, value); } }
        public short Mana { get { return SaveBytes.GetShort(Raw, 0x30); } set { SaveBytes.SetUShort(Raw, 0x30, value); } }
        public short ManaMax { get { return SaveBytes.GetShort(Raw, 0x32); } set { SaveBytes.SetUShort(Raw, 0x32, value); } }
        public int Experience { get { return SaveBytes.GetInt(Raw, 0x34); } set { SaveBytes.SetInt(Raw, 0x34, value); } }
        public sbyte Level { get { return (sbyte)Raw[0x38]; } set { Raw[0x38] = (byte)value; } }
        public int Gold { get { return SaveBytes.GetInt(Raw, 0xa4); } set { SaveBytes.SetInt(Raw, 0xa4, value); } }
        // +0xa8 flags: bit0 damaged (combat_apply_hp_delta_to_obj), bit1 / bit2 script flags (objmgr_*_flag_2,
        // obj_get_render_handle_by_name skips bit 2); the high bytes are uninitialised in the samples.
        public int Flags { get { return SaveBytes.GetInt(Raw, 0xa8); } set { SaveBytes.SetInt(Raw, 0xa8, value); } }
        // Alive in the original's sense (objmgr_person_name_not_alive 0x5f6d64: hp > 0).
        public bool Alive { get { return Hp > 0; } }
        public byte ItemCapacity { get { return Raw[0x164]; } set { Raw[0x164] = value; } }   // backpack slot count (25)
        public int HeldItem { get { return SaveBytes.GetInt(Raw, 0x174); } set { SaveBytes.SetInt(Raw, 0x174, value); } }
        public int Serial { get { return SaveBytes.GetInt(Raw, 0x1cc); } }

        // Backpack slot i: map entity index or -1.
        public int Item(int i) { return SaveBytes.GetInt(Raw, 0x100 + i * 4); }
        public void SetItem(int i, int index) { SaveBytes.SetInt(Raw, 0x100 + i * 4, index); }
        // Equipment slot i (GameObj +0x180, 19 dwords): map entity index or -1.
        public int Equip(int i) { return SaveBytes.GetInt(Raw, 0x180 + i * 4); }
        public void SetEquip(int i, int index) { SaveBytes.SetInt(Raw, 0x180 + i * 4, index); }

        public bool IsPlayer()
        {
            return Name == "P";
        }
    }
}
