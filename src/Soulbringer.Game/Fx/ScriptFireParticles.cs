// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        public class FireEmitter
        {
            public float X, Y, Height, Remaining, Fraction;
            public float Rate = 2;
            public ParticleDefinition Definition;
            public byte[] SaveRecord;   // the EMSTART record it was loaded from (unused bytes written back)
            public int Serial;          // pool order (StatusParticles.cs)
            public bool Permanent;      // AddBigFire: callback 0x4f3fc0 (light) never expires
        }
        public List<FireEmitter> FireEmitters = new List<FireEmitter>();
        // 0x4f3470 / 0x4f27d0 / 0x4f2970, UV records 0x2b8cafc / cf7c / d1bc.
        // Flags 0x24: oriented, ground collision, frame-end death; no shade-grid light callback.
        public static readonly ParticleDefinition[] ScriptFire = {
            FireArt(0x4f3470, 0), FireArt(0x4f27d0, 128), FireArt(0x4f2970, 192)
        };
        static ParticleDefinition FireArt(uint address, int v)
        {
            return new ParticleDefinition { Address = address, Page = 65, V = v, Frames = 16,
                FrameRate = 0.5f, Lifetime = 32, Size = 50, Moving = true,
                Gravity = 0.4f, GroundKill = true, Oriented = true };
        }
        // 0x52a418 / 0x529e68 / 0x52a9c8: snapshot ground box, independent of the person's lifetime.
        public void Fire(float x, float y, IGroundHeight ground, int colour, float duration)
        {
            if (PoolCount() >= EmitterLimit) return;
            FireEmitters.Add(new FireEmitter { X = (int)x, Y = (int)y,
                Height = ground != null ? (int)ground.GroundHeight((int)x, (int)y) : 0,
                Remaining = duration, Definition = ScriptFire[colour], Serial = emitterSerial++ });
        }
        // AddBigFire x y: the same box and yellow art (0x4f3470, rate 2.0), but the +0x28 callback is the light
        // 0x4f3fc0, which always returns 0, so the emitter lives until the level unloads. The light itself is a
        // PointLight added by the caller. was: fx_spawn_ground_fire_at_c (0x561468)
        public FireEmitter BigFire(float x, float y, IGroundHeight ground)
        {
            if (PoolCount() >= EmitterLimit) return null;
            FireEmitter e = new FireEmitter { X = (int)x, Y = (int)y,
                Height = ground != null ? (int)ground.GroundHeight((int)x, (int)y) : 0,
                Definition = ScriptFire[0], Permanent = true, Serial = emitterSerial++ };
            FireEmitters.Add(e);
            return e;
        }
        void UpdateFire(float dt)
        {
            for (int i = FireEmitters.Count - 1; i >= 0; i--) {
                FireEmitter e = FireEmitters[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) {
                    float x = e.X - 50 + Roll(100), y = e.Y - 50 + Roll(100);
                    float z = e.Height + 5 + Roll(40);
                    FxParticle p = Spawn(e.Definition, x, y, z);
                    if (p == null) break;
                    double dx = e.X - x, dy = e.Y - y, dz = e.Height + 25 - z;
                    double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (length > 0) { p.Vx = (int)(3 * dx / length); p.Vy = (int)(3 * dy / length); }
                    p.Vz = 1; p.SkipFirstUpdate = true;
                }
                // 0x4dfc10 emits before the 0x4f3d40 timer callback, including the final tick.
                if (e.Permanent) continue;
                e.Remaining -= dt;
                if (e.Remaining < 0) FireEmitters.RemoveAt(i);
            }
        }
    }
}
