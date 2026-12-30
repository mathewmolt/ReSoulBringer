// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;

namespace Soulbringer.Combat
{
    // Coordinates: x, map y, height. Velocity is per original FX time unit.
    public class Projectile
    {
        public Fighter Owner;
        public ItemDef Ammo;
        public int ActionId;
        public MissileSpec Spec;          // spawner data (RangedMissiles); null only in unit tests
        public float TrailTime;           // +0x24 trail accumulator of the elemental +0x5c callbacks
        public float X, Y, Height, Vx, Vy, Vz, Gravity;
        public float Age;
        public bool Resting;
        public const float UnitsPerSecond = 1.0f / 0.03f; // g_frame_dt: real-time 30 ms units (movement.md A5)
        public const float RestTime = 1024.0f;

        // was: fx_calc_lob_velocity (0x5be3a8), fx_pool10k_spawn_arrow (0x48051c).
        public bool Aim(float x, float y, float height, bool bolt, int random)
        {
            double dx = x - X, dy = y - Y, dz = height - Height;
            double horizontal = Math.Sqrt(dx * dx + dy * dy);
            if (horizontal < 0.001)
                return false; // original divides by zero here (non-finite velocity); refused, see combat-ranged.md
            if (bolt)
            {
                double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                Vx = (float)(100 * dx / length);
                Vy = (float)(100 * dy / length);
                Vz = (float)(100 * dz / length);
                Gravity = 0;
            }
            else
            {
                int speed = 40 + (int)((long)random * 20 / 32768);
                double time = horizontal / speed;
                Vx = (float)(dx / time);
                Vy = (float)(dy / time);
                Vz = (float)((time * time + (int)dz) / time);
                Gravity = -2;
            }
            return true;
        }

        // was: fx_particle_integrate_position_velocity (0x4681c0): explicit Euler, not analytic motion.
        public void Step(float dt)
        {
            X = (float)(X + (double)dt * Vx);
            Y = (float)(Y + (double)dt * Vy);
            Height = (float)(Height + (double)dt * Vz);
            Vz = (float)(Vz + (double)dt * Gravity);
            Age += dt;
        }

        // was: fx_missile_hits_obj (0x47cc98), including the broad scan's strict 150-unit test.
        public bool Hits(Fighter body, float ground, float dt)
        {
            if (body == Owner || !body.Alive() || Math.Abs((int)X - (int)body.Mover.X) >= 150 || Math.Abs((int)Y - (int)body.Mover.Y) >= 150)
                return false;
            double dx = X - body.Mover.X, dy = Y - body.Mover.Y, z = Height;
            if (dx * dx + dy * dy > 2500)
            {
                dx -= 0.5 * dt * Vx;
                dy -= 0.5 * dt * Vy;
                z -= 0.5 * dt * Vz;
                if (dx * dx + dy * dy > 2500)
                    return false;
            }
            return z < ground + 250;
        }

        public static int Zone(float height, float ground, int random)
        {
            int z = (int)(height - ground);
            if (z > 120) return 0;
            if (z < 60) return 3;
            return (int)((long)random * 2 / 32768) == 0 ? 2 : 1;
        }
    }
}
