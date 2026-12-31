// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Fx
{
    // The flash of a bomb (docs/mechanics/combat-ranged.md A6): for a second, sparks appear all over a ball around the
    // place where it burst. The same emitter as FX_LockDoor's (LockDoorParticles), with other numbers and other sparks.
    public partial class ParticleSystem
    {
        public class FlashEmitter
        {
            public float X, Y, Height, Radius = 256, Rate = 0.5f, Remaining = 33, Fraction;
            public ParticleDefinition Spark;
        }
        public List<FlashEmitter> Flashes = new List<FlashEmitter>();

        // was: fx_pool100_spawn_type2 (0x4eebf0) as 0x5aab30 / 0x5ab000 / 0x5ac150 call it: rate 0.5, radius 0x100, timer 33
        public void BombFlash(float x, float y, float height, ParticleDefinition spark)
        {
            if (PoolCount() >= EmitterLimit)
                return;
            Flashes.Add(new FlashEmitter { X = (int)x, Y = (int)y, Height = (int)height, Spark = spark });
        }

        void UpdateFlashes(float dt)
        {
            for (int i = Flashes.Count - 1; i >= 0; i--)
            {
                FlashEmitter e = Flashes[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction;
                e.Fraction -= count;
                for (int k = 0; k < count; k++)
                    FlashSpark(e);
                e.Remaining -= dt;
                if (e.Remaining < 0)
                    Flashes.RemoveAt(i);
            }
        }

        // The sparks' initialiser is made for a box between two corners and aims at its middle. In a ball's record the first
        // number of the second corner is the radius and the other two were never written (0 in a fresh record; UNVERIFIED for a
        // record used before), so the sparks do not gather: they all drift the same way, toward the map's origin.
        // was: 0x4f2e30 / 0x4f3150 / 0x4f2ca0 on a kind 2 entry
        void FlashSpark(FlashEmitter e)
        {
            Vec3 at = SpherePoint(e.X, e.Y, e.Height, e.Radius);
            FxParticle p = Spawn(e.Spark, at.X, at.Y, at.Z);
            if (p == null)
                return;
            double dx = (e.X + e.Radius) * 0.5 - at.X, dy = e.Y * 0.5 - at.Y, dz = e.Height * 0.5 - at.Z;
            double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (length > 0)
            {
                p.Vx = (int)(3 * dx / length);
                p.Vy = (int)(3 * dy / length);
            }
            p.Vz = 1;
            p.SkipFirstUpdate = true;
        }

        // A random point of a sphere, map x, map y, height: a around, b up, each trunc(rand * 6282 / 32768) * 0.001.
        // was: fx_pool10k_alloc_at_random_sphere_point (0x4f1a60)
        Vec3 SpherePoint(float x, float y, float height, float radius)
        {
            double a = Roll(6282) * 0.001, b = Roll(6282) * 0.001;
            double m = Math.Cos(b);
            return new Vec3((float)(x + Math.Sin(a) * radius * m), (float)(m * (Math.Cos(a) * radius) + y),
                (float)(radius * Math.Sin(b) + height));
        }
    }
}
