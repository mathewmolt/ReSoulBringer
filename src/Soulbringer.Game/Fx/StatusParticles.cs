// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // The consumables' person-attached emitters (docs/mechanics/potions.md): the mshrm_trippy daze sparks and the
    // SICKMAN vomit. Both are fx_spawn_particle_typed (0x466bbc) entries of the 100-slot emitter pool (g_fx_particles,
    // saved in EMSTART) with the 0x4f3d40 countdown at +0x18: emission first, then the timer (0x4dfc10).
    public partial class ParticleSystem
    {
        public enum StatusKind { Daze, Vomit, Pax, Spirit }

        public class StatusEmitter
        {
            public Fighter Owner;
            public StatusKind Kind;
            public float Rate, Fraction, Remaining;
            public LimbSkeleton Skeleton;   // vomit: limb 11 (renderer +0x248 index 0xb)
            public byte[] SaveRecord;       // the EMSTART record it was loaded from (unused bytes written back)
            public int Serial;              // pool order (EMSTART order of loaded entries, then creation order)
        }
        public List<StatusEmitter> StatusEmitters = new List<StatusEmitter>();
        int emitterSerial = 1 << 20;

        public const float DazeRate = 0.05f;          // float 0x367d3b4
        public const float DazeTicksPerSecond = 33;   // float 0x367d3b0: timer = duration * 33
        public const float VomitRate = 0.2f;          // float 0x3688c74
        public const float VomitTimer = 40;           // 0x42200000
        public const float VomitDrop = 20;            // float 0x3688c7c: below the emission point
        public const float VomitBlend = 0.7f;         // doubles 0x3687548..70: 0.7 limb-11 point a + 0.3 render point

        // 0x4e64e0: page 91 (210,98) 46x43 (record 0x2b90750, tag byte 0x2b90770 = 0x5b); type 1, lit billboard
        // 0x47c6f4, no integration, size +0x44 = 1 grown by 0x4e6690 (2 * dt * rate, rate 1; at 50 clamped and the
        // rate set to -2; below 1 the spark dies).
        public static readonly ParticleDefinition DazeSpark = new ParticleDefinition {
            Address = 0x4e64e0, Page = 91, U = 210, V = 98, Width = 46, Height = 43,
            Frames = 1, FrameRate = 0, Size = 1, Lifetime = 1000 };
        // 0x4e6380 (Pax's fx_actor_hit_flash_start 0x4f42d8): the daze spark's twin with art record 0x2b90774 =
        // page 91 (212,145) 44x47 (gfx_init_sprite_uv_tables 0x6857bb, tag 0x2b90794 = 0x5b); same jitter, +50,
        // lit billboard 0x47c6f4 and growth 0x4e6690.
        public static readonly ParticleDefinition PaxSpark = new ParticleDefinition {
            Address = 0x4e6380, Page = 91, U = 212, V = 145, Width = 44, Height = 47,
            Frames = 1, FrameRate = 0, Size = 1, Lifetime = 1000 };
        // 0x4e6220 (Secumind's Spirit branch, 0x4e49c0 k 2): the third twin, art record 0x2b90b64 = page 91 (213,192)
        // 43x43 (gfx_init_sprite_uv_tables 0x683ed0, tag 0x2b90b84 = 0x5b); jitter trunc(rand*128/32768)-64 (floats
        // 0x3686d18..24), z + 50 (0x3686d28), lit billboard 0x47c6f4, growth 0x4e6690.
        public static readonly ParticleDefinition SpiritSpark = new ParticleDefinition {
            Address = 0x4e6220, Page = 91, U = 213, V = 192, Width = 43, Height = 43,
            Frames = 1, FrameRate = 0, Size = 1, Lifetime = 1000 };
        // 0x51d9d0: page 91 (168,96) 16x16 (record 0x21f81f8), oriented 0x47c7e0, integrated (0x4681c0) from vz -10
        // with no acceleration, ground kill 0x4f8610, no age kill, size 5..14; +0x5c 0x4f66c0 leaves a child per update.
        public static readonly ParticleDefinition VomitSpark = new ParticleDefinition {
            Address = 0x51d9d0, Page = 91, U = 168, V = 96, Width = 16, Height = 16,
            Frames = 1, FrameRate = 0, Moving = true, GroundKill = true, Lifetime = float.MaxValue, Oriented = true };
        // 0x4f66c0 child: same art, velocity x0.25 (doubles 0x3687b90..a0), accel z -1, plain billboard 0x47c6f0,
        // never ages out (0x468f40), ground kill; its death (+0x60 0x4f5c60) leaves a 1.5-size terrain splat.
        public static readonly ParticleDefinition VomitTrail = new ParticleDefinition {
            Address = 0x4f66c0, Page = 91, U = 168, V = 96, Width = 16, Height = 16,
            Frames = 1, FrameRate = 0, Moving = true, GroundKill = true, Gravity = -1, Lifetime = float.MaxValue };

        int PoolCount()
        {
            return Emitters.Count + ReleaseEmitters.Count + FireEmitters.Count + StatusEmitters.Count + PointEmitters.Count +
                PuzzleEmitters.Count + LockDoorEmitters.Count + ScriptEmitters.Count + Flashes.Count;
        }

        // was: fx_pool100_add_or_extend_actor_status_effect (0x47e998), particle part: an existing daze entry of the
        // owner gets max(old, ticks); otherwise a new behaviour-1 (0x4f14f0) entry, rate 0.05, init 0x4e64e0.
        public void Daze(Fighter owner, float ticks)
        {
            Status(owner, ticks, StatusKind.Daze);
        }

        // was: fx_actor_hit_flash_start (0x4f42d8), particle part: as Daze with init 0x4e6380 (timer intensity * 33).
        public void Pax(Fighter owner, float ticks)
        {
            Status(owner, ticks, StatusKind.Pax);
        }

        // was: 0x4e49c0 k 2 (Secumind Spirit): fx_spawn_particle_typed(id, 1, 0.05) with timer 990 and init 0x4e6220,
        // or an existing 0x4e6220 entry of the person raised to 990 (floats 0x3686c4c / 0x3686c50 / 0x3686c54).
        public void Spirit(Fighter owner, float ticks)
        {
            Status(owner, ticks, StatusKind.Spirit);
        }

        void Status(Fighter owner, float ticks, StatusKind kind)
        {
            if (owner == null)
                return;
            foreach (StatusEmitter e in StatusEmitters)
                if (e.Owner == owner && e.Kind == kind)
                {
                    if (e.Remaining < ticks)
                        e.Remaining = ticks;
                    return;
                }
            if (PoolCount() >= EmitterLimit)
                return;
            StatusEmitters.Add(new StatusEmitter { Owner = owner, Kind = kind, Rate = DazeRate, Remaining = ticks,
                Serial = emitterSerial++ });
        }

        // was: fx_spawn_owned_particle_b12 (0x51d974), particle part: behaviour 12 (0x4f11a0), rate 0.2, timer 40,
        // init 0x51d9d0.
        public void Vomit(Fighter owner, LimbSkeleton skeleton)
        {
            if (owner == null || PoolCount() >= EmitterLimit)
                return;
            StatusEmitters.Add(new StatusEmitter { Owner = owner, Kind = StatusKind.Vomit, Rate = VomitRate,
                Remaining = VomitTimer, Skeleton = skeleton, Serial = emitterSerial++ });
        }

        void UpdateStatusEmitters(float dt, IGroundHeight ground)
        {
            for (int i = StatusEmitters.Count - 1; i >= 0; i--)
            {
                StatusEmitter e = StatusEmitters[i];
                if (e.Owner == null || e.Owner.Anim == null) { StatusEmitters.RemoveAt(i); continue; }
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++)
                    EmitStatus(e, ground);
                // misc_float_timer18_tick_expired (0x4f3d40): done when the timer would go below 0 (left unchanged).
                if (e.Remaining - dt < 0) StatusEmitters.RemoveAt(i);
                else e.Remaining -= dt;
            }
        }

        void EmitStatus(StatusEmitter e, IGroundHeight ground)
        {
            Fighter o = e.Owner;
            o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);   // ground-adjusted joints, as +0x22c (ai 0x10058df0)
            Vec3[] w = o.Anim.World;
            if (w == null || w.Length == 0) return;
            // Renderer +0x22c (the object's reference point) is approximated by animation point 0, as for the
            // release sparks (spell-fx.md).
            Vec3 render = w[0];
            if (e.Kind != StatusKind.Vomit)
            {
                // fx_pool10k_alloc_at_obj_render_point (0x4f14f0) + 0x4e64e0: x/y jitter trunc(rand*128/32768)-64
                // (floats 0x3686d88/8c), z + 50 (float 0x3686d98).
                float x = render.X + Roll(128) - 64;
                float y = render.Z + Roll(128) - 64;
                FxParticle p = Spawn(e.Kind == StatusKind.Pax ? PaxSpark : e.Kind == StatusKind.Spirit ? SpiritSpark : DazeSpark,
                    x, y, render.Y + 50);
                if (p == null) return;
                p.Owner = o;
                p.Size = 1; p.OrbitTime = 1;   // OrbitTime holds the +0x3c growth rate
                return;
            }
            // fx_pool10k_alloc_at_obj_blend_of_joint_11_and_render_point (0x4f11a0): 0.7 * limb 11's point a +
            // 0.3 * render point; then 0x51d9d0: z - 20, velocity (0, 0, -10), size 5 + trunc(rand*10/32768).
            Vec3 joint = render;
            if (e.Skeleton != null && e.Skeleton.Limbs.Count > 11 && e.Skeleton.Limbs[11].EndA < w.Length)
                joint = w[e.Skeleton.Limbs[11].EndA];
            float vx = VomitBlend * joint.X + (1 - VomitBlend) * render.X;
            float vy = VomitBlend * joint.Z + (1 - VomitBlend) * render.Z;
            float vz = VomitBlend * joint.Y + (1 - VomitBlend) * render.Y;
            FxParticle d = Spawn(VomitSpark, vx, vy, vz - VomitDrop);
            if (d == null) return;
            d.Owner = o;
            d.Vz = -10;
            d.Size = 5 + Roll(10);
        }

        // Per-update callbacks of the status sparks: 0x4e6690 for the daze, 0x4f66c0 children for the vomit.
        void UpdateStatusParticle(FxParticle p, float dt)
        {
            ParticleDefinition d = p.Definition;
            if (d == DazeSpark || d == PaxSpark || d == SpiritSpark)
            {
                // fx_entry_bounce_step_clamp50 (0x4e6690)
                float size = (dt + dt) * p.OrbitTime + p.Size;
                p.Size = size;
                if (size < 1) p.Age = d.Lifetime;
                else if (size > 50) { p.Size = 50; p.OrbitTime = -2; }
            }
            else if (d == VomitSpark)
            {
                FxParticle c = Spawn(VomitTrail, p.X, p.Y, p.Height);
                if (c == null) return;
                c.Vx = p.Vx * 0.25f; c.Vy = p.Vy * 0.25f; c.Vz = p.Vz * 0.25f;
                c.Size = (int)((int)Math.Max(p.Size, 5) * (long)random.Next() * (1.0 / 32768));
            }
        }

        // 0x4f5c60 (+0x60 of the 0x4f66c0 children: vomit, Poison Bolt, Fear Bolt; blood has its own): a 1.5-size terrain
        // rectangle, then 50 units of growth.
        void ChildGround(FxParticle p)
        {
            ParticleDefinition d = p.Definition;
            if ((d != VomitTrail && d != PoisonChild && d != FearChild) || p.Size == 0) return;
            if (GroundSprites.Count + Particles.Count >= ParticleLimit) return;
            float size = p.Size * 1.5f;
            GroundSprites.Add(new GroundSprite { MinX = (int)(p.X - size), MinY = (int)(p.Y - size),
                MaxX = (int)(p.X + size), MaxY = (int)(p.Y + size), Page = d.Page, U = d.U, V = d.V, Width = d.Width, Height = d.Height });
        }
    }
}
