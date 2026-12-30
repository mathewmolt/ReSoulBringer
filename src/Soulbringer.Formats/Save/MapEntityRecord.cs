// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Save
{
    // One 0xc0-byte MapEntity of the save's ISTART table (g_map_entity_table 0x359f52c): every item in the game,
    // placed in the world, carried, inside a container or on a shop shelf. Pointers are stored as table indices
    // (-1 = none). The raw bytes are kept; the accessors read/write in place. docs/formats/savegame.md 3.2.
    public class MapEntityRecord
    {
        public const int Size = 0xc0;
        public const int MaxChildren = 25;
        public const byte FreeGroup = 0xff;
        public byte[] Raw;

        public MapEntityRecord(byte[] raw)
        {
            Raw = raw;
        }

        public static MapEntityRecord NewFree()
        {
            MapEntityRecord r = new MapEntityRecord(new byte[Size]);
            r.Raw[0x10] = FreeGroup;
            for (int i = 0; i < MaxChildren; i++)
                SaveBytes.SetInt(r.Raw, 0x4c + i * 4, -1);
            SaveBytes.SetInt(r.Raw, 0x14, -1);
            return r;
        }

        public ushort X { get { return SaveBytes.GetUShort(Raw, 0x0); } set { SaveBytes.SetUShort(Raw, 0x0, value); } }
        public ushort Height { get { return SaveBytes.GetUShort(Raw, 0x2); } set { SaveBytes.SetUShort(Raw, 0x2, value); } }
        public ushort Y { get { return SaveBytes.GetUShort(Raw, 0x4); } set { SaveBytes.SetUShort(Raw, 0x4, value); } }
        public int Model { get { return SaveBytes.GetInt(Raw, 0x8); } set { SaveBytes.SetInt(Raw, 0x8, value); } }       // model table index (0x2c records), -1 none
        public ushort Charges { get { return SaveBytes.GetUShort(Raw, 0xc); } set { SaveBytes.SetUShort(Raw, 0xc, value); } }
        public ushort Condition { get { return SaveBytes.GetUShort(Raw, 0xe); } set { SaveBytes.SetUShort(Raw, 0xe, value); } }
        public byte Group { get { return Raw[0x10]; } set { Raw[0x10] = value; } }                                            // obj.dat group; 0xff = free record
        public ushort Record { get { return SaveBytes.GetUShort(Raw, 0x12); } set { SaveBytes.SetUShort(Raw, 0x12, value); } } // index within the group
        public int CellNext { get { return SaveBytes.GetInt(Raw, 0x14); } set { SaveBytes.SetInt(Raw, 0x14, value); } }
        public string Label { get { return SaveBytes.GetString(Raw, 0x18, 0x20); } set { SaveBytes.SetString(Raw, 0x18, 0x20, value); } }
        public string Level { get { return SaveBytes.GetString(Raw, 0x38, 0x10); } set { SaveBytes.SetString(Raw, 0x38, 0x10, value); } }
        public byte SlotIndex { get { return Raw[0x48]; } set { Raw[0x48] = value; } }   // position in the owning container
        public byte Flags { get { return Raw[0x49]; } set { Raw[0x49] = value; } }       // bit0 in a container, bit1 identified
        public ushort Quantity { get { return SaveBytes.GetUShort(Raw, 0x4a); } set { SaveBytes.SetUShort(Raw, 0x4a, value); } }
        public byte ChildCount { get { return Raw[0xb0]; } set { Raw[0xb0] = value; } }

        public bool IsFree()
        {
            return Group == FreeGroup;
        }

        public int Child(int i)
        {
            return SaveBytes.GetInt(Raw, 0x4c + i * 4);
        }

        public void SetChild(int i, int index)
        {
            SaveBytes.SetInt(Raw, 0x4c + i * 4, index);
        }
    }
}
