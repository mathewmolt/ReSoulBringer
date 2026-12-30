// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // FX_LockDoor RECT: sparks gather from a 100-unit sphere into the rect centre (Barrow of Horath trap door, the
    // Blood Moor). was: fx_pool100_spawn_type2_at_named_rect_sound_2d7 (0x527fb4): centre = pos + size * 0.5,
    // height ground + 200, sound 0x2d7; fx_pool100_spawn_type2 (0x4eebf0) kind 2, rate 5 (0x3689798), radius 100
    // (+0xc), spawn 0x4f1a60 (a random point on the sphere), timer 33 (0x4f3d40), init 0x5287d0.
    public partial class ParticleSystem
    {
        public class LockDoorEmitter
        {
            public float X, Y, Height, Radius = 100, Remaining = 33, Fraction;
            public float Rate = 5;
            public ParticleDefinition Definition = LockDoorSpark;   // the +0x30 init: 0x5287d0, or 0x5286e0 (SpellGlow)
            public byte[] SaveRecord;   // the EMSTART record it was loaded from
            public int Serial;
        }
        public List<LockDoorEmitter> LockDoorEmitters = new List<LockDoorEmitter>();

        // 0x5287d0: record 0x2b8fb5c = page 91 (0,32) 16x16, 8 frames bounced at rate 1 (0x47cad4), size 15..39,
        // velocity 0, target = the emitter point; 0x4f8610 ground kill; +0x48 countdown 33 (0x5288c0), then the
        // steering step 0x5288f0 (v = (v + 0.01 (target - pos)) * 0.85 per update) until within sqrt(10).
        public static readonly ParticleDefinition LockDoorSpark = new ParticleDefinition {
            Address = 0x5287d0, Page = 91, U = 0, V = 32, Width = 16, Height = 16, Frames = 8, FrameRate = 1,
            PingPong = true, Moving = true, GroundKill = true, Lifetime = float.MaxValue };

        // 0x5286e0: the same init with record 0x2b8f91c = page 91 (0,16) 16x16 (size 15 + trunc(rand*25/32768),
        // +0x48 33, 0x47cad0 / 0x5288c0 / 0x4f8610): the target sparks of DoAction 330 (0x409dd0).
        public static readonly ParticleDefinition SpellGlowSpark = new ParticleDefinition {
            Address = 0x5286e0, Page = 91, U = 0, V = 16, Width = 16, Height = 16, Frames = 8, FrameRate = 1,
            PingPong = true, Moving = true, GroundKill = true, Lifetime = float.MaxValue };

        public void LockDoor(int x, int y, int height)
        {
            if (PoolCount() >= EmitterLimit) return;
            LockDoorEmitters.Add(new LockDoorEmitter { X = x, Y = y, Height = height, Serial = emitterSerial++ });
        }

        // The gather at the target of DoAction 330: spell_effect_sparks_on_caster_and_target_glow (0x409dd0) ->
        // fx_pool100_spawn_type2 (0x4eebf0) at the target's ground + 250, rate 5 (float 0x3676ac8), radius 100,
        // timer 33 (0x4f3d40), init 0x5286e0.
        public void SpellGlow(int x, int y, int height)
        {
            if (PoolCount() >= EmitterLimit) return;
            LockDoorEmitters.Add(new LockDoorEmitter { X = x, Y = y, Height = height, Definition = SpellGlowSpark,
                Serial = emitterSerial++ });
        }

        void UpdateLockDoor(float dt, IGroundHeight ground)
        {
            for (int i = LockDoorEmitters.Count - 1; i >= 0; i--) {
                LockDoorEmitter e = LockDoorEmitters[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) {
                    // 0x4f1a60: angles trunc(rand * 6282 / 32768) * 0.001 (a around, b up).
                    double a = Roll(6282) * 0.001, b = Roll(6282) * 0.001;
                    double m = Math.Cos(b);
                    float x = (float)(e.X + Math.Sin(a) * e.Radius * m);
                    float y = (float)(m * (Math.Cos(a) * e.Radius) + e.Y);
                    float z = (float)(e.Radius * Math.Sin(b) + e.Height);
                    if (Particles.Count + GroundSprites.Count >= ParticleLimit) break;
                    FxParticle p = new FxParticle { Definition = e.Definition, X = x, Y = y, Height = z,
                        SkipFirstUpdate = true, Countdown = 33, Destination = new Vec3(e.X, e.Y, e.Height) };
                    p.Size = Roll(25) + 15;
                    Particles.Add(p);
                }
                e.Remaining -= dt;
                if (e.Remaining < 0) LockDoorEmitters.RemoveAt(i);
            }
        }

        // The particle's +0x5c: first the countdown (0x5288c0, arming once it drops below 0), then the steering and
        // arrival test (0x5288f0: distance measured before the velocity step). True: the particle dies.
        bool LockDoorStep(FxParticle p, float dt)
        {
            if (p.Definition != LockDoorSpark && p.Definition != SpellGlowSpark) return false;
            if (p.Countdown >= 0) { p.Countdown -= dt; return false; }
            float dx = p.Destination.X - p.X, dy = p.Destination.Y - p.Y, dz = p.Destination.Z - p.Height;
            p.Vx = (p.Vx + dx * 0.01f) * 0.85f;
            p.Vy = (p.Vy + dy * 0.01f) * 0.85f;
            p.Vz = (p.Vz + dz * 0.01f) * 0.85f;
            return dx * dx + dy * dy + dz * dz < 10;
        }
    }
}
