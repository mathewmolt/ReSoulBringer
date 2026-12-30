// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Atmosphere;
using Soulbringer.Formats.Level;
using Soulbringer.Magic;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        public static readonly ParticleDefinition ReadSpark = new ParticleDefinition {
            Address = 0x4f2ca0, Page = 91, V = 48, Width = 16, Height = 16,
            Size = 50, FrameRate = 0.5f, Lifetime = 16, Moving = true,
            Gravity = 0.4f, GroundKill = true, Oriented = true };
        static readonly ParticleDefinition FireballBurst = new ParticleDefinition {
            Address = 0x56ed94, Page = 65, V = 32, Size = 15, SizeRandom = 30,
            FrameRate = 0.15f, Lifetime = 8 / 0.15f, Moving = true, Gravity = -1, GroundKill = true };
        static readonly ParticleDefinition Repel = new ParticleDefinition {
            Address = 0x56ddf0, Page = 91, U = 165, V = 160, Width = 45, Height = 48,
            Frames = 1, FrameRate = 0, Size = 30, Lifetime = 1000 };

        // was: behaviour 8 + 0x4f2ca0, 100 FX ticks, rate .5; every scroll, even a failed quest read.
        public void ScrollRead(Fighter owner)
        {
            int count = Emitters.Count;
            AddEmitter(owner, null, ReadSpark, 0.5f, 100, false);
            if (Emitters.Count > count) Emitters[count].GroundBox = true;
        }

        // was: 0x4f6890: fixed samples along the segment, 35..45 half-size, .6 frame rate.
        void FireballTrail(MagicProjectile missile, float dt)
        {
            float acc = (missile.TrailTime + dt) * 2;
            int count = (int)acc; missile.TrailTime = acc - count;
            for (int i = 0; i < count; i++) {
                float back = (float)i / count;
                var d = new ParticleDefinition { Address = 0x4f6890, Page = 65, V = 32,
                    Size = 35, SizeRandom = 11, FrameRate = 0.6f, Lifetime = 8 / 0.6f };
                Spawn(d, missile.X - missile.Vx * back + Roll(11) - 5,
                    missile.Y - missile.Vy * back + Roll(11) - 5, missile.Height - missile.Vz * back + Roll(11) - 5);
            }
        }

        public void FireballImpact(MagicProjectile missile)
        {
            for (int i = 0; i < 32; i++) {
                FxParticle p = Spawn(FireballBurst, missile.X, missile.Y, missile.Height);
                if (p == null) return;
                p.Vx = Roll(31) - 15; p.Vy = Roll(31) - 15; p.Vz = Roll(31);
            }
        }

        // was: 0x402540. Sixteen seekers, not a damage spell or a modifier.
        public void Fireflies(Fighter owner, IGroundHeight ground, int width, int height)
        {
            for (int i = 0; i < 16; i++) {
                int row = Roll(4);
                ParticleDefinition d = new ParticleDefinition { Address = 0x402540, Page = 71,
                    U = (row & 1) * 128, V = 112 + (row & 1) * 16, Width = 16, Height = 16,
                    Size = 40, Frames = 8, FrameRate = 0.5f, Loop = true, Moving = true,
                    Lifetime = 2000 + Roll(2000) };
                float x = Math.Clamp(owner.Mover.X + Roll(2048) - 1024, 256, (width - 2) * 256);
                float y = Math.Clamp(owner.Mover.Y + Roll(2048) - 1024, 256, (height - 2) * 256);
                float z = ground != null ? ground.GroundHeight(x, y) : 0;
                FxParticle p = Spawn(d, x, y, z);
                if (p == null) return;
                p.Vx = Roll(41) - 20; p.Vy = Roll(41) - 20; p.Vz = Roll(41);
                p.Owner = owner; p.LimitX = (width - 2) * 256; p.LimitY = (height - 2) * 256;
                p.Destination = new Vec3(owner.Mover.X + Roll(256) - 128, owner.Mover.Y + Roll(256) - 128, z + Roll(200) + 50);
            }
        }

        // was: 0x40971c -> 0x4ea7e0. Passage seeks travel rectangles; it never teleports the hero.
        public void Passage(Fighter owner, LevelObjects objects, LevelTerrain level)
        {
            int count = Emitters.Count;
            AddEmitter(owner, null, ReadSpark, 0.2f, 165, false);
            if (Emitters.Count > count) {
                Emitters[count].PassageObjects = objects;
                Emitters[count].PassageLevel = level;
                Emitters[count].IsPassage = true;
            }
        }

        void EmitPassage(Fighter owner, LevelObjects objects, IGroundHeight ground, LevelTerrain level)
        {
            {
                Vec3 hand = owner.Anim.World[Roll(2) == 0 ? 9 : 10];
                ParticleDefinition d = new ParticleDefinition { Address = 0x4ea7e0, Page = 89,
                    V = 64 + Roll(3) * 16, Width = 16, Height = 16, Frames = 7, FrameRate = 0.2f,
                    Size = 30, SizeRandom = 30, Moving = true, Loop = true, Lifetime = 330 };
                FxParticle p = Spawn(d, hand.X, hand.Z, hand.Y);
                if (p == null) return;
                p.Vx = Roll(41) - 20; p.Vy = Roll(41) - 20; p.Vz = Roll(41);
                p.Destination = new Vec3(owner.Mover.X, owner.Mover.Y, owner.Mover.Z + 4000);
                if (objects == null || objects.Tele.Count == 0) return;
                int start = Roll(objects.Tele.Count);
                for (int k = 0; k < objects.Tele.Count; k++) {
                    PointRecord r = objects.Tele[(start + k) % objects.Tele.Count];
                    if (string.IsNullOrEmpty(r.Message) || (r.Message[0] != 't' && r.Message[0] != 'm')) continue;
                    float x = r.X + (r.W >> 1), y = r.Y + (r.H >> 1);
                    if (ground != null && level.RegionAt((int)x, (int)y) != level.RegionAt((int)owner.Mover.X, (int)owner.Mover.Y)) continue;
                    p.Destination = new Vec3(x, y, (ground != null ? ground.GroundHeight(x, y) : 0) + 50);
                    break;
                }
            }
        }

        public void RepelUndead(Fighter owner)
        {
            for (int i = 0; i < 4; i++) {
                FxParticle p = Spawn(Repel, owner.Mover.X, owner.Mover.Y, owner.Mover.Z);
                if (p == null) return;
                p.Owner = owner; p.OrbitTime = Roll(1000);
            }
        }


        // was: 0x5bbcfc: eleven jittered vertices, sprites every 60 world units, five FX ticks.
        public void Lightning(Vec3 source, Vec3 destination, bool banish = false)
        {
            Vec3[] points = new Vec3[11];
            for (int i = 0; i <= 10; i++) {
                float f = i * 0.1f;
                points[i] = new Vec3(source.X + (destination.X - source.X) * f,
                    source.Y + (destination.Y - source.Y) * f, source.Z + (destination.Z - source.Z) * f);
                if (i > 0 && i < 10) {
                    points[i].X += Roll(256) - 128; points[i].Y += Roll(256) - 128; points[i].Z += Roll(256) - 100;
                }
            }
            for (int i = 0; i < 10; i++) {
                float dx = points[i + 1].X - points[i].X, dy = points[i + 1].Y - points[i].Y, dz = points[i + 1].Z - points[i].Z;
                double count = Math.Sqrt(dx * dx + dy * dy + dz * dz) / 60;
                if (count <= 0) continue;
                for (int j = 0; j <= count; j++) {
                    ParticleDefinition d = new ParticleDefinition { Address = banish ? 0x5b1e7cu : 0x5bbcfcu, Page = banish ? 91 : 87,
                        U = Roll(8) * 26, V = banish ? 137 : 234, Width = 25, Height = 25, Frames = 1,
                        FrameRate = 0, Size = 40, Lifetime = 5, Oriented = true };
                    FxParticle p = Spawn(d, points[i].X + (float)(dx * j / count),
                        points[i].Y + (float)(dy * j / count), points[i].Z + (float)(dz * j / count));
                    if (p == null) return;
                    p.Vx = dx * 0.01f; p.Vy = dy * 0.01f; p.Vz = dz * 0.01f;
                }
            }
        }

        void UpdateScrollParticle(FxParticle p, float dt, IGroundHeight ground)
        {
            if (p.Definition.Address == 0x402540 || p.Definition.Address == 0x4ea7e0) {
                p.Vx = (p.Vx + (p.Destination.X - p.X) * 0.01f) * 0.85f;
                p.Vy = (p.Vy + (p.Destination.Y - p.Y) * 0.01f) * 0.85f;
                p.Vz = (p.Vz + (p.Destination.Z - p.Height) * 0.01f) * 0.85f;
                double speed = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy + p.Vz * p.Vz);
                if (speed > 32) { p.Vx *= (float)(32 / speed); p.Vy *= (float)(32 / speed); p.Vz *= (float)(32 / speed); }
                if (p.Definition.Address == 0x402540 && p.Owner != null) {
                    double dx = p.Destination.X - p.X, dy = p.Destination.Y - p.Y;
                    if (dx * dx + dy * dy < 64 * 64) {
                        int span = Roll(3) == 0 ? 256 : 2048;
                        p.Destination.X = Math.Clamp(p.Owner.Mover.X + Roll(span) - span / 2, 256, p.LimitX);
                        p.Destination.Y = Math.Clamp(p.Owner.Mover.Y + Roll(span) - span / 2, 256, p.LimitY);
                        p.Destination.Z = (ground != null ? ground.GroundHeight(p.Destination.X, p.Destination.Y) : 0) + Roll(200) + 50;
                    }
                }
            }
            if (p.Definition.Address == 0x56ddf0 && p.Owner != null) {
                p.OrbitTime = (p.OrbitTime + dt) % 100;
                float z = ground != null ? ground.GroundHeight(p.X, p.Y) : 0;
                p.Height = z + 300 - p.OrbitTime * 3;
                p.X = p.Owner.Mover.X + (float)Math.Sin(p.OrbitTime * 0.31412598) * 100;
                p.Y = p.Owner.Mover.Y + (float)Math.Cos(p.OrbitTime * 0.31412598) * 100;
            }
        }
    }
}
