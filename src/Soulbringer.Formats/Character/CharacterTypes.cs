// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;

namespace Soulbringer.Formats.Character
{
    // was: npc_template_find_value_by_alias, model_record_ctor (0x595410).
    // type.dat overrides cinfo's model type; a missing file does not imply a male character.
    public class CharacterTypes
    {
        string[] names;
        Dictionary<string, int> models = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public CharacterTypes(IFileSystem fs)
        {
            names = TextLines.Split(fs.ReadAllText("mcap/ctypes.txt")).ToArray();
            if (fs.Exists("data/cinfo.dat"))
            {
                foreach (CharacterProfile p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
                {
                    if (p.Model != null && !models.ContainsKey(p.Model))
                        models[p.Model] = p.Ints[0];
                }
            }
        }

        public int Index(string model, int typeOverride)
        {
            if (typeOverride >= 0 && typeOverride < names.Length)
                return typeOverride;
            int type;
            return model != null && models.TryGetValue(model, out type) && type >= 0 && type < names.Length ? type : 0;
        }

        public string Name(string model, int typeOverride)
        {
            return names[Index(model, typeOverride)];
        }
    }
}
