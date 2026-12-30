// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Fx
{
    // The jet puzzles' spark fountains (FX_PuzzleManifest / FX_PuzzleFreeze / FX_PuzzleBurn).
    // was: fx_spawn_particle_at_named_rect_center (0x5f5284) / _b (0x5f5374) / _c (0x5f5464) ->
    // fx_spawn_particle_at_with_sound (0x4c5484) / _b (0x4c55c4) / _c (0x4c5704): one g_fx_particles point emitter
    // (fx_spawn_particle_at 0x4eee40: kind 0, no owner, spawn callback 0x4f2760) at the rect centre, height
    // ground(rect corner) + 250, rate 3 (0x3681238 / 40 / 48), timer 66 FX ticks (0x4f3d40), the rect's angle in +0xc,
    // init 0x51d220 / 0x51d490 / 0x51d700.
    public enum PuzzleJet { Manifest = 0, Freeze = 1, Burn = 2 }

    public partial class ParticleSystem
    {
        public class PuzzleEmitter
        {
            public float X, Y, Height, Angle, Remaining, Fraction;
            public float Rate = PuzzleRate;
            public PuzzleJet Kind;
            public byte[] SaveRecord;   // the EMSTART record it was loaded from (unused bytes written back)
            public int Serial;
        }
        public List<PuzzleEmitter> PuzzleEmitters = new List<PuzzleEmitter>();

        public const float PuzzleRate = 3, PuzzleTimer = 66;   // 0x3681238 / 0x3681240 / 0x3681248; 0x42840000
        public const int PuzzleHeight = 250;                   // 0xfa above the ground

        // 0x51d220 / 0x51d490 / 0x51d700: UV records 0x2b8f4e4 / 0x2b8f3c4 / 0x2b8f2a4 = page 69 (grid 0x2b8eefc),
        // column 2, rows 5 / 4 / 3. Six frames (+0x34) at 0.5 per tick (+0x3c), aged out by frame (0x4f6f60) = 12
        // ticks; plain billboard 0x47c5f0, integrated by 0x4681c0 with no acceleration, no ground kill (0x468f40).
        public static readonly ParticleDefinition[] PuzzleSpark = {
            PuzzleArt(0x51d220, 160), PuzzleArt(0x51d490, 128), PuzzleArt(0x51d700, 96)
        };
        static ParticleDefinition PuzzleArt(uint address, int v)
        {
            return new ParticleDefinition { Address = address, Page = 69, U = 64, V = v, Frames = 6,
                FrameRate = 0.5f, Lifetime = 12, Size = 0, Moving = true };
        }

        // The sound the command plays at the rect centre: 0x2dc / 0x2db / 0x2da.
        public static int PuzzleSound(PuzzleJet kind)
        {
            return kind == PuzzleJet.Manifest ? 0x2dc : kind == PuzzleJet.Freeze ? 0x2db : 0x2da;
        }

        public void Puzzle(PuzzleJet kind, int x, int y, int height, float angle)
        {
            if (PoolCount() >= EmitterLimit) return;
            PuzzleEmitters.Add(new PuzzleEmitter { X = x, Y = y, Height = height, Angle = angle,
                Remaining = PuzzleTimer, Kind = kind, Serial = emitterSerial++ });
        }

        void UpdatePuzzle(float dt)
        {
            for (int i = PuzzleEmitters.Count - 1; i >= 0; i--) {
                PuzzleEmitter e = PuzzleEmitters[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++)
                    if (!EmitPuzzle(e)) break;
                // 0x4dfc10 emits before the 0x4f3d40 timer callback, including the final tick.
                e.Remaining -= dt;
                if (e.Remaining < 0) PuzzleEmitters.RemoveAt(i);
            }
        }

        // 0x4f2760 allocates at the emitter point (skipping its first update), then the init callback sets the
        // velocity: trunc(rand * 7 / 32768) + 15 * sin(angle) - 3, the same with cos, trunc(rand * 7 / 32768) - 3,
        // and the size trunc(rand * 15 / 32768) + 10 (constants 0x3688b4c.. / 0x3688bb0.. / 0x3688c10..).
        bool EmitPuzzle(PuzzleEmitter e)
        {
            // Not Spawn: its size roll would come before the velocity rolls.
            if (Particles.Count + GroundSprites.Count >= ParticleLimit) return false;
            FxParticle p = new FxParticle { Definition = PuzzleSpark[(int)e.Kind], X = e.X, Y = e.Y, Height = e.Height };
            Particles.Add(p);
            p.SkipFirstUpdate = true;
            p.Vx = (float)(Roll(7) + 15.0 * Math.Sin(e.Angle) - 3.0);
            p.Vy = (float)(Roll(7) + 15.0 * Math.Cos(e.Angle) - 3.0);
            p.Vz = Roll(7) - 3;
            p.Size = Roll(15) + 10;
            return true;
        }
    }
}
