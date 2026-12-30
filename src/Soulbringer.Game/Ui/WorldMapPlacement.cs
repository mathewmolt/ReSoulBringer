// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // Where the hero is on the map art (rebuild addition, docs/mechanics/map.md B2). The original has no player map
    // and no level-to-map transform; the only fixed links between the levels and the map art are the hex stones
    // (AddHexStone x y on the map, the arrival point on its level). So:
    // - a level with a stone: the marker is the stone's centre plus the hero's offset from the stone's arrival
    //   point at 1/512 map texel per world unit (a 32768-unit level spans 64 texels), clamped to 48 texels;
    // - any other level: fixed at the stone of the nearest stone level in the level graph (tele.dat exits and
    //   doors, fewest hops; table below), shown as "near" that place.
    // The level's +x is taken as map east and +y as map south (unverified; the levels do not share one frame).
    public static class WorldMapPlacement
    {
        public const float UnitsPerTexel = 512;
        public const float MaxOffset = 48;

        // Level directory -> the stone it is shown at, from the tele.dat exit/door graph (breadth first, ties by
        // code order). Levels with their own stone (faith, ravcar, obelisk, newhex, Rainbow, newshad, talen, efens,
        // well, dhex2, mires2, wsoul1, hadesrim, mine, tortoise) are not listed.
        static readonly Dictionary<string, string> Near = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "eriv", "FAITH" }, { "faith1", "FAITH" }, { "southsq", "FAITH" }, { "market", "FAITH" },
            { "market1", "FAITH" }, { "nforest", "FAITH" }, { "emoors", "FAITH" }, { "diamond", "FAITH" },
            { "msewer", "FAITH" }, { "constep", "FAITH" },
            { "misc1", "RAVENSCAR" }, { "jake", "RAVENSCAR" }, { "rockpass", "RAVENSCAR" }, { "ravint1", "RAVENSCAR" },
            { "stemptop", "RAVENSCAR" }, { "stemple", "RAVENSCAR" }, { "barrowex", "RAVENSCAR" },
            { "barrowin", "RAVENSCAR" }, { "voc1", "RAVENSCAR" }, { "tert1", "RAVENSCAR" }, { "revcamp", "RAVENSCAR" },
            { "altomb4", "RAINBOW" },
            { "ash", "SHADOW" }, { "blands", "SHADOW" }, { "blood", "SHADOW" }, { "guild", "SHADOW" },
            { "manorext", "SHADOW" }, { "manorint", "SHADOW" }, { "moon", "SHADOW" }, { "shadow", "SHADOW" },
            { "shadow1", "SHADOW" }, { "shadpass", "SHADOW" }, { "shdock", "SHADOW" },
            { "monex", "FENS" },
            { "Dune", "JAARD" }, { "thard", "JAARD" }, { "tpalace", "JAARD" },
            { "dhex1", "DHEX" }, { "emerald", "DHEX" }, { "wsoul", "DHEX" },
            { "gthor", "MIRES2" }, { "lilith", "MIRES2" },
        };

        public struct Spot
        {
            public bool Found;
            public bool Earth;
            public float X, Y;        // map texels
            public float Angle;       // UiDrawCmd.Angle of the marker (needle up = map north)
            public HexStone Stone;    // the stone it is placed at
            public bool AtOwnStone;   // false: "near" a neighbour's stone
        }

        // stonePoint: the hero level's own stone arrival point (world x, y), when it has one and it was found.
        public static Spot Locate(HexStoneList stones, string levelDir, float heroX, float heroY, float heading,
            bool hasStonePoint, float stonePointX, float stonePointY)
        {
            Spot s = new Spot();
            if (stones == null || levelDir == null)
                return s;
            HexStone own = stones.OnLevel(levelDir);
            HexStone at = own;
            string name;
            if (at == null && Near.TryGetValue(levelDir, out name))
                at = stones.Find(name);
            if (at == null)
                return s;
            s.Found = true;
            s.Stone = at;
            s.AtOwnStone = own != null;
            s.Earth = at.Kind == HexStone.Earth;
            s.X = at.X + MapScreen.MarkerSize * 0.5f;
            s.Y = at.Y + MapScreen.MarkerSize * 0.5f;
            if (own != null && hasStonePoint)
            {
                s.X += Math.Max(-MaxOffset, Math.Min(MaxOffset, (heroX - stonePointX) / UnitsPerTexel));
                s.Y += Math.Max(-MaxOffset, Math.Min(MaxOffset, (heroY - stonePointY) / UnitsPerTexel));
            }
            // heading = atan2(dx, dy) faces world (sin h, cos h); the needle points up (map -y): rotate by pi - h.
            s.Angle = (float)(Math.PI - heading);
            return s;
        }
    }
}
