// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // Art of the area/wall spells. UV records from 0x683ed0.
    public partial class ParticleSystem
    {
        // Wall descriptors 0x2b90798 / 0x2b9084c / 0x2b90900 / 0x2b909b4 / 0x2b90a68 (stride 0xb4), tag byte
        // 0x46 = page 70: four 50x50 frames at u = 1 + 51*i, rows v = 52 / 1 / 103 / 206 / 154. Indexed by
        // SpellRules element (Air, Earth, Spirit, Water, Fire). Wall of Sand uses the Earth row, Wall of
        // Screams the Spirit row. The frame stride (51) differs from the width (50), so each frame is its own
        // single-frame definition and the wall entry picks one by its +0x38 accumulator.
        public static readonly ParticleDefinition[][] WallArt = {
            WallFrames(1), WallFrames(52), WallFrames(154), WallFrames(206), WallFrames(103) };

        static ParticleDefinition[] WallFrames(int v)
        {
            ParticleDefinition[] frames = new ParticleDefinition[4];
            for (int i = 0; i < 4; i++)
                frames[i] = new ParticleDefinition { Address = 0x52c880, Page = 70, U = 1 + 51 * i, V = v,
                    Width = 50, Height = 50, Frames = 1, FrameRate = 0, Size = 0, Loop = true };
            return frames;
        }

        // Holy Radiance 0x56c5c0: page 91 strip at u = trunc(+0x38) (0..63), v 160, 64x32.
        public static readonly ParticleDefinition[] RadianceArt = RadianceStrip();

        static ParticleDefinition[] RadianceStrip()
        {
            ParticleDefinition[] frames = new ParticleDefinition[64];
            for (int i = 0; i < 64; i++)
                frames[i] = new ParticleDefinition { Address = 0x56c5c0, Page = 91, U = i, V = 160,
                    Width = 64, Height = 32, Frames = 1, FrameRate = 0, Size = 0, Loop = true };
            return frames;
        }

        // Wall entries are driven by CombatSystem (their +0x54 hit and +0x5c timers are gameplay);
        // the pool only carries their billboards.
        void UpdateArea(float dt, IGroundHeight ground) { }
    }
}
