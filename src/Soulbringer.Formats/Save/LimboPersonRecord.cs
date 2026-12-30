// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Save
{
    // One person of the LSTART section: a person parked on a level other than the current one (the per-level
    // "limbo" store 0x12b3a50, stride 0x17258). 0x278 bytes: the 0x1d0 GameObj copy, then what
    // level_unload_objects_to_limbo (0x58eec0) takes from its ActualCharacter. Raw bytes kept; accessors read/write
    // in place. Restored by obj_restore_saved_person (0x545d88) when the hero enters that level.
    // docs/formats/savegame.md 3.4.
    public class LimboPersonRecord
    {
        public const int Size = 0x278;
        public const int MaxSlots = 0x20;    // +0x1d0..+0x24f: room for 32 slot_enabled dwords
        public byte[] Raw;

        public LimboPersonRecord(byte[] raw)
        {
            Raw = raw;
        }

        public string Name { get { return SaveBytes.GetString(Raw, 0, 24); } }
        public short Hp { get { return SaveBytes.GetShort(Raw, 0x2c); } set { SaveBytes.SetUShort(Raw, 0x2c, value); } }
        public short HpMax { get { return SaveBytes.GetShort(Raw, 0x2e); } set { SaveBytes.SetUShort(Raw, 0x2e, value); } }
        public short Mana { get { return SaveBytes.GetShort(Raw, 0x30); } set { SaveBytes.SetUShort(Raw, 0x30, value); } }
        public short ManaMax { get { return SaveBytes.GetShort(Raw, 0x32); } set { SaveBytes.SetUShort(Raw, 0x32, value); } }
        public int Flags { get { return SaveBytes.GetInt(Raw, 0xa8); } set { SaveBytes.SetInt(Raw, 0xa8, value); } }
        public int HeldItem { get { return SaveBytes.GetInt(Raw, 0x174); } set { SaveBytes.SetInt(Raw, 0x174, value); } }
        public int Item(int i) { return SaveBytes.GetInt(Raw, 0x100 + i * 4); }
        public int Equip(int i) { return SaveBytes.GetInt(Raw, 0x180 + i * 4); }
        public byte ItemCapacity { get { return Raw[0x164]; } }

        // ActualCharacter +0x38 slot_enabled, one dword per model part (+0x1d0), count = the model's part count (+0x250).
        public int SlotCount { get { return SaveBytes.GetInt(Raw, 0x250); } }
        public int Slot(int i) { return SaveBytes.GetInt(Raw, 0x1d0 + i * 4); }
        // Actor map position (ActualCharacter map_x / map_y, world units) and heading (actor +0x10 as a float, radians).
        public int MapX { get { return SaveBytes.GetInt(Raw, 0x254); } set { SaveBytes.SetInt(Raw, 0x254, value); } }
        public int MapY { get { return SaveBytes.GetInt(Raw, 0x258); } set { SaveBytes.SetInt(Raw, 0x258, value); } }
        public float Heading { get { return SaveBytes.GetFloat(Raw, 0x25c); } set { SaveBytes.SetFloat(Raw, 0x25c, value); } }
        // The level slot (paths.dat order) the record was parked from; equals its LSTART group.
        public int LevelIndex { get { return SaveBytes.GetInt(Raw, 0x260); } }
        // +0x264: always 0 in the samples (padding before the double).
        // g_game_time when parked; obj_restore_saved_person only restores it once g_game_time has passed this.
        public double Time { get { return System.BitConverter.ToDouble(Raw, 0x268); } }
        public int RandSeed { get { return SaveBytes.GetInt(Raw, 0x270); } }
        // ActualCharacter +0x40: set to 1 by obj_on_death_drop_items_and_play_anim (0x455f4c): the person lies dead.
        public int ActorExtra { get { return SaveBytes.GetInt(Raw, 0x274); } set { SaveBytes.SetInt(Raw, 0x274, value); } }

        // Alive in the original's sense (objmgr_person_name_not_alive 0x5f6d64: hp > 0).
        public bool Alive { get { return Hp > 0; } }
    }
}
