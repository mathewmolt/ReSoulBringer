// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Magic
{
    // Water hit ring (0x459448 / 0x5b34a0) and missile deletion splat (0x4f5c60 / 0x568550).
    public class SpiderEffect
    {
        public float X, Y, Vx, Vy, Angle, Radius, Size = 128, Age;
        public bool Decal;
        public int Damage;
        public int RingU = 225; // Water by default; original elemental strips on tpage91
        public int RingPage = 91, RingV = 65, RingWidth = 2, RingHeight = 15;   // page 91 strip record (Fools Gold: 241,65 14x31)
        public float Shrink = 10;   // per-tick height loss: 0x5b34a0 10 (0x3692928), Fools Gold 0x5b3530 5 (0x3692948)

        public bool Step(float dt)
        {
            if (Decal)
            {
                float growth = Age < 50 ? dt / 7 : -dt / 15;
                Size += growth;
                Age += dt;
                return Size <= 0;
            }
            X += Vx * dt;
            Y += Vy * dt;
            Radius += (float)(Math.Tan(0.09816436875) * dt * Math.Sqrt(Vx * Vx + Vy * Vy));
            Size -= Shrink * dt;
            return Size < 1;
        }

        // gfx_init_sprite_uv_tables (0x683ed0): original particle descriptors, not recoloured spell art.
        public static void Art(int damage, out int page, out int x, out int y, out int width, out int height, out float size)
        {
            page = 88; x = 96; y = 64; width = height = 32; size = 50;
            if (damage == 25) { page = 91; x = 129; y = 193; width = height = 30; size = 40; }
            if (damage == 50) { page = 91; x = 168; y = 96; width = height = 16; size = 25; }
        }
    }
}
