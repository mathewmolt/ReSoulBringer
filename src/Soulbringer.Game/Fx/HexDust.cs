// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // was: 0x5223d4 (arrival), 0x522f40 (departure), 0x4681c0 (motion), 0x4f6f60 (age).
    public class HexDust
    {
        public List<HexDustParticle> Particles = new List<HexDustParticle>();
        Random random = new Random();

        public void Burst(float x, float y, float height)
        {
            for (int i = 0; i < 50; i++)
                Particles.Add(new HexDustParticle { X = x + random.Next(100) - 50,
                    Y = y + random.Next(100) - 50, Height = height + random.Next(256),
                    HalfSize = 10 + random.Next(30) });
        }

        public void Update(float seconds, IGroundHeight ground)
        {
            float ticks = seconds / 0.03f;
            for (int i = Particles.Count - 1; i >= 0; i--)
            {
                HexDustParticle p = Particles[i];
                p.Height += p.Velocity * ticks;
                p.Velocity -= 0.4f * ticks;
                p.Age += 0.25f * ticks;
                if (p.Age >= 8 || (ground != null && (int)(p.Height - ground.GroundHeight((int)p.X, (int)p.Y)) < 0))
                    Particles.RemoveAt(i);
            }
        }
    }
}
