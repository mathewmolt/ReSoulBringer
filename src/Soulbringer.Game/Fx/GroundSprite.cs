// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    // Original terrain decal rectangle (0x52c64c / 0x568550 blood, 0x5672b0 glyphs), in map units. The
    // UV record (page, U..U+Width over MinX..MaxX, V..V+Height over MinY..MaxY) is mapped across the box
    // and the box is split at cell edges to follow the terrain (misc_record36_emit_terrain_edge_split_at_cell).
    public class GroundSprite
    {
        public float MinX, MinY, MaxX, MaxY;
        public float GrowTime = 50;
        // Defaults are the blood-impact record (page 91 (129, 193) 30x30, keyed).
        public int Page = 91, U = 129, V = 193, Width = 30, Height = 30;
        public bool Additive;
        // Fixed decals (glyphs) neither grow nor shrink; their owner removes them.
        public bool Fixed;
    }
}
