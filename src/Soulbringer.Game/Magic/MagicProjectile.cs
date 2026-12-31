// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Magic
{
    // Coordinates: x, map y, height. Velocity is per original FX time unit.
    public class MagicProjectile
    {
        public Soulbringer.Combat.Fighter Owner;
        public int ActionId;
        public int NaturalDamage; // spider missile base damage (10 / 25 / 50), 0 for spells
        public float X, Y, Height, Vx, Vy, Vz, Gravity;
        public float Age;
        public float Lifetime = 4096;
        public int Element, Damage, Magnitude;
        public float TargetX, TargetY, TargetHeight, TrailTime;
        public bool Resting;
        public bool SkipFirstStep;   // fx pool +0x35: spawned before this tick's fx update, so it waits one update
        // fx_explosion_area_damage_b (0x56ed94) falloff term: the projectile's own +0x44. 0 = the 40 used by the
        // Fireball scroll/spell path; Magma's falling fireballs carry their size 10..19 (0x4e6e30).
        public int ExplosionSize;
        public float LightHeight;  // Flare marker: the z where the flare died (0x5b6640 copies src xyz), lit by 0x5b6850
        public const float UnitsPerSecond = 1.0f / 0.03f; // g_frame_dt: real-time 30 ms units (movement.md A5)

        // Fire Bolt: fx_pool10k_spawn_straight_projectile_alt (0x5bbb3c), speed 64.
        public bool Aim(float x, float y, float height)
        {
            return Aim(x, y, height, 64);
        }

        // math_vec3_set_length to the spawner's speed constant (Shards/Pneumatic 32, others 64).
        public bool Aim(float x, float y, float height, float speed)
        {
            double dx = x - X, dy = y - Y, dz = height - Height;
            double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (length < 0.001)
                return false;
            Vx = (float)(speed * dx / length);
            Vy = (float)(speed * dy / length);
            Vz = (float)(speed * dz / length);
            return true;
        }

        public bool AimLob(float x, float y, float height, int random)
        {
            double dx = x - X, dy = y - Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < 0.001) return false;
            int speed = 40 + (int)((long)random * 20 / 32768);
            double time = distance / speed;
            Vx = (float)(dx / time);
            Vy = (float)(dy / time);
            Vz = (float)((time * time + (int)(height - Height)) / time);
            Gravity = -2;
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
            if (ActionId == 0x104 || ActionId == ItemSpecials.BlueChain || ActionId == ItemSpecials.YellowChain)
            {
                // was: misc_obj_vel_steer_to_target (0x4f65f4). Original per-frame steering.
                Vx = (float)((Vx + (TargetX - X) * 0.01) * 0.85);
                Vy = (float)((Vy + (TargetY - Y) * 0.01) * 0.85);
                Vz = (float)((Vz + (TargetHeight - Height) * 0.01) * 0.85);
            }
        }

        // was: fx_missile_hits_obj (0x47cc98)
        public bool Hits(Soulbringer.Combat.Fighter body, float ground, float dt, bool includeDead = false)
        {
            return body != Owner && (includeDead || body.Alive()) && InBody(body, ground, dt);
        }

        // was: fx_missile_in_obj_body_cylinder, after the broad scan's strict 150-unit test
        public bool InBody(Soulbringer.Combat.Fighter body, float ground, float dt)
        {
            if (Math.Abs((int)X - (int)body.Mover.X) >= 150 || Math.Abs((int)Y - (int)body.Mover.Y) >= 150)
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
            return z < ground + (body.Hp > 0 ? 250 : 50);
        }

    }
}
