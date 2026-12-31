// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Formats.Text
{
    // data/cinfo.dat: whitespace separated tokens, one "START <name> <name id> <title id> <flag> <model> <speech
    // prefix> <portrait> ... END" record per archetype (131 tokens in the shipped file). docs/mechanics/dialogue.md A1.
    public static class CharacterInfoFile
    {
        public static List<CharacterProfile> Read(string text)
        {
            List<CharacterProfile> list = new List<CharacterProfile>();
            string[] tok = text.Split(new char[] { ' ', '\t', '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 7 < tok.Length; i++)
            {
                if (!string.Equals(tok[i], "START", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                CharacterProfile p = new CharacterProfile();
                p.Name = tok[i + 1];
                p.NameId = Field(tok[i + 2]);
                p.TitleId = Field(tok[i + 3]);
                p.Known = Int(tok[i + 4]);
                p.Model = Field(tok[i + 5]);
                p.SpeechPrefix = Field(tok[i + 6]);
                p.Portrait = Field(tok[i + 7]);
                // was: char_profile_load_from_stream (0x644650): 11 ints, 6 numbers, held item, int, string, int,
                // five item pairs, one name, four item pairs.
                int end = System.Array.IndexOf(tok, "END", i + 1);
                for (int n = 0; n < 11 && i + 8 + n < tok.Length; n++)
                    p.Ints[n] = Int(tok[i + 8 + n]);
                for (int n = 0; n < 6 && i + 19 + n < tok.Length; n++)
                    p.Numbers[n] = Int(tok[i + 19 + n]);
                if (i + 28 < tok.Length)
                {
                    p.HeldChance = Int(tok[i + 26]);
                    p.Macro = Field(tok[i + 27]);
                    p.KitPercent = Int(tok[i + 28]);
                }
                // The record ends with 5 skill ints, 2 strings, 5 floats and 4 x (armour level, 3 resists).
                if (end > i + 28 + 28)
                {
                    int a = end - 16;
                    p.Voice = Field(tok[end - 23]);
                    p.DeadReaction = Field(tok[end - 22]);
                    for (int n = 0; n < 5; n++)
                        p.Elements[n] = Float(tok[end - 21 + n]);
                    int abilities = end - 28 - 9 * 6;
                    for (int n = 0; n < 9; n++)
                    {
                        int at = abilities + n * 6;
                        if (at <= i + 28 || Int(tok[at]) < 0)
                            continue;
                        CharacterAbility ability = new CharacterAbility();
                        ability.Id = Int(tok[at]);
                        ability.Kind = tok[at + 1];
                        ability.Near = Int(tok[at + 2]);
                        ability.Far = Int(tok[at + 3]);
                        ability.Delay = Float(tok[at + 4]);
                        ability.Condition = Field(tok[at + 5]);
                        p.Abilities.Add(ability);
                    }
                    for (int n = 0; n < 4; n++)
                    {
                        p.ArmourLevel[n] = Int(tok[a + n * 4]);
                        for (int r = 0; r < 3; r++)
                            p.ArmourResist[n, r] = Float(tok[a + n * 4 + 1 + r]);
                    }
                    for (int n = 0; n < 5; n++)
                        p.Skills[n] = Int(tok[end - 28 + n]);
                }
                int k = i + 25;
                if (k + 23 <= tok.Length)
                {
                    p.HeldItem = Field(tok[k]);
                    k += 4;
                    for (int n = 0; n < 5; n++, k += 2)
                        AddItem(p, tok[k], tok[k + 1], n);
                    p.Worn = Field(tok[k]);
                    k++;
                    for (int n = 0; n < 4; n++, k += 2)
                        AddItem(p, tok[k], tok[k + 1], 5 + n);
                }
                list.Add(p);
            }
            return list;
        }

        static void AddItem(CharacterProfile p, string name, string count, int slot)
        {
            int c;
            if (name == "#" || !int.TryParse(count, out c))
                return;
            CharacterItem it = new CharacterItem();
            it.Name = name;
            it.Count = c;
            it.Slot = slot;
            p.Items.Add(it);
        }

        static int Int(string s)
        {
            int v;
            return int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        static float Float(string s)
        {
            float v;
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        static string Field(string s)
        {
            return s == "#" ? null : s;
        }
    }
}
