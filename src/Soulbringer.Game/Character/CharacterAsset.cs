// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Soulbringer.Character
{
    // Imported character: assets/characters/<path>/character.json + atlas.png (docs/formats/characters.md,
    // "Imported form"). Written by `sbtool import characters`; view selection stays engine logic.
    public class CharacterAsset
    {
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public string Source;                  // game-relative directory
        public string Name;
        public int TypeOverride = -1;          // type.dat (mcap ctypes.txt index) or -1
        public float UpperBody = 1, LeftArm = 1, RightArm = 1, ShoulderWidthOffset = 0, Scale = 1;   // proportions.dat
        public int AtlasWidth;
        public int AtlasHeight;
        public string Atlas = "atlas.png";
        public List<CharacterAssetPart> Parts = new List<CharacterAssetPart>();
        public CharacterAssetWing Wing;
        public CharacterAssetSkirt Skirt;      // skirt.ty9 (null: none); older imports lack it, re-import to get it
        public List<string> MissingPages = new List<string>();

        static JsonSerializerOptions Options()
        {
            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            o.WriteIndented = false;
            return o;
        }

        public void Save(string path)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options()));
        }

        public static CharacterAsset Load(string path)
        {
            if (!File.Exists(path))
                return null;
            CharacterAsset a = JsonSerializer.Deserialize<CharacterAsset>(File.ReadAllText(path), Options());
            return a.Version == FormatVersion ? a : null;
        }

        public CharacterAssetPart Part(string name)
        {
            foreach (CharacterAssetPart p in Parts)
            {
                if (string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return null;
        }
    }
}
