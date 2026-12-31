// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Magic;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // Heads and trails of the pool10k spell missiles. UV records from 0x683ed0:
    // 0x2b8dcfc grid = page 67 (32x32 cells), 0x20946f0 / 0x2094714 / 0x2b900fc tagged page 91.
    public partial class ParticleSystem
    {
        // Shards 0x5bb5bc: 0x2b8e1a0 = page 67 cell (1,4), half-size 25, oriented 0x4f5a90, fixed frame.
        public static readonly ParticleDefinition ShardHead = new ParticleDefinition {
            Address = 0x5bb5bc, Page = 67, U = 32, V = 128, Frames = 1, FrameRate = 0, Size = 25, Oriented = true };
        // Poison Bolt 0x5b62bc: 0x20946f0 = page 91 (128,64) 16x16, size 40, oriented 0x47c7e0.
        public static readonly ParticleDefinition PoisonHead = new ParticleDefinition {
            Address = 0x5b62bc, Page = 91, U = 128, V = 64, Width = 16, Height = 16, Frames = 1, FrameRate = 0,
            Size = 40, Oriented = true };
        // Pneumatic Bolt 0x5b60ec: 0x2b8e4dc = page 67 cell (0,7), size 40, plain billboard 0x47c5f0.
        // The head's +0x58 is misc_return_zero, so its own frame never advances.
        public static readonly ParticleDefinition PneumaticHead = new ParticleDefinition {
            Address = 0x5b60ec, Page = 67, U = 0, V = 224, Frames = 1, FrameRate = 0, Size = 40 };
        // 0x52e5c0: stationary copy per update, aged by 0x4f6f60 at the head's 0.25 rate, 8 frames.
        public static readonly ParticleDefinition PneumaticTrail = new ParticleDefinition {
            Address = 0x52e5c0, Page = 67, U = 0, V = 224, Frames = 8, FrameRate = 0.25f, Lifetime = 32, Size = 40 };
        // Boulder 0x5b00bc: 0x2b900fc = page 91 (0,192) 64x64, lit billboard 0x4f4ea0, size 50..149.
        public static readonly ParticleDefinition BoulderHead = new ParticleDefinition {
            Address = 0x5b00bc, Page = 91, U = 0, V = 192, Width = 64, Height = 64, Frames = 1, FrameRate = 0,
            MagnitudeSize = true };
        static readonly ParticleDefinition BoulderPiece = new ParticleDefinition {
            Address = 0x4e9ae0, Page = 91, U = 0, V = 192, Width = 64, Height = 64, Frames = 1, FrameRate = 0,
            Moving = true, Gravity = -2, GroundKill = true, Loop = true };
        // Fear Bolt 0x5b04cc: 0x2094714 = page 91 rect (165,160) 45x48, size 40, oriented 0x47c7e0.
        public static readonly ParticleDefinition FearHead = new ParticleDefinition {
            Address = 0x5b04cc, Page = 91, U = 165, V = 160, Width = 45, Height = 48, Frames = 1, FrameRate = 0,
            Size = 40, Oriented = true };
        // DoAction 331 / 332 (0x40a530 / 0x40a710): 0x2094838 / 0x2094958 = page 71 32x32 cells (0,32) / (0,0),
        // +0x34 8 frames at +0x3c 0.5, size +0x44 40, plain billboard 0x47c5f0. Their +0x58 differ: 331's 0x47cad0
        // bounces the frame (0x47cad4), 332's 0x4f6ef0 wraps it.
        public static readonly ParticleDefinition Bolt331Head = new ParticleDefinition {
            Address = 0x40a530, Page = 71, U = 0, V = 32, Frames = 8, FrameRate = 0.5f, Size = 40, PingPong = true };
        public static readonly ParticleDefinition Bolt332Head = new ParticleDefinition {
            Address = 0x40a710, Page = 71, U = 0, V = 0, Frames = 8, FrameRate = 0.5f, Size = 40 };
        static readonly ParticleDefinition PoisonChild = Child(PoisonHead);
        static readonly ParticleDefinition FearChild = Child(FearHead);

        // 0x4f66c0 children: same art and frame, no age kill, accel z -1, ground kill 0x4f8610, then a splat (ChildGround).
        static ParticleDefinition Child(ParticleDefinition head)
        {
            return new ParticleDefinition { Address = 0x4f66c0, Page = head.Page, U = head.U, V = head.V,
                Width = head.Width, Height = head.Height, Frames = 1, FrameRate = 0,
                Moving = true, Gravity = -1, GroundKill = true, Loop = true };
        }

        // Flare marker 0x5b6640: fx_spawn_particle_at(rate 0.2), init 0x4f39a0, timer 300 (0x4f3d40).
        public class PointEmitter { public float X, Y, Height, Rate, Fraction, Remaining; }
        public System.Collections.Generic.List<PointEmitter> PointEmitters = new System.Collections.Generic.List<PointEmitter>();
        public static readonly ParticleDefinition[] FlareSpark = { FlareSparkArt(0), FlareSparkArt(32) };
        // 0x4f39a0: page 69 records 0x2b8f01c (0,32) / 0x2b8f040 (32,32), fixed frame, accel z -2,
        // no age kill, ground kill 0x4f8610. Its death 0x4f5bd0 is an invisible pulse light (PulseLights.cs).
        static ParticleDefinition FlareSparkArt(int u)
        {
            return new ParticleDefinition { Address = 0x4f39a0, Page = 69, U = u, V = 32, Frames = 1, FrameRate = 0,
                Moving = true, Gravity = -2, GroundKill = true, Loop = true };
        }

        public void FlareFountain(float x, float y, float height)
        {
            if (Emitters.Count + PointEmitters.Count >= EmitterLimit) return;
            PointEmitters.Add(new PointEmitter { X = (int)x, Y = (int)y, Height = (int)height, Rate = 0.2f, Remaining = 300 });
        }

        void UpdatePointEmitters(float dt)
        {
            for (int i = PointEmitters.Count - 1; i >= 0; i--) {
                PointEmitter e = PointEmitters[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) {
                    float vx = Roll(41) - 20, vy = Roll(41) - 20, vz = Roll(32) + 32;
                    ParticleDefinition d = FlareSpark[Roll(2) != 0 ? 0 : 1];
                    FxParticle p = Spawn(d, e.X, e.Y, e.Height);
                    if (p == null) break;
                    p.Vx = vx; p.Vy = vy; p.Vz = vz;
                    p.Size = Roll(25) + 15;
                }
                if (e.Remaining - dt < 0) PointEmitters.RemoveAt(i); else e.Remaining -= dt;
            }
        }

        public static ParticleDefinition BoltHead(int id)
        {
            switch (id) {
                case 0x110: return ShardHead;
                case 0x13e: return PoisonHead;
                case 0x117: return PneumaticHead;
                case 0x11e: return BoulderHead;
                case 0x131: return FearHead;
                case 0x14b: return Bolt331Head;
                case 0x14c: return Bolt332Head;
            }
            return null;
        }

        // The +0x5c callback runs once per pool update, not per FX unit.
        void BoltTrail(MagicProjectile p)
        {
            if (p.ActionId == 0x117) {
                Spawn(PneumaticTrail, p.X, p.Y, p.Height);
                return;
            }
            if (p.ActionId != 0x13e && p.ActionId != 0x131) return;
            FxParticle c = Spawn(p.ActionId == 0x13e ? PoisonChild : FearChild, p.X, p.Y, p.Height);
            if (c == null) return;
            c.Vx = 0.25f * p.Vx; c.Vy = 0.25f * p.Vy; c.Vz = 0.25f * p.Vz;
            // trunc(rand * max(parent size 40, 5) / 32768).
            c.Size = (int)((long)random.Next() * 40 * (1.0 / 32768));
        }

        // Look-at height added by Boulder splits since the camera last took it (TakeCameraBump).
        public float CameraBump;
        public const float CameraBumpAbove = 25;   // float 0x36870c8

        // 0x4e9ae0: on ground, two halves (if half > 10) restart at ground height, bounce at -0.5 vz. Then, for a size
        // above 25, g_camera_b_cur[2] (0x3575f64 + 8, the look-at's current height) += trunc(size): the camera bump. A
        // full pool returns before the bump, as in the original.
        public void BoulderSplit(float x, float y, float vx, float vy, float vz, float size, IGroundHeight ground)
        {
            int half = (int)(size * 0.5);
            for (int i = 0; half > 10 && i < 2; i++) {
                float z = ground != null ? ground.GroundHeight((int)x, (int)y) : 0;
                FxParticle n = Spawn(BoulderPiece, x, y, z);
                if (n == null) return;
                n.Vz = (float)(vz * -0.5);
                n.Vx = Roll(21) - 10 + vx;
                n.Vy = Roll(21) - 10 + vy;
                n.Size = half - Roll(10);
            }
            if (size > CameraBumpAbove) CameraBump += (int)size;
        }

        public float TakeCameraBump()
        {
            float b = CameraBump;
            CameraBump = 0;
            return b;
        }
    }
}
