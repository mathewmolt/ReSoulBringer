// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // Glyph art: gfx_init_fixed_sprite_uvs (0x67cf60), page 0x47 = 71, 32x32 rects:
    // kind 0 Haunting 0x1ffdf80 (160,192), 1 Stone 0x1ffdf38 (192,160), 2 Magma 0x1ffdef0 (160,160),
    // 3 Gas 0x1ffdf14 (224,160), 4 Elemental 0x1ffdf5c (128,160). Frame +0x38 stays 0 (+0x58/+0x5c
    // return zero), so a single fixed frame.
    public partial class ParticleSystem
    {
        static readonly int[] GlyphU = { 160, 192, 160, 224, 128 };
        static readonly int[] GlyphV = { 192, 160, 160, 160, 160 };

        // The lob head: billboard 0x52da80 at size +0x44 = 50. Positioned by CombatSystem each tick
        // (Moving false), removed when the lob lands; Loop keeps the age kill off.
        public static readonly ParticleDefinition[] GlyphHead = BuildGlyph(0x5af440, 50);
        // The resting glyph: terrain decal 0x5672b0 of the kind's record over the 188-unit box. It holds a
        // pool slot like any entry, so it counts toward the particle limit.
        public GroundSprite GlyphDecal(int kind, float x0, float y0, float x1, float y1)
        {
            if (GroundSprites.Count + Particles.Count >= ParticleLimit) return null;
            GroundSprite d = new GroundSprite { MinX = x0, MinY = y0, MaxX = x1, MaxY = y1, Page = 71,
                U = GlyphU[kind], V = GlyphV[kind], Width = 32, Height = 32, Additive = true, Fixed = true };
            GroundSprites.Add(d);
            return d;
        }

        static ParticleDefinition[] BuildGlyph(uint address, float size)
        {
            ParticleDefinition[] list = new ParticleDefinition[5];
            for (int k = 0; k < 5; k++)
                list[k] = new ParticleDefinition { Address = address, Page = 71, U = GlyphU[k], V = GlyphV[k],
                    Frames = 1, FrameRate = 0, Size = size, Loop = true };
            return list;
        }

        // Glyph particles are moved by CombatSystem.TickGlyphSpells; nothing to do here.
        void UpdateGlyph(float dt, IGroundHeight ground) { }
    }
}
