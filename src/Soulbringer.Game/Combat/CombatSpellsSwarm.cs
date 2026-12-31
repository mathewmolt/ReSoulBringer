// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Scorch 0x125 (0x408e20 -> fx_pool10k_spawn_converging_rows_at_target 0x5afcac) and Insects 0x12e
    // (0x4090b0 -> init 0x4e1790, hit 0x4e42c0, steering 0x4e1e20, death 0x4e4540).
    public partial class CombatSystem
    {
        // One Scorch strip: a g_fx_pool10k type-4 entry drawn by 0x52c880 (Fire wall art 0x2b90900, frame rate
        // 0.4), moved by 0x56ec50 (x/y by velocity, z = terrain + 32), hit 0x5757b0, frames 0x4f6ef0, extents
        // 0x5b18d0.
        public class ScorchStrip
        {
            public Fighter Owner;
            public float X, Y, Vy, Top, Top2, Timer, FrameTime;   // +0x2c / +0x44 heights, +0x48 timer, +0x38
            public bool HitActive = true, Fresh = true;
            public FxParticle Sprite;
        }
        public List<ScorchStrip> ScorchStrips = new List<ScorchStrip>();

        public const float ScorchHalfWidth = 128.0f;   // +0x28
        public const float ScorchFrameRate = 0.4f;      // +0x3c
        public const float ScorchGrowTicks = 50.0f;     // float 0x3692658
        public const int ScorchDamage = 15;
        public const float ScorchBurnTicks = 990.0f;    // float 0x368e374

        // Insects: the behaviour-0 hand emitter (rate 2.0 float 0x36769fc, timer 33) and its pool sparks.
        public class InsectEmitter
        {
            public Fighter Owner;
            public float Rate = 2.0f, Fraction, Remaining = 33;
        }
        public List<InsectEmitter> InsectEmitters = new List<InsectEmitter>();
        public const int InsectDamage = 25;
        public const float InsectHostileIntensity = 10.0f;   // float 0x3686b5c

        public static bool SwarmSpellSupported(int id)
        {
            return id == 0x125 || id == 0x12e;
        }

        public bool ReleaseSwarmForTest(Fighter caster, SpellCast cast) { return ReleaseSwarmSpell(caster, cast); }
        public void TickSwarmForTest(float dt) { TickSwarmSpells(dt); }

        bool ReleaseSwarmSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!SwarmSpellSupported(id))
                return false;
            if (id == 0x12e) {
                // 0x4090b0 takes the handler's first argument (the caster) as the emitter owner; the target is unused.
                if (InsectEmitters.Count + PoolEmitterCount() < ParticleSystem.EmitterLimit)
                    InsectEmitters.Add(new InsectEmitter { Owner = caster });
                return true;
            }
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            SpawnScorch(caster, x, y);
            return true;
        }

        // was: fx_pool10k_spawn_converging_rows_at_target (0x5afcac): cell (trunc(dst / 256) - 4), clamped to
        // [0, map size - 10]. Row 1: eight strips at x = cx*256 + 128 + 256 i, y = cy*256, vy +10, heights 0.
        // Row 2: the same x, y + 2048, vy -20, heights 32. Half-width 128, angle 0, timer 0. Stops when the pool is full.
        public void SpawnScorch(Fighter caster, float targetX, float targetY)
        {
            int cx = (int)targetX / 256 - 4, cy = (int)targetY / 256 - 4;
            if (Play.Level != null) {
                int maxX = Play.Level.Map.Width - 10, maxY = Play.Level.Map.Height - 10;
                cx = cx > maxX ? maxX : cx; cx = cx < 0 ? 0 : cx;
                cy = cy > maxY ? maxY : cy; cy = cy < 0 ? 0 : cy;
            }
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 8; i++) {
                    if (Particles.Particles.Count + 1 > ParticleSystem.ParticleLimit)
                        return;
                    ScorchStrip s = new ScorchStrip { Owner = caster };
                    s.X = cx * 256 + 128 + 256 * i;
                    s.Y = cy * 256 + (row == 0 ? 0 : 2048);
                    s.Vy = row == 0 ? 10 : -20;
                    s.Top = s.Top2 = row == 0 ? 0 : 32;
                    s.Sprite = Particles.Spawn(ParticleSystem.WallArt[SpellRules.Fire][0], s.X, s.Y, MagicGroundAt(s.X, s.Y) + 32);
                    ScorchStrips.Add(s);
                }
        }

        // Pool order: fresh entries skip their first step; +0x50 move, +0x54 hit, +0x58 frames, +0x5c extents.
        void TickScorch(float dt)
        {
            for (int i = ScorchStrips.Count - 1; i >= 0; i--) {
                ScorchStrip s = ScorchStrips[i];
                if (s.Fresh) { s.Fresh = false; UpdateScorchSprite(s); continue; }
                // 0x56ec50: x += vx*dt, y += vy*dt (no acceleration), z = terrain at the truncated point + 32.
                s.Y = s.Vy * dt + s.Y;
                bool dead = Play.Level != null && (s.X < 256 || s.Y < 256 ||
                    s.X > (Play.Level.Map.Width - 2) * 256 || s.Y > (Play.Level.Map.Height - 2) * 256);
                if (!dead && s.HitActive) dead = ScorchHit(s);
                if (!dead) {
                    s.FrameTime = dt * ScorchFrameRate + s.FrameTime;
                    while (s.FrameTime >= 4) s.FrameTime -= 4;
                    dead = ScorchExtents(s, dt);
                }
                if (dead) {
                    if (s.Sprite != null) Particles.Particles.Remove(s.Sprite);
                    ScorchStrips.RemoveAt(i);
                    continue;
                }
                UpdateScorchSprite(s);
            }
        }

        void UpdateScorchSprite(ScorchStrip s)
        {
            if (s.Sprite == null) return;
            s.Sprite.Definition = ParticleSystem.WallArt[SpellRules.Fire][(int)s.FrameTime & 3];
            UprightCorners(s.Sprite, s.X, s.Y, 0, ScorchHalfWidth, s.Top, s.Top2);
        }

        // was: fx_pool10k_update_random_grow_then_shrink_extents (0x5b18d0): timer += dt; below 50 both heights
        // grow by 10 + trunc(rand*10/32768) per call (not scaled by dt), from 50 on they shrink by the same and
        // the strip dies once either is below 0.
        bool ScorchExtents(ScorchStrip s, float dt)
        {
            s.Timer = dt + s.Timer;
            if (s.Timer >= ScorchGrowTicks) {
                s.Top -= GroundRoll(10) + 10;
                bool low = s.Top < 0;
                s.Top2 -= GroundRoll(10) + 10;
                return low || s.Top2 < 0;
            }
            s.Top += GroundRoll(10) + 10;
            s.Top2 += GroundRoll(10) + 10;
            return false;
        }

        // was: fx_pool10k_cb54_ground_hit_spell125_damage15_queue_fx (0x5757b0): the walls' scan (first living
        // body by descending id, owner excluded, |dx|,|dy| < 256, cylinder _b at the strip's terrain). Gate
        // npc_archetype_allows_spell(0x125); a refusal keeps scanning next step. Hit: object-effect entry
        // a 0, b 5, value 990, flag 1 (no damage over time; b > 0 starts the burn emitter fx_spawn_particle_custom
        // 0x584038 on the target for 990), Fire burst 0x41b2cc of 15 at the strip, random hit sound 0x304..0x307;
        // the strip dies (+0x54 returned 1). No friendly check.
        bool ScorchHit(ScorchStrip s)
        {
            Fighter target = AreaBody(s.X, s.Y, s.Owner, MagicGroundAt((int)s.X, (int)s.Y));
            if (target == null)
                return false;
            ActionDef action = SpellDef(0x125);
            if (action == null || !ScrollTargetAllowed(action, target))
                return false;
            QueueObjectEffect(target, 0, ScorchBurnTicks, 1);
            Particles.Burn(target, ScorchBurnTicks);
            ElementalBurst(target, SpellRules.Fire, ScorchDamage, new Vec3(s.X, s.Y, MagicGroundAt((int)s.X, (int)s.Y) + 32),
                s.X, s.Y, s.Owner, new Blow(0, s.Vy, 0));
            s.HitActive = false;
            HitSound(s.X, s.Y);
            return true;
        }

        // was: snd_3d_play_random_sound_at_float_pos (0x57fda4): 0x304 + trunc(rand*4/32768) at the point.
        void HitSound(float x, float y)
        {
            Play.Sounds.Add(new Soulbringer.Play.SoundRequest { Index = 0x304 + GroundRoll(4), X = (int)x, Y = (int)y });
        }

        void TickSwarmSpells(float dt)
        {
            TickScorch(dt);
            for (int i = InsectEmitters.Count - 1; i >= 0; i--) {
                InsectEmitter e = InsectEmitters[i];
                // 0x4f3d40 checks the timer before emission and keeps it when it would go negative.
                if (e.Owner == null || e.Owner.Anim == null || e.Remaining - dt < 0) { InsectEmitters.RemoveAt(i); continue; }
                e.Remaining -= dt;
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) EmitInsect(e.Owner);
            }
            TickInsects(dt);
        }

        // was: fx_particle_update_spawn_pool_entry_at_owner_point (0x4f18e0, a random hand) +
        // fx_pool10k_cb30_init_spark_target_owner_ground_plus100 (0x4e1790): velocity 0, target = the owner's map
        // position at terrain + 100, size 10, timer 1980, art 0x3540488.
        void EmitInsect(Fighter owner)
        {
            owner.Anim.Pose(owner.Mover.X, owner.Mover.Y, owner.Mover.Heading, Play.Ground);
            Vec3[] w = owner.Anim.World;
            int point = GroundRoll(2) == 0 ? 9 : 10;
            if (w == null || point >= w.Length) return;
            FxParticle p = Particles.Spawn(ParticleSystem.Insect, w[point].X, w[point].Z, w[point].Y);
            if (p == null) return;
            p.Owner = owner;
            p.SkipFirstUpdate = true;
            float tx = (int)owner.Mover.X, ty = (int)owner.Mover.Y;
            p.Destination = new Vec3(tx, ty, (int)MagicGroundAt((int)tx, (int)ty) + 100);
        }

        // Per step after the pool's integration: +0x54 hit 0x4e42c0, +0x58 timer (Expired), +0x5c steering
        // 0x4e1e20; any removal runs +0x60 0x4e4540 (a falling copy). Landed copies stop at terrain + 10.
        void TickInsects(float dt)
        {
            List<FxParticle> list = Particles.Particles;
            for (int i = list.Count - 1; i >= 0; i--) {
                FxParticle p = list[i];
                if (p.Definition == ParticleSystem.InsectFall) {
                    // fx_pool10k_cb54_land_on_ground_plus10_and_stop (0x471980)
                    if (p.SkipFirstUpdate) continue;
                    float h = (int)MagicGroundAt((int)p.X, (int)p.Y) + 10;
                    if (p.Height < h) { p.Height = h; p.Vx = p.Vy = p.Vz = 0; p.Definition = ParticleSystem.InsectLanded; }
                    continue;
                }
                if (p.Definition != ParticleSystem.Insect || p.SkipFirstUpdate) continue;
                bool dead = Play.Level != null && (p.X < 256 || p.Y < 256 ||
                    p.X > (Play.Level.Map.Width - 2) * 256 || p.Y > (Play.Level.Map.Height - 2) * 256);
                if (!dead) dead = InsectHit(p, dt);
                if (!dead) dead = p.Expired;
                if (dead) {
                    list.RemoveAt(i);
                    InsectFall(p);
                    continue;
                }
                SteerInsect(p, dt);
            }
        }

        // was: fx_pool10k_cb54_missile_hit_spell12e_damage25_hostile_fx_chance (0x4e42c0): first living body by
        // descending id within 0x95 per axis that fx_missile_hits_obj accepts (owner excluded). Gate
        // npc_archetype_allows_spell(0x12e); a refusal returns fx_missile_hit_check_ground (dies below the
        // terrain). Hit: Air burst 0x45923c of 25 at the insect, then 1 in 10 fx_apply_hostile_actor_effect(10).
        bool InsectHit(FxParticle p, float dt)
        {
            MagicProjectile probe = new MagicProjectile { Owner = p.Owner, X = p.X, Y = p.Y, Height = p.Height,
                Vx = p.Vx, Vy = p.Vy, Vz = p.Vz };
            Fighter hit = null;
            for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                if (GasTouches(probe, Npcs[k], dt)) hit = Npcs[k];
            if (hit == null && GasTouches(probe, Hero, dt)) hit = Hero;
            if (hit == null) return false;
            ActionDef gate = SpellDef(0x12e);
            if (gate == null || !ScrollTargetAllowed(gate, hit))
                return p.Height < MagicGroundAt((int)p.X, (int)p.Y);
            ElementalBurst(hit, SpellRules.Air, InsectDamage, new Vec3(p.X, p.Y, p.Height), p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
            if (GroundRoll(10) == 0) HostileEffect(hit, InsectHostileIntensity);
            return true;
        }

        // was: fx_pool10k_cb60_kill_respawn_copy_falling_to_ground (0x4e4540): a copy with zero velocity, gravity
        // -2, timer 256, lit billboard 0x47c6f4, landing 0x471980.
        void InsectFall(FxParticle dying)
        {
            FxParticle c = Particles.Spawn(ParticleSystem.InsectFall, dying.X, dying.Y, dying.Height);
            if (c == null) return;
            c.Size = dying.Size;
            c.Owner = dying.Owner;
            c.SkipFirstUpdate = true;
        }

        // was: fx_pool10k_cb5c_steer_to_wander_target_retarget_near_obj (0x4e1e20).
        void SteerInsect(FxParticle p, float dt)
        {
            p.Vx = Clamp50((p.Destination.X + GroundRoll(257) - 128 - p.X) * 0.1f);
            p.Vy = Clamp50((p.Destination.Y + GroundRoll(257) - 128 - p.Y) * 0.1f);
            p.Vz = Clamp50((p.Destination.Z + GroundRoll(257) - 128 - p.Height) * 0.1f);
            if (dt < GroundRoll(50))
                return;
            int count = Npcs.Count + 1;
            Fighter o = ObjectAt((int)((long)Play.Rand.Next() * count / 32768));
            if (o != null) {
                float ox = (int)o.Mover.X, oy = (int)o.Mover.Y;
                double dx = p.X - ox, dy = p.Y - oy;
                if ((int)(dx * dx + dy * dy) < 0xffc00) {
                    p.Destination = new Vec3(ox, oy, (int)MagicGroundAt((int)ox, (int)oy) + 100);
                    return;
                }
            }
            float maxX = Play.Level != null ? (Play.Level.Map.Width - 4) * 256 : float.MaxValue;
            float maxY = Play.Level != null ? (Play.Level.Map.Height - 4) * 256 : float.MaxValue;
            Vec3 t = p.Destination;
            if (GroundRoll(2048) < 10) {
                // (5 * eye + look-at) / 6 (doubles 0x3686ae0.., g_camera_a_cur = eye, g_camera_b_cur = look-at)
                Vec3 a = Play.Camera.Eye, b = Play.Camera.Target;
                t.X = Math.Clamp((5 * a.X + b.X) * (1.0f / 6), 1024, maxX);
                t.Y = Math.Clamp((5 * a.Y + b.Y) * (1.0f / 6), 1024, maxY);
                t.Z = (5 * a.Z + b.Z) * (1.0f / 6);
                t.Z = Math.Max(t.Z, (int)MagicGroundAt((int)t.X, (int)t.Y) + 50);
                p.Destination = t;
                return;
            }
            t.X += GroundRoll(2049) - 1024;
            t.Y += GroundRoll(2049) - 1024;
            t.Z += GroundRoll(257) - 128;
            t.X = Math.Clamp(t.X, 1024, maxX);
            t.Y = Math.Clamp(t.Y, 1024, maxY);
            float g = Math.Max((int)MagicGroundAt((int)t.X, (int)t.Y), (int)MagicGroundAt((int)p.X, (int)p.Y));
            t.Z = Math.Clamp(t.Z, g + 50, g + 512);
            p.Destination = t;
        }

        static float Clamp50(float v) { return v > 50 ? 50 : v < -50 ? -50 : v; }

        public void ClearSwarmSpells()
        {
            foreach (ScorchStrip s in ScorchStrips)
                if (s.Sprite != null) Particles.Particles.Remove(s.Sprite);
            ScorchStrips.Clear();
            InsectEmitters.Clear();
        }
    }
}
