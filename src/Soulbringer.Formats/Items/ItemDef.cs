// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Items
{
    // Which inventory list tab shows an item (obj.dat kind, record +0x32): inv list mode 0 -> 4, 2 -> 5,
    // 3 -> 3, 4 -> 2, 5 -> 1 (objmgr_ref_matches_current_mode_kind); mode 1 is the spell books.
    public enum ItemKind
    {
        Misc = 0,
        Kind1 = 1,
        Kind2 = 2,
        Kind3 = 3,
        Kind4 = 4,
        Kind5 = 5,
    }

    // One START..END record of data/obj.dat, a CNewObjectManager 0xf8-byte object template.
    // was: objmgr_record_read_from_stream (0x5e3c50). docs/mechanics/inventory.md 1.
    public class ItemDef
    {
        public int Group;              // 0..7: the object-manager group (1 misc, 5 weapons, 6 armour in the shipped file)
        public int Record;             // index within the group (file order)
        public string TextId;          // +0x24: e_obj.uni key of the name ("na0004" -> "Allis Ham's Key")
        public string AltTextId;       // +0x2b: second key, "ude999" ("*") for most items; GetName picks one by a flag
        public int Kind;               // +0x32: inventory tab kind (ItemKind)
        public string Name;            // +0: script / data id ("allis_key")
        public string Image2D;         // +0x4: 2D file name (Get2DFilename)
        public string Model;           // +0x14: 3D model, <Model>.ob (Get3DFilename)
        public int ModelIndex = -1;    // the record of <Model>.ob in data/iobjs.dat (ObjDat.IndexModels); -1: list not read
        public string UnidTextId;      // +0x34
        public string UnidDescId;      // +0x3b
        public uint Flags;             // +0x70: 0x1000 container, 0x2000 / 0x100000 first two numbers, 0x4000<<n selector
        public int MaxCondition;       // +0x44: max durability (item condition +0xe counts down from it)
        public int Weight;             // +0x48 (GetWeight)
        public int Value;              // +0x4c (GetValue, the price)
        public int MaxStack;           // +0x50: > 1 = stackable (IsMultiple)
        public int Byte51;             // +0x51
        public int ContainerSlots;     // +0x52 (ContMaxSlots)
        public int BodySlot;           // +0x53 (GetBodySlotForObject): 4..10 armour body parts
        public int Depth;              // +0x54 (GetDepthValue)
        public int Kind56;             // +0x56: kind tested by the inv_find_item_by_type_N searches
        public int Word58;             // +0x58
        public int Armour;             // +0x5c
        public float[] Resist = new float[3];  // +0x60..+0x68
        public int MaxCharges;         // +0x6c
        public uint[] UseFlags = new uint[4];  // +0x74..+0x80: 20 rows of four 0/1 columns
        public int IntE4;              // +0xe4
        public int IntE8;              // +0xe8
        public short[] ListA;          // +0xa6 (count +0x85)
        public short[] ListB;          // +0xc4 (count +0x86)
        public short[] ListC;          // +0x88 (count +0x84)
        public int IntEC;              // +0xec
        public float FloatF0;          // +0xf0
        public float FloatF4;          // +0xf4

        public const uint FlagContainer = 0x1000;

        public bool IsContainer()
        {
            return (Flags & FlagContainer) != 0;
        }

        public bool IsStackable()
        {
            return MaxStack > 1;
        }
    }
}
