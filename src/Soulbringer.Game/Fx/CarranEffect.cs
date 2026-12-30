// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // Jake's floating head: 0x51ef44, 0x51fd40; explosion: 0x5beb90, type 0xfd.
    // This is scene playback; inventory and quest persistence remain in the authored script.
    public class CarranEffect
    {
        public bool Visible;
        public float X, Y, Height, Heading;
        public List<CarranParticle> Particles = new List<CarranParticle>();
        readonly Random random = new Random();
        float ground, cloudTicks, emissionTicks, dripTicks;
        double accumulated;

        public void Appear(float x, float y, float groundHeight)
        {
            X = x; Y = y; ground = groundHeight;
            Height = ground + 50; Heading = 0; Visible = true;
            cloudTicks = 33; emissionTicks = dripTicks = 0;
        }

        public void Explode()
        {
            if (!Visible) return;
            for (int i = 0; i < 32; i++)
                Particles.Add(new CarranParticle { X = X, Y = Y, Height = Height,
                    Vx = random.Next(31) - 15, Vy = random.Next(31) - 15, Vz = random.Next(31),
                    Gravity = 3, Rate = 0.25f, HalfSize = random.Next(30) + 20, TextureRow = 1 });
            Visible = false;
        }

        public void Update(float seconds, IGroundHeight terrain)
        {
            if (seconds <= 0 || !float.IsFinite(seconds)) return;
            accumulated += seconds;
            while (accumulated + 1e-8 >= 0.03)
            {
                accumulated -= 0.03;
                Step(terrain);
            }
        }

        void Step(IGroundHeight terrain)
        {
            const float ticks = 1;
            if (Visible)
            {
                if ((int)(Height - ground) < 300)
                {
                    Height += ticks;
                    Heading += 0.1f * ticks;
                    if (Heading > MathF.PI * 2) Heading -= MathF.PI * 2;
                }
                else if (Heading <= 10.9944093f)
                    Heading += 0.1f * ticks;
                // 0x51fa50: blood drops under the head while it floats.
                dripTicks += ticks;
                while (dripTicks >= 1)
                {
                    dripTicks -= 1;
                    Particles.Add(new CarranParticle { X = X + random.Next(32) - 16,
                        Y = Y + random.Next(32) - 16, Height = Height - 65,
                        Vx = random.Next(5) - 2, Vy = random.Next(5) - 2,
                        Gravity = 1, HalfSize = random.Next(5) + 5, TextureRow = -1 });
                }
            }
            if (cloudTicks > 0)
            {
                emissionTicks += Math.Min(ticks, cloudTicks);
                cloudTicks -= ticks;
                while (emissionTicks >= 1)
                {
                    emissionTicks -= 1;
                    for (int j = 0; j < 5; j++)
                        Particles.Add(new CarranParticle { X = X + random.Next(201) - 100,
                            Y = Y + random.Next(201) - 100, Height = ground + 50 + random.Next(201) - 100,
                            Rate = 0.4f, HalfSize = random.Next(30) + 40, TextureRow = 4 });
                }
            }
            for (int i = Particles.Count - 1; i >= 0; i--)
            {
                CarranParticle p = Particles[i];
                p.X += p.Vx * ticks; p.Y += p.Vy * ticks; p.Height += p.Vz * ticks;
                p.Vz -= p.Gravity * ticks; p.Frame += p.Rate * ticks;
                if (p.Frame >= 8 || p.Height < terrain.GroundHeight(p.X, p.Y))
                    Particles.RemoveAt(i);
            }
        }
    }
}
