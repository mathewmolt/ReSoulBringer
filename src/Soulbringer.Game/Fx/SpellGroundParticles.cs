// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    // Art of Magma (0x40883c -> init 0x4e6e30) and Gas (0x40519c -> init 0x4e66e0). UV records from
    // gfx_init_sprite_uv_tables (0x683ed0): the 8x40 grid at 0x2b8cafc is record = column + 8 * row,
    // page 'A' + row / 8, u = 32 * column, v = 32 * (row % 8).
    public partial class ParticleSystem
    {
        // Gas spark 0x2b8d75c = grid record 88: page 66 (0, 96); type byte 8 frames at +0x3c = 0.5,
        // killed by fx_desc_age_tick_expired after 16 units; plain billboard gfx_draw_record_billboard_frame;
        // integrated with no acceleration; size +0x44 = 15 + trunc(rand*25/32768).
        public static readonly ParticleDefinition GasSpark = new ParticleDefinition {
            Address = 0x4e66e0, Page = 66, U = 0, V = 96, Frames = 8, FrameRate = 0.5f, Lifetime = 16,
            Size = 0, Moving = true, DeferExpiry = true };

        // Scorch's burn spark (0x597ff0): the 8x40 grid's record 0 = page 65 (0, 0), 16 frames (+0x34 = 0x10) at
        // 0.5, size 40..59, rising with z acceleration 0.4, oriented billboard 0x4f5a90. Nothing kills it (+0x54,
        // +0x58 0x4f6ef0 and +0x5c return 0): it climbs until the pool reset or the map-bounds check (x/y only),
        // as in the original (suspected original bug, kept).
        public static readonly ParticleDefinition BurnSpark = new ParticleDefinition {
            Address = 0x597ff0, Page = 65, U = 0, V = 0, Frames = 16, FrameRate = 0.5f, Loop = true,
            Size = 40, SizeRandom = 20, Moving = true, Gravity = 0.4f, Oriented = true, Lifetime = float.MaxValue };

        // Insects 0x4e1790: record 0x3540488 = page 71 (0, 160) 16x16 (0x684ef0, tag 0x35404a8 = 0x47), type 1
        // (no animation), size 10, plain billboard 0x47c6f0, timer 1980; steering and hits are CombatSystem's.
        public static readonly ParticleDefinition Insect = new ParticleDefinition {
            Address = 0x4e1790, Page = 71, U = 0, V = 160, Width = 16, Height = 16, Frames = 1, FrameRate = 0,
            Size = 10, Moving = true, Lifetime = 1980, DeferExpiry = true };
        // 0x4e4540's falling copy (lit billboard 0x47c6f4, gravity -2, timer 256) and the landed copy (no motion).
        public static readonly ParticleDefinition InsectFall = new ParticleDefinition {
            Address = 0x4e4540, Page = 71, U = 0, V = 160, Width = 16, Height = 16, Frames = 1, FrameRate = 0,
            Size = 10, Moving = true, Gravity = -2, Lifetime = 256 };
        public static readonly ParticleDefinition InsectLanded = new ParticleDefinition {
            Address = 0x471980, Page = 71, U = 0, V = 160, Width = 16, Height = 16, Frames = 1, FrameRate = 0,
            Size = 10, Lifetime = 256 };

        // Lava pool records 0x2b90c3c + k * 0x24 (k = trunc(rand*4/32768)): page 0x5b = 91, (32k, 96) 32x32,
        // drawn by fx_pool10k_draw_frame_edge_split (0x4f57c0) over the entry box with gfx_emit_textured_quad
        // (0x4555a0), the same terrain-split as the blood decals. The frame cursor never advances.
        public GroundSprite MagmaPool(int variant, float x0, float y0, float x1, float y1)
        {
            if (GroundSprites.Count + Particles.Count >= ParticleLimit) return null;
            GroundSprite d = new GroundSprite { MinX = x0, MinY = y0, MaxX = x1, MaxY = y1, Page = 91,
                U = 32 * variant, V = 96, Width = 32, Height = 32, Fixed = true };
            GroundSprites.Add(d);
            return d;
        }
    }
}
