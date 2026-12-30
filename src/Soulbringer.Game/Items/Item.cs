// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;

namespace Soulbringer.Items
{
    // One item instance: the rebuild's view of an original MapEntity (0xc0 bytes, docs/mechanics/inventory.md 2).
    // SaveIndex links it back to the entity record of the save it came from (-1 = created in the rebuild), so a
    // save written over that file keeps every unknown byte of the record.
    public class Item
    {
        public ItemDef Def;
        public int Quantity = 1;        // +0x4a stack count
        public int Condition;           // +0xe durability left (starts at Def.MaxCondition)
        public int Charges;             // +0xc
        public string Label = "";       // +0x18: the AwardOb / placement label ("key-to-allis-hut")
        public string Level = "new";    // +0x38: level of a placed item; "new" for created ones
        public int Flags = 3;           // +0x49: bit0 in a container, bit1 identified
        public int Model = -1;          // +0x8: record in iobjs.dat as read from a save (OriginalSave.ModelOf); -1 = none yet
        // +0x0 / +0x2 / +0x4: map position (x east, height up, y south). Set for items lying on a level
        // (WorldState.MapItems); carried items keep the position they were picked up at, as in the original.
        public int X, Height, Y;
        public List<Item> Contents;     // containers: their slots (null otherwise)
        public int SaveIndex = -1;

        public const int FlagInContainer = 1;
        public const int FlagIdentified = 2;
        public const uint TemplateStartsIdentified = 0x2000;     // obj.dat first flag: new items are identified
        public const uint TemplateAlwaysIdentified = 0x100000;   // obj.dat second flag: shown identified regardless

        // was: the identified tests of objmgr_get_name / ui_item_read_text_box_setup (0x667160)
        public static bool IsIdentified(Item it)
        {
            return (it.Flags & FlagIdentified) != 0 || (it.Def.Flags & TemplateAlwaysIdentified) != 0;
        }

        // was: inv_item_ref_init_by_object_name (0x41c63c) / map entity creation: condition 100% of the template.
        public static Item Create(ItemDef def, string label, int count)
        {
            Item it = new Item();
            it.Def = def;
            it.Label = label == null ? "" : label;
            it.Quantity = count < 1 ? 1 : count;
            it.Condition = def.MaxCondition;
            it.Charges = def.MaxCharges;
            // map_entity_create_from_template (0x53b5dc): flags 1, plus identified only for templates with the
            // first obj.dat flag (0x2000: plain armour, keys, food, ordinary weapons); magic armour and weapons,
            // potions, herbs, wands start unidentified.
            it.Flags = 1 | ((def.Flags & TemplateStartsIdentified) != 0 ? FlagIdentified : 0);
            if (def.IsContainer())
                it.Contents = new List<Item>();
            return it;
        }

        // was: inv_items_stackable_same_type: same template and the template stacks.
        public bool StacksWith(Item other)
        {
            return other != null && other != this && other.Def == Def && Def.IsStackable();
        }
    }
}
