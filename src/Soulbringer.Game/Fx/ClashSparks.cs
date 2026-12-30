// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // The sparks of one weapon meeting another.
    public partial class ParticleSystem
    {
        static readonly ParticleDefinition[] ClashSpark = BuildClashSparks();

        // Grid records 256 + 8 * variant of 0x2b8cafc = page 69 (0, 32 * variant), one still frame, plain billboard
        // (0x47c5f0), gravity -2, 50 ticks.
        static ParticleDefinition[] BuildClashSparks()
        {
            ParticleDefinition[] d = new ParticleDefinition[5];
            for (int i = 0; i < d.Length; i++)
                d[i] = new ParticleDefinition { Address = 0x4664ac, Page = 69, U = 0, V = 32 * i, Frames = 1, FrameRate = 0,
                    Size = 0, Gravity = -2, Moving = true, Lifetime = 50 };
            return d;
        }

        // 5 sparks, and the count is drawn again after each: up to 9.
        // was: misc_call_with_truncated_vec3 (0x45cd04) -> fx_pool10k_spawn_random_burst (0x4664ac)
        public void ClashSparks(int x, int y, int height)
        {
            int count = Roll(5);
            for (int i = 0; i < count + 5; i++)
            {
                int vx = Roll(20), vy = Roll(20), vz = Roll(20);
                FxParticle p = Spawn(ClashSpark[Roll(5)], x, y, height);
                int size = Roll(20);
                if (p == null)
                    return;
                p.Vx = vx - 10;
                p.Vy = vy - 10;
                p.Vz = vz - 10;
                p.Size = size + 10;
                count = Roll(5);
            }
        }

        // On the ground it bounces at half its speed, and is gone once it would rise slower than 10 a tick.
        // was: fx_pool10k_cb54_bounce_off_ground_until_slow (0x568de0)
        static bool ClashSparkDone(FxParticle p, IGroundHeight ground)
        {
            if (p.Definition.Address != 0x4664ac || ground == null)
                return false;
            float h = ground.GroundHeight((int)p.X, (int)p.Y);
            int d = (int)(p.Height - h);
            if (d > 0)
                return false;
            p.Vz *= -0.5f;
            p.Height = h - d;
            return p.Vz < 10;
        }
    }
}
