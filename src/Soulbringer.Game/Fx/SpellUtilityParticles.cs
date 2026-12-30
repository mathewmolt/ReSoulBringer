// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        // 0x4eb100 / 0x4ebb60: animated p89 seekers; failure seeks 4000 above the PLAYER.
        public void Detection(Fighter caster, Fighter target, Fighter hero, IGroundHeight ground, int spell)
        {
            caster.Anim.Pose(caster.Mover.X, caster.Mover.Y, caster.Mover.Heading, ground);
            Vec3 hand = caster.Anim.World[Roll(2) == 0 ? 9 : 10];
            var d = new ParticleDefinition { Address = spell == 0x130 ? 0x4ebb60u : 0x4eb100u,
                Page = 89, V = 64 + Roll(3) * 16, Width = 16, Height = 16, Frames = 7,
                FrameRate = 0.2f, Size = 30, SizeRandom = 30, Moving = true, Loop = true, Lifetime = 330 };
            FxParticle p = Spawn(d, hand.X, hand.Z, hand.Y);
            if (p == null) return;
            p.Vx = Roll(41) - 20; p.Vy = Roll(41) - 20; p.Vz = Roll(41);
            p.Owner = target;
            p.Destination = new Vec3(hero.Mover.X, hero.Mover.Y,
                (ground != null ? ground.GroundHeight(hero.Mover.X, hero.Mover.Y) : 0) + 4000);
        }

        public void SpotItem(float x, float y, float height)
        {
            // 0x5b4c30: 64 attempts; +-128 x/y, +0..255 z, 7 frames at .05, size 30.
            var d = new ParticleDefinition { Address = 0x5b4c30, Page = 89, V = 64 + Roll(3) * 16,
                Width = 16, Height = 16, Frames = 7, FrameRate = 0.05f, Size = 30, Lifetime = 140 };
            Spawn(d, x + Roll(256) - 128, y + Roll(256) - 128, height + Roll(256));
        }

        void UpdateUtilityParticle(FxParticle p, float dt, IGroundHeight ground)
        {
            uint address = p.Definition.Address;
            if (address != 0x4eb100 && address != 0x4ebb60) return;
            if (p.Owner != null) p.Destination = new Vec3(p.Owner.Mover.X, p.Owner.Mover.Y,
                (ground != null ? ground.GroundHeight(p.Owner.Mover.X, p.Owner.Mover.Y) : 0) + 100);
            p.Vx = (p.Vx + (p.Destination.X - p.X) * 0.01f) * 0.85f;
            p.Vy = (p.Vy + (p.Destination.Y - p.Y) * 0.01f) * 0.85f;
            p.Vz = (p.Vz + (p.Destination.Z - p.Height) * 0.01f) * 0.85f;
            double speed = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy + p.Vz * p.Vz);
            if (speed > 32) { p.Vx *= (float)(32 / speed); p.Vy *= (float)(32 / speed); p.Vz *= (float)(32 / speed); }
            if (p.Age + dt >= 330) p.Age = p.Definition.Lifetime;
        }
    }
}
