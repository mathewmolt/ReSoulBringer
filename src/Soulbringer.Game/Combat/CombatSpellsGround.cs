// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Magma 0x123 (0x408830 -> 0x40883c) and Gas 0x102 (0x405190 -> 0x40519c): g_fx_particles emitters
    // (pool100, 0x4f2490 random point in a box, 0x4f3d40 timer 330/660) whose per-emission init callbacks
    // create the g_fx_pool10k entries that carry the gameplay. Also the payloads of the Magma Glyph
    // (0x5cd3c0) and Gas Glyph (0x5ccc40).
    public partial class CombatSystem
    {
        public class GroundEmitter
        {
            public Fighter Owner;
            public int Spell;                // 0x123 Magma, 0x102 Gas
            public int X0, Y0, X1, Y1, Z;    // fx_spawn_particle box (z span 0)
            public float Rate, Fraction, Timer;
        }

        // One lava pool of 0x4e6e30: box +0/+4 .. +0xc/+0x10, drift +0x24/+0x28, timer +0x48.
        public class LavaPool
        {
            public Fighter Owner;
            public float X0, Y0, X1, Y1, Z, Vx, Vy, Timer = 330;
            public bool HitActive = true, Fresh = true;
            public GroundSprite Decal;
        }

        public List<GroundEmitter> GroundEmitters = new List<GroundEmitter>();
        public List<LavaPool> LavaPools = new List<LavaPool>();

        // OB-012: the never-written +0x44 read by 0x4f6ff0 (see LavaHit); fixed at 40, off = the fresh slot's 0.
        public const int LavaPoolAmount = 40;
        public bool OriginalLavaDamage; // OB-012 off: the uninitialised amount as a fresh pool slot reads it (0)

        public static bool GroundSpellSupported(int id)
        {
            return id == 0x123 || id == 0x102;
        }

        public bool ReleaseGroundForTest(Fighter caster, SpellCast cast) { return ReleaseGroundSpell(caster, cast); }
        public void TickGroundForTest(float dt) { TickGroundSpells(dt); }

        bool ReleaseGroundSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!GroundSpellSupported(id))
                return false;
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            if (id == 0x123) SpawnMagma(caster, x, y);
            else SpawnGas(caster, x, y);
            return true;
        }

        int GroundRoll(int span) { return (int)((long)Play.Rand.Next() * span / 32768); }

        // was: fx_spawn_particle_box_at_ground_target (0x40883c): box (dst -/+ 256) at dst z = terrain + 100
        // (fx_get_source_and_ground_target 0x405d6c; offsets 0x36769b0..bc), scale 0.1 (0x36769c0), timer 660, init 0x4e6e30.
        public GroundEmitter SpawnMagma(Fighter caster, float targetX, float targetY)
        {
            int dx = (int)targetX, dy = (int)targetY;
            if (PoolEmitterCount() >= ParticleSystem.EmitterLimit)
                return null;
            int z = (int)MagicGroundAt(dx, dy) + 100;
            GroundEmitter e = new GroundEmitter { Owner = caster, Spell = 0x123, Rate = 0.1f, Timer = 660,
                X0 = dx - 256, Y0 = dy - 256, X1 = dx + 256, Y1 = dy + 256, Z = z };
            GroundEmitters.Add(e);
            return e;
        }

        // was: fx_spawn_ground_particles_scattered_at_target (0x40519c): five emitters; passes 2..5 offset the
        // ground target by trunc(rand*1024/32768) - 512 on x then y (0x3676700/08). The point is clamped to
        // [256, (map size - 2) * 256]; box (x -/+ 16, y -/+ 16) at its terrain height, scale 0.4, timer 330.
        public void SpawnGas(Fighter caster, float targetX, float targetY)
        {
            for (int pass = 0; pass < 5; pass++) {
                float x = (int)targetX, y = (int)targetY;
                if (pass > 0) {
                    x += GroundRoll(1024) - 512;
                    y += GroundRoll(1024) - 512;
                }
                if (Play.Level != null) {
                    float maxX = (Play.Level.Map.Width - 2) * 256, maxY = (Play.Level.Map.Height - 2) * 256;
                    x = x < 256 ? 256 : x > maxX ? maxX : x;
                    y = y < 256 ? 256 : y > maxY ? maxY : y;
                }
                if (PoolEmitterCount() >= ParticleSystem.EmitterLimit)
                    return;
                int ix = (int)x, iy = (int)y;
                int h = (int)MagicGroundAt(ix, iy);
                GroundEmitters.Add(new GroundEmitter { Owner = caster, Spell = 0x102, Rate = 0.4f, Timer = 330,
                    X0 = ix - 16, Y0 = iy - 16, X1 = ix + 16, Y1 = iy + 16, Z = h });
            }
        }

        int PoolEmitterCount()
        {
            return GroundEmitters.Count + QuakeEmitters.Count + Particles.Emitters.Count;
        }

        void TickGroundSpells(float dt)
        {
            for (int i = GroundEmitters.Count - 1; i >= 0; i--) {
                GroundEmitter e = GroundEmitters[i];
                float acc = dt * e.Rate + e.Fraction;
                int steps = (int)acc;
                e.Fraction = acc - steps;
                for (int k = 0; k < steps; k++) {
                    // 0x4f2490: one rand per axis (the z span is 0).
                    float x = e.X0 + GroundRoll(e.X1 - e.X0);
                    float y = e.Y0 + GroundRoll(e.Y1 - e.Y0);
                    GroundRoll(0);
                    if (e.Spell == 0x123) EmitMagma(e, x, y);
                    else if (e.Spell == 0x134) SecumindBurst(e.Owner, x, y);
                    else EmitGas(e, x, y);
                }
                if (e.Timer - dt < 0) GroundEmitters.RemoveAt(i); else e.Timer -= dt;
            }
            TickLavaPools(dt);
            TickGasSparks(dt);
        }

        // was: fx_pool10k_cb30_init_frame_box_and_spawn_falling_particle (0x4e6e30). The pool: box -/+ 1,
        // drift (trunc(rand*32/32768) - 16) per axis, record trunc(rand*4/32768), timer 330. Then a second entry
        // at the same point: the Fireball's art 0x2b8cc1c, velocity (10 - trunc(rand*20/32768),
        // 10 - trunc(rand*20/32768), 10 + trunc(rand*30/32768)), accel z -2, size 10 + trunc(rand*10/32768),
        // trail 0x4f6890 and hit 0x4f8580 (fx_explosion_area_damage_b): the Fireball's missile.
        void EmitMagma(GroundEmitter e, float x, float y)
        {
            if (LavaPools.Count + GlyphLobs.Count + Glyphs.Count + MagicProjectiles.Count >= 10000)
                return;
            LavaPool pool = new LavaPool { Owner = e.Owner, Z = e.Z };
            pool.X1 = x + 1; pool.Y1 = y + 1; pool.X0 = x - 1; pool.Y0 = y - 1;
            pool.Vx = GroundRoll(32) - 16;
            pool.Vy = GroundRoll(32) - 16;
            int variant = GroundRoll(4);
            pool.Decal = Particles.MagmaPool(variant, pool.X0, pool.Y0, pool.X1, pool.Y1);
            LavaPools.Add(pool);
            if (LavaPools.Count + GlyphLobs.Count + Glyphs.Count + MagicProjectiles.Count >= 10000)
                return;
            MagicProjectile ball = new MagicProjectile { Owner = e.Owner, ActionId = 0x121, Gravity = -2 };
            ball.X = x; ball.Y = y; ball.Height = e.Z;
            ball.Vx = 10 - GroundRoll(20);
            ball.Vy = 10 - GroundRoll(20);
            ball.Vz = GroundRoll(30) + 10;
            ball.Magnitude = GroundRoll(10) + 10;
            ball.ExplosionSize = ball.Magnitude;   // 0x56ed94 reads the ball's own +0x44
            MagicProjectiles.Add(ball);
        }

        // Per pool step: +0x50 0x4e7290 drift, +0x54 0x4f6ff0 hit, +0x5c 0x4e90b0 grow/hold/shrink.
        void TickLavaPools(float dt)
        {
            for (int i = LavaPools.Count - 1; i >= 0; i--) {
                LavaPool p = LavaPools[i];
                if (p.Fresh) { p.Fresh = false; continue; }
                LavaSlide(p, dt);
                if (p.HitActive) LavaHit(p);
                if (LavaStep(p, dt)) {
                    if (p.Decal != null) Particles.GroundSprites.Remove(p.Decal);
                    LavaPools.RemoveAt(i);
                    continue;
                }
                if (p.Decal != null) {
                    p.Decal.MinX = p.X0; p.Decal.MinY = p.Y0; p.Decal.MaxX = p.X1; p.Decal.MaxY = p.Y1;
                }
            }
        }

        // was: fx_pool10k_cb50_slide_box_downhill_by_terrain_gradient (0x4e7290): heights at the four edge
        // midpoints; v = v*0.95 + (h_low - h_high)*0.25*0.05 per call (frame-rate dependent damping), then both
        // corners move by v*dt.
        void LavaSlide(LavaPool p, float dt)
        {
            int mx = (int)((p.X1 + p.X0) * 0.5f), my = (int)((p.Y1 + p.Y0) * 0.5f);
            double hy0 = (int)MagicGroundAt(mx, (int)p.Y0), hy1 = (int)MagicGroundAt(mx, (int)p.Y1);
            double hx0 = (int)MagicGroundAt((int)p.X0, my), hx1 = (int)MagicGroundAt((int)p.X1, my);
            p.Vy = (float)(p.Vy * 0.95 + (hy0 - hy1) * 0.25 * 0.05);
            p.Vx = (float)(p.Vx * 0.95 + (hx0 - hx1) * 0.25 * 0.05);
            p.X0 = p.X0 + dt * p.Vx; p.X1 = p.X1 + dt * p.Vx;
            p.Y0 = p.Y0 + dt * p.Vy; p.Y1 = p.Y1 + dt * p.Vy;
        }

        // was: fx_missile_hit_check_ring_burst (0x4f6ff0): first living body by descending id, owner excluded,
        // within 256 of the box midpoint and accepted by obj_point_in_body_cylinder_b at the terrain height;
        // Fire wrapper 0x41b2cc (no archetype gate) of trunc(+0x44) at (x0, y0, z); timer -= 200; hit off.
        // 0x4e6e30 never writes +0x44 and 0x4f2490 leaves the slot as allocated, so the amount is whatever
        // the recycled pool slot held (usually a Fireball-trail spark's size, 35..45). OB-012 fixes it at 40.
        void LavaHit(LavaPool p)
        {
            float mx = (p.X1 + p.X0) * 0.5f, my = (p.Y1 + p.Y0) * 0.5f;
            Fighter target = AreaBody(mx, my, p.Owner, MagicGroundAt((int)p.X0, (int)p.Y0));
            if (target == null)
                return;
            ElementalBurst(target, SpellRules.Fire, Soulbringer.World.OriginalBugFixes.LavaPoolDamage(OriginalLavaDamage, LavaPoolAmount), new Vec3(p.X0, p.Y0, p.Z), p.X0, p.Y0, p.Owner, new Blow(p.Vx, p.Vy, 0));
            p.Timer -= 200;
            p.HitActive = false;
        }

        // was: fx_pool10k_cb5c_frame_box_grow_hold_shrink (0x4e90b0): timer > 230 grows each side by dt;
        // 0 < timer <= 230 holds; then each side closes by 0.1*dt and the entry dies once it is empty.
        static bool LavaStep(LavaPool p, float dt)
        {
            if (p.Timer > 230) {
                p.X0 -= dt; p.Y0 -= dt; p.X1 += dt; p.Y1 += dt;
                p.Timer -= dt;
                return false;
            }
            if (p.Timer > 0) {
                p.Timer -= dt;
                return false;
            }
            p.X1 = (float)(p.X1 - 0.1 * dt);
            p.X0 = (float)(p.X0 + 0.1 * dt);
            p.Y0 = (float)(p.Y0 + 0.1 * dt);
            p.Y1 = (float)(p.Y1 - 0.1 * dt);
            return p.X0 >= p.X1 || p.Y0 >= p.Y1;
        }

        // was: fx_pool10k_cb30_init_random_rising_spark_variant_2b8d75c (0x4e66e0): vz 10 + trunc(rand*10/32768),
        // vx and vy trunc(rand*21/32768) - 10, size 15 + trunc(rand*25/32768), owner = the emitter's.
        void EmitGas(GroundEmitter e, float x, float y)
        {
            int vz = GroundRoll(10) + 10;
            int vx = GroundRoll(21) - 10;
            int vy = GroundRoll(21) - 10;
            int size = GroundRoll(25) + 15;
            FxParticle p = Particles.Spawn(ParticleSystem.GasSpark, x, y, e.Z);
            if (p == null) return;
            p.Vx = vx; p.Vy = vy; p.Vz = vz; p.Size = size;
            p.Owner = e.Owner;
            p.SkipFirstUpdate = true;
        }

        // was: 0x4f82e0, the gas spark's +0x54: first living body by descending id within 0x95 on both axes
        // that fx_missile_hits_obj accepts (owner excluded); no body = keep flying. Gate
        // npc_archetype_allows_spell(0x124) (Fear Cloak's mask; a refusal keeps the spark). Then 1 in 3
        // (trunc(rand*3/32768) == 0) fx_pool100_add_or_extend_actor_status_effect(5.0), 1 in 20 an
        // object-effect entry (amount 10, kind 0, timer 165), and the spark dies. No damage.
        void TickGasSparks(float dt)
        {
            ActionDef gate = null;
            for (int i = Particles.Particles.Count - 1; i >= 0; i--) {
                FxParticle p = Particles.Particles[i];
                if (p.Definition != ParticleSystem.GasSpark || p.SkipFirstUpdate) continue;
                MagicProjectile probe = new MagicProjectile { Owner = p.Owner, X = p.X, Y = p.Y, Height = p.Height,
                    Vx = p.Vx, Vy = p.Vy, Vz = p.Vz };
                Fighter hit = null;
                for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                    if (GasTouches(probe, Npcs[k], dt)) hit = Npcs[k];
                if (hit == null && GasTouches(probe, Hero, dt)) hit = Hero;
                if (hit == null) { if (p.Expired) Particles.Particles.RemoveAt(i); continue; }
                if (gate == null) gate = SpellDef(0x124);
                if (gate == null || !ScrollTargetAllowed(gate, hit)) { if (p.Expired) Particles.Particles.RemoveAt(i); continue; }
                if (GroundRoll(3) == 0) ItemDaze(hit, 5);
                // 0x41ac00(name, a = edx 0, b = ecx 0, 165.0, stack c = 10, d/e/f 0, flag 0): the queue's damage
                // channel is a (+0x10, the one ranged poison uses); the 10 lands in +0x16, which the tick never reads.
                if (GroundRoll(20) == 0) QueueObjectEffect(hit, 0, 165, 0);
                Particles.Particles.RemoveAt(i);
            }
        }

        bool GasTouches(MagicProjectile probe, Fighter body, float dt)
        {
            if (body == null || !body.Alive()) return false;
            if (Math.Abs((int)probe.X - (int)body.Mover.X) > 0x95 || Math.Abs((int)probe.Y - (int)body.Mover.Y) > 0x95)
                return false;
            return probe.Hits(body, MagicGroundAt(body.Mover.X, body.Mover.Y), dt);
        }
    }
}
