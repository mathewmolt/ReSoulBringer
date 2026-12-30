// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        public System.Collections.Generic.List<GroundSprite> GroundSprites = new System.Collections.Generic.List<GroundSprite>();

        void UpdateGroundSprites(float dt)
        {
            for (int i = GroundSprites.Count - 1; i >= 0; i--) {
                GroundSprite p = GroundSprites[i];
                if (p.Fixed) continue;
                float step = p.GrowTime > 0 ? dt / 7 : -dt / 15;
                p.MinX -= step; p.MinY -= step; p.MaxX += step; p.MaxY += step;
                if (p.GrowTime > 0) p.GrowTime -= dt;
                if (p.MinX >= p.MaxX || p.MinY >= p.MaxY) GroundSprites.RemoveAt(i);
            }
        }

        // was: 0x4f5c60: a 1.5-size ground rectangle, followed by 50 units of growth.
        void StakeBloodGround(FxParticle p)
        {
            if ((p.Definition != StakeBlood && p.Definition != StakeBloodTrail) || p.Size == 0) return;
            if (GroundSprites.Count + Particles.Count >= ParticleLimit) return;
            float size = p.Size * 1.5f;
            GroundSprites.Add(new GroundSprite { MinX = (int)(p.X - size), MinY = (int)(p.Y - size),
                MaxX = (int)(p.X + size), MaxY = (int)(p.Y + size) });
        }
        static readonly ParticleDefinition[] StakeSpirit = { StakeSpark(0), StakeSpark(32) };
        static ParticleDefinition StakeSpark(int u)
        {
            return new ParticleDefinition { Address = 0x4ed6c0, Page = 69, U = u, V = 32,
                Frames = 1, FrameRate = 0, Size = 15, SizeRandom = 25, Moving = true,
                GroundKill = true, Lifetime = 200 };
        }
        static readonly ParticleDefinition StakeBlood = new ParticleDefinition {
            Address = 0x45ec3c, Page = 91, U = 129, V = 193, Width = 30, Height = 30,
            Frames = 1, FrameRate = 0, Moving = true, GroundKill = true, Gravity = -2,
            Lifetime = float.MaxValue, Oriented = true };
        static readonly ParticleDefinition StakeBloodTrail = new ParticleDefinition {
            Address = 0x4f66c0, Page = 91, U = 129, V = 193, Width = 30, Height = 30,
            Frames = 1, FrameRate = 0, Moving = true, GroundKill = true, Gravity = -1,
            Lifetime = float.MaxValue };

        // was: 0x5185f4: behaviour-0 spirit emitter and ten blood bursts at limb 11's midpoint.
        public void HexStake(Fighter body, LimbSkeleton skeleton, IGroundHeight ground)
        {
            int count = Emitters.Count;
            AddEmitter(body, null, StakeSpirit[0], 0.2f, 66, false);
            if (Emitters.Count > count) Emitters[count].IsHexStake = true;
            body.Anim.Pose(body.Mover.X, body.Mover.Y, body.Mover.Heading, ground);
            float x = body.Mover.X, y = body.Mover.Y;
            if (skeleton != null && skeleton.Limbs.Count > 11) {
                Limb torso = skeleton.Limbs[11];
                Vec3 a = body.Anim.World[torso.EndA], b = body.Anim.World[torso.EndB];
                x = (int)((a.X + b.X) * 0.5f);
                y = (int)((a.Z + b.Z) * 0.5f);
            }
            float height = (ground != null ? ground.GroundHeight(x, y) : 0) + 50;
            for (int i = 0; i < 10; i++) {
                float dx = Roll(33) - 16, dy = Roll(33) - 16, dz = -(Roll(32) + 64);
                BloodBurst(x, y, height, dx, dy, dz);
            }
        }

        // was: 0x4ed6c0: seek a random point above the corpse, rather than a caster hand.
        void EmitHexStake(Fighter body, IGroundHeight ground)
        {
            float x = body.Mover.X, y = body.Mover.Y;
            float height = (ground != null ? ground.GroundHeight(x, y) : 0) + 50;
            FxParticle p = Spawn(StakeSpirit[Roll(2)], x, y, height);
            if (p == null) return;
            p.Vx = Roll(41) - 20; p.Vy = Roll(41) - 20; p.Vz = Roll(41) - 20;
            p.Destination = new Vec3(x + Roll(512) - 256, y + Roll(512) - 256, height + 2048);
        }

        // was: 0x45ec3c: one clamped parent plus ten scattered children.
        void BloodBurst(float x, float y, float height, float dx, float dy, float dz)
        {
            FxParticle parent = Spawn(StakeBlood, x, y, height);
            if (parent == null) return;
            parent.Vx = Roll(5) - dx - 2; parent.Vy = Roll(5) - dy - 2; parent.Vz = Roll(5) - dz - 2;
            float length = (float)Math.Sqrt(parent.Vx * parent.Vx + parent.Vy * parent.Vy + parent.Vz * parent.Vz);
            if (length > 32) { parent.Vx *= 32 / length; parent.Vy *= 32 / length; parent.Vz *= 32 / length; }
            parent.Size = Roll(15) + 10;
            parent.SourcePoint = 0; // only the parent emits trailing blood
            for (int i = 0; i < 10; i++) {
                FxParticle child = Spawn(StakeBlood, x + Roll(65) - 32, y + Roll(65) - 32, height + Roll(65) - 32);
                if (child == null) return;
                child.Vx = Roll(9) - 4; child.Vy = Roll(9) - 4; child.Vz = Roll(9) - 4;
                child.Size = Roll((int)Math.Max(5, parent.Size));
            }
        }

        // was: 0x4f66c0: quarter-speed child appended on each parent update.
        void StakeBloodUpdate(FxParticle parent)
        {
            if (parent.Definition != StakeBlood || parent.SourcePoint != 0) return;
            FxParticle child = Spawn(StakeBloodTrail, parent.X, parent.Y, parent.Height);
            if (child == null) return;
            child.Vx = parent.Vx * 0.25f; child.Vy = parent.Vy * 0.25f; child.Vz = parent.Vz * 0.25f;
            child.Size = Roll((int)Math.Max(5, parent.Size));
        }
    }
}
