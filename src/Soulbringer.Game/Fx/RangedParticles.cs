// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;

namespace Soulbringer.Fx
{
    // Ranged-weapon descriptors: elemental arrow trails and explosion debris.
    public partial class ParticleSystem
    {
        // 0x56f3a4 / 0x5ab000 / 0x5ac570-family debris: descriptor 0x2b8cc1c (page 65, 0,32), 8 frames,
        // gravity -2, draw 0x47c5f0, killed by 0x4f8610, aged by 0x4f6f60 at the given frame rate.
        public static readonly ParticleDefinition ArrowDebris = Debris(0x56f3a4, 0.25f);
        public static readonly ParticleDefinition BoltDebris = Debris(0x4806d4, 0.15f);
        public static readonly ParticleDefinition BombDebris = Debris(0x5ab000, 0.25f);

        static ParticleDefinition Debris(uint address, float rate)
        {
            return new ParticleDefinition { Address = address, Page = 65, V = 32, FrameRate = rate, Lifetime = 8 / rate,
                Gravity = -2, Moving = true, GroundKill = true, Size = 0 };
        }

        // was: fx_particle_update_emit_trail_lit_f..j (0x5747b0, 0x574230, 0x573cb0, 0x5731b0, 0x573730).
        // (fraction + dt) * 2 emissions, each back along the velocity by dt*i/count, with a moving copy
        // of size 25 (velocity * 0.5 + trunc(rand*33/32768) - 16, gravity -2, ground kill).
        public void ArrowTrail(Projectile projectile, int element, float dt)
        {
            projectile.TrailTime = ElementTrail(projectile.TrailTime, projectile.X, projectile.Y, projectile.Height,
                projectile.Vx, projectile.Vy, projectile.Vz, element, dt);
        }

        // The same +0x5c trails on the DoAction bolts: 331 has 0x573730 (Water), 332 0x5731b0 (Spirit).
        public void ArrowTrail(Soulbringer.Magic.MagicProjectile projectile, int element, float dt)
        {
            projectile.TrailTime = ElementTrail(projectile.TrailTime, projectile.X, projectile.Y, projectile.Height,
                projectile.Vx, projectile.Vy, projectile.Vz, element, dt);
        }

        // Returns the missile's new emission fraction.
        float ElementTrail(float trailTime, float x, float y, float height, float vx, float vy, float vz, int element, float dt)
        {
            ParticleDefinition d = SpellFxTable.ElementTail[element];
            float acc = (trailTime + dt) * 2;
            int count = (int)acc;
            float left = acc - count;
            for (int i = 0; i < count; i++)
            {
                float back = dt * i / count;
                FxParticle p = Spawn(d, x - vx * back, y - vy * back, height - vz * back);
                if (p == null) return left;
                p.Vx = vx; p.Vy = vy; p.Vz = vz;
                FxParticle spark = Spawn(MovingTail[element], p.X, p.Y, p.Height);
                if (spark == null) return left;
                spark.Size = 25;
                spark.Vx = Roll(33) + vx * 0.5f - 16;
                spark.Vy = Roll(33) + vy * 0.5f - 16;
                spark.Vz = Roll(33) + vz * 0.5f - 16;
            }
            return left;
        }

        // 16 sparks of 0x56f3a4 / 0x4806d4: start at the missile, v = (r31-15, r31-15, r31), size r30 + 10 / 15.
        public void ExplosionDebris(ParticleDefinition d, float x, float y, float height, int sizeBase)
        {
            for (int i = 0; i < 16; i++)
            {
                FxParticle p = Spawn(d, x, y, height);
                if (p == null) return;
                p.Vx = Roll(31) - 15; p.Vy = Roll(31) - 15; p.Vz = Roll(31);
                p.Size = Roll(30) + sizeBase;
            }
        }

        // 32 sparks of 0x5ab000: scattered over x/y +-32, ground +16 +-16, size r30 + 20.
        public bool BombDebris32(float x, float y, float ground)
        {
            for (int i = 0; i < 32; i++)
            {
                float px = Roll(64) + x - 32, py = Roll(64) + y - 32, ph = Roll(32) + ground + 16 - 16;
                FxParticle p = Spawn(BombDebris, px, py, ph);
                if (p == null) return false;
                p.Vx = Roll(31) - 15; p.Vy = Roll(31) - 15; p.Vz = Roll(31);
                p.Size = Roll(30) + 20;
            }
            return true;
        }
    }
}
