// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.Progress;

namespace Soulbringer.Magic
{
    public static class SpellModifiers
    {
        public static bool Supported(int id)
        {
            return id == 0x11f || id == 0x105 || id == 0x10a || id == 0x11c || id == 0x10e ||
                id == 0x112 || id == 0x106 || id == 0x136 || id == 0x139;
        }

        static string Tag(int id)
        {
            switch (id)
            {
                case 0x11f: return "auto2";
                case 0x105: return "auto1";
                case 0x10a: return "auto3";
                case 0x11c: return "auto5";
                case 0x10e: return "auto6";
                case 0x112: return "auto0";
                case 0x106: return "weaken";
                case 0x136: return "slow";    // 0x408010 -> 0x3676914 "slow"
                default: return "fflaw";
            }
        }

        public static void Apply(List<StatModifier> modifiers, string name, int id)
        {
            string tag = Tag(id);
            float duration = id == 0x112 ? 1485 : id == 0x106 || id == 0x136 || id == 0x139 ? 1000 : 1980;
            foreach (StatModifier modifier in modifiers)
            {
                if (string.Equals(SaveBytes.GetString(modifier.Raw, 0x38, 16), tag, StringComparison.OrdinalIgnoreCase))
                {
                    BitConverter.TryWriteBytes(new Span<byte>(modifier.Raw, 0x48, 4), duration);
                    return;
                }
            }
            if (modifiers.Count >= 32)
                return;
            byte[] raw = new byte[StatModifier.Size];
            SaveBytes.SetString(raw, 0, 16, name);
            SaveBytes.SetString(raw, 0x38, 16, tag);
            BitConverter.TryWriteBytes(new Span<byte>(raw, 0x48, 4), duration);
            if (id == 0x11f || id == 0x106)
                SaveBytes.SetUShort(raw, 0x10, (short)(id == 0x11f ? 20 : -20));
            else if (id == 0x10a || id == 0x136)
                SaveBytes.SetUShort(raw, 0x12, (short)(id == 0x10a ? 25 : -20));
            else if (id == 0x105)
                SaveBytes.SetUShort(raw, 0x16, 25);
            else
            {
                short armour = (short)(id == 0x11c ? 25 : id == 0x10e ? 150 : id == 0x112 ? 40 : -30);
                for (int i = 0; i < 4; i++)
                    SaveBytes.SetUShort(raw, 0x1a + i * 2, armour);
            }
            modifiers.Add(new StatModifier(raw));
        }

        // was: obj_stat_modifiers_tick_and_apply (0x46aa80).
        public static void Tick(List<StatModifier> modifiers, float dt)
        {
            for (int i = modifiers.Count - 1; i >= 0; i--)
            {
                byte[] raw = modifiers[i].Raw;
                float left = BitConverter.ToSingle(raw, 0x48);
                if (left == 0 || float.IsNaN(left))
                    continue;
                left -= dt;
                BitConverter.TryWriteBytes(new Span<byte>(raw, 0x48, 4), left);
                if (left <= 0)
                    modifiers.RemoveAt(i);
            }
        }
    }
}
