// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Text;

namespace Soulbringer.Formats.Save
{
    // The g_obj_table record of a person the save files do not have yet, made from its cinfo archetype as the original
    // makes it when a script first places the person (docs/formats/savegame.md 5.9): obj_create_from_model (0x681670),
    // the archetype's values by obj_spawn_npc_from_info (0x613ff0), the copies combat reads by obj_snapshot_prev_frame
    // (0x689790). It has no items yet: held item, render slots, backpack and equipment are empty.
    public static class PersonRecordBuilder
    {
        public const int BackpackGroup = 1, BackpackRecord = 151;   // the container header's template: every person's
        const int HeldPart = 12, OffHandPart = 13, PersonParts = 14;
        static readonly int[] SkillOrder = { 0, 2, 3, 1, 4 };       // +0x18..+0x20 from the archetype's five skills
        static readonly int[] ElementOrder = { 2, 4, 1, 0, 3 };     // +0x7c..+0x8c from its five elements
        static readonly int[] ArmourAt = { 0x3a, 0x4c, 0x5c, 0x6c };

        // parts: the model's part count. seed: ActualCharacter +0x3c (0..32767). serial: g_obj_serial_counter.
        public static PersonRecord Build(string name, CharacterProfile a, int parts, int seed, int serial)
        {
            byte[] r = new byte[PersonRecord.Size];
            SaveBytes.SetString(r, 0, 24, name);
            for (int i = 0; i < 5; i++)
            {
                SaveBytes.SetUShort(r, 0x18 + i * 2, a.Skills[SkillOrder[i]]);
                SaveBytes.SetUShort(r, 0x22 + i * 2, a.Skills[SkillOrder[i]]);
            }
            SaveBytes.SetUShort(r, 0x2c, a.Numbers[3]);
            SaveBytes.SetUShort(r, 0x2e, a.Numbers[2]);
            SaveBytes.SetUShort(r, 0x30, a.Numbers[5]);
            SaveBytes.SetUShort(r, 0x32, a.Numbers[4]);
            SaveBytes.SetInt(r, 0x34, a.Numbers[0]);
            r[0x38] = (byte)a.Numbers[1];
            r[0x39] = (byte)a.Ints[3];
            for (int k = 0; k < 4; k++)
            {
                SaveBytes.SetUShort(r, ArmourAt[k], a.ArmourLevel[k]);
                SaveBytes.SetUShort(r, ArmourAt[k] + 2, a.ArmourLevel[k]);
                for (int j = 0; j < 3; j++)
                    SaveBytes.SetFloat(r, 0x40 + k * 0x10 + j * 4, a.ArmourResist[k, j]);
            }
            for (int i = 0; i < 5; i++)
            {
                SaveBytes.SetFloat(r, 0x7c + i * 4, a.Elements[ElementOrder[i]]);
                SaveBytes.SetFloat(r, 0x90 + i * 4, a.Elements[ElementOrder[i]]);
            }
            r[0xc4] = BackpackGroup;
            SaveBytes.SetUShort(r, 0xc6, BackpackRecord);
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
                SaveBytes.SetInt(r, 0x100 + i * 4, -1);
            r[0x164] = PersonRecord.BackpackSlots;
            for (int at = 0x174; at <= 0x17c; at += 4)
                SaveBytes.SetInt(r, at, -1);
            for (int i = 0; i < PersonRecord.EquipSlots; i++)
                SaveBytes.SetInt(r, 0x180 + i * 4, -1);
            SaveBytes.SetInt(r, 0x1cc, serial);
            PersonRecord p = new PersonRecord(r);
            p.RandSeed = seed;
            p.SlotEnabled = new byte[parts * 4];
            ShowParts(p, false);
            return p;
        }

        // The item in the person's hand: held item and the slot the renderer draws it from. The backpack holds it too.
        // was: obj_set_held_item, obj_set_first_render_slot
        public static void Hold(PersonRecord p, int entity)
        {
            p.HeldItem = entity;
            SaveBytes.SetInt(p.Raw, 0x178, entity);
            ShowParts(p, false);
        }

        // Which model parts are drawn (ActualCharacter +0x38): all, a human's two hand parts only with an item in their
        // render slot. crumbled: a skeleton that died has none left.
        public static void ShowParts(PersonRecord p, bool crumbled)
        {
            int n = p.SlotEnabled.Length / 4;
            for (int i = 0; i < n; i++)
            {
                bool on = !crumbled;
                if (n == PersonParts && i == HeldPart)
                    on = on && SaveBytes.GetInt(p.Raw, 0x178) >= 0;
                if (n == PersonParts && i == OffHandPart)
                    on = on && SaveBytes.GetInt(p.Raw, 0x17c) >= 0;
                SaveBytes.SetInt(p.SlotEnabled, i * 4, on ? 1 : 0);
            }
        }
    }
}
