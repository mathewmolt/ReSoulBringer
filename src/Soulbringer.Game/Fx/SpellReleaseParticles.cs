// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // Release (S_) effects of the self/target spells. Emitters are fx_spawn_particle_typed (0x466bbc)
    // entries: behaviour 1 = object point (0x4f14f0), 3 = random mesh point (0x4eeed0),
    // 8 = box on the ground around the owner (0x4f07a0), 9 = animated hand (0x4f15b0).
    public partial class ParticleSystem
    {
        public class ReleaseEmitter
        {
            public Fighter Owner, ParticleOwner;
            public int Behaviour, Spark;
            public float Rate, Fraction, Remaining;
            public ParticleDefinition Aura;
        }
        public List<ReleaseEmitter> ReleaseEmitters = new List<ReleaseEmitter>();
        // True reproduces the original's caster-owned Strength/Rage/Haste sparks (skips OB-005).
        public bool OriginalReleaseOwners;

        // Spark initialisers (+0x30 callbacks).
        public const int SparkRising = 1, SparkHealEarth = 2, SparkHealRecover = 3, SparkPulse = 4;
        // 0x4e6a60 / 0x4e6bc0 / 0x4e6900: page 65 row 3 (record 24 or 30), vz 10..19, size 15..39.
        public static readonly ParticleDefinition RisingStrength = Rising(0x4e6a60, 0);
        public static readonly ParticleDefinition RisingRage = Rising(0x4e6bc0, 0);
        public static readonly ParticleDefinition RisingHaste = Rising(0x4e6900, 192);
        // 0x4f3150 (0x2b8fa3c) / 0x4f2e30 (0x2b8fd9c): page 91 16x16 rows 64 / 80, same init as 0x4f2ca0.
        public static readonly ParticleDefinition HealSpark = BoxSpark(0x4f3150, 64);
        public static readonly ParticleDefinition CauteriseSpark = BoxSpark(0x4f2fc0, 16);
        public static readonly ParticleDefinition RecoverSpark = BoxSpark(0x4f2e30, 80);
        // 0x4f32e0 / 0x4f2b10 (both record 0x2b8fb5c, page 91 row 32): the mana potions' and the haste potion's sparks.
        public static readonly ParticleDefinition ManaSpark = BoxSpark(0x4f32e0, 32);
        public static readonly ParticleDefinition HasteSpark = BoxSpark(0x4f2b10, 32);
        // Type-1 single sprites whose size pulses through 0x4e6640 (1 -> 20 -> 1).
        public static readonly ParticleDefinition StoneSkinAura = Pulse(0x4e5f00, 0, 192, 64);
        public static readonly ParticleDefinition WeakenAura = Pulse(0x4e16d0, 160, 80, 16);
        public static readonly ParticleDefinition SlowAura = Pulse(0x4e1730, 128, 80, 16);
        public static readonly ParticleDefinition FlawAura = Pulse(0x683b50, 144, 80, 16);
        // 0x5b444c / 0x5bb9dc: page 88 (64,96) 32x32, spirals around the target (0x56e520) for 1000 units.
        public static readonly ParticleDefinition ShieldOrb = Orb(35), MinorShieldOrb = Orb(20);
        // 0x541f4c: shield trail spark, page 89 rows 64/80/96, seven frames at 0.2, size 30.
        static readonly ParticleDefinition[] OrbTrail = { OrbSpark(64), OrbSpark(80), OrbSpark(96) };

        public static readonly ParticleDefinition FlamingWeaponSpark = new ParticleDefinition {
            Address = 0x455410, Page = 65, V = 32, Size = 15, SizeRandom = 25,
            Moving = true, Lifetime = 16, FrameRate = 0.5f };
        public static readonly ParticleDefinition PoisonWeaponSpark = new ParticleDefinition {
            Address = 0x455250, Page = 91, U = 128, V = 48, Width = 16, Height = 16,
            Size = 10, SizeRandom = 10, Moving = true, Lifetime = 16, FrameRate = 0.5f };
        static readonly ParticleDefinition PoisonWeaponSparkAlt = new ParticleDefinition {
            Address = 0x455250, Page = 91, U = 128, V = 32, Width = 16, Height = 16,
            Size = 10, SizeRandom = 10, Moving = true, Lifetime = 16, FrameRate = 0.5f };

        public void ElementalShield(Fighter caster, Fighter target, int element, float affinity)
        {
            // 0x5b4630: 1000-unit orbit, size = caster affinity *100, p87 row 160.
            var definition = Orb(affinity * 100);
            definition.Page = 87; definition.U = element * 32; definition.V = 160;
            FxParticle p = Spawn(definition, caster.Mover.X, caster.Mover.Y, caster.Mover.Z);
            if (p != null) { p.Owner = target; p.OrbitTime = Roll(1000); }
        }

        // was: fx_spawn_particle_custom (0x584038), reached from fx_queue_object_effect_entry (0x41ac00) when b > 0
        // (Scorch): behaviour 8, rate 0.4 (float 0x368ec7c), timer = the entry's value, init 0x597ff0.
        public const int SparkBurn = 8;
        public void Burn(Fighter target, float ticks)
        {
            AddRelease(target, 8, SparkBurn, 0.4f, ticks);
        }

        public void RestInPeace(Fighter caster, Fighter target)
        {
            int count = ReleaseEmitters.Count;
            AddRelease(caster, 8, 7, 0.2f, 990);
            if (ReleaseEmitters.Count > count) ReleaseEmitters[count].ParticleOwner = target;
        }

        static ParticleDefinition Rising(uint address, int u)
        {
            return new ParticleDefinition { Address = address, Page = 65, U = u, V = 96,
                Size = 15, SizeRandom = 25, FrameRate = 0.5f, Lifetime = 16, Moving = true };
        }
        static ParticleDefinition BoxSpark(uint address, int row)
        {
            return new ParticleDefinition { Address = address, Page = 91, V = row, Width = 16, Height = 16,
                Size = 50, FrameRate = 0.5f, Lifetime = 16, Moving = true, Gravity = 0.4f, GroundKill = true, Oriented = true };
        }
        static ParticleDefinition Pulse(uint address, int u, int v, int extent)
        {
            return new ParticleDefinition { Address = 0x4e6640, Page = 91, U = u, V = v, Width = extent, Height = extent,
                Frames = 1, FrameRate = 0, Size = 1, Lifetime = 1000 };
        }
        static ParticleDefinition Orb(float size)
        {
            return new ParticleDefinition { Address = 0x56e520, Page = 88, U = 64, V = 96, Frames = 1,
                FrameRate = 0, Size = size, Lifetime = 1000 };
        }
        static ParticleDefinition OrbSpark(int row)
        {
            return new ParticleDefinition { Address = 0x541f4c, Page = 89, V = row, Width = 16, Height = 16,
                Frames = 7, FrameRate = 0.2f, Size = 30, Lifetime = 35 };
        }

        public void AddRelease(Fighter owner, int behaviour, int spark, float rate, float timer, ParticleDefinition aura = null)
        {
            if (owner == null || owner.Anim == null || Emitters.Count + ReleaseEmitters.Count >= EmitterLimit) return;
            ReleaseEmitters.Add(new ReleaseEmitter { Owner = owner, Behaviour = behaviour, Spark = spark, Rate = rate, Remaining = timer, Aura = aura });
        }

        // Returns false for spells whose release has no particle emitter of its own.
        public bool Release(int spell, Fighter caster, Fighter target)
        {
            // The original spawns these for the target, then reassigns the owner to the caster (OB-005).
            Fighter spark = OriginalReleaseOwners ? caster : OriginalBugFixes.StatReleaseOwner(spell, caster, target);
            switch (spell) {
                case 0x11f: AddRelease(spark, 9, SparkRising, 0.4f, 1980); return true;      // Strength 0x405020
                case 0x105: AddRelease(spark, 1, SparkRising, 0.4f, 1980); return true;      // Rage 0x406b00
                case 0x10a: AddRelease(spark, 3, SparkRising, 0.4f, 1980); return true;      // Haste 0x406c70
                case 0x10e: AddRelease(target, 8, SparkPulse, 0.4f, 1980, StoneSkinAura); return true;       // Stone Skin 0x406fc0
                case 0x106: AddRelease(target, 8, SparkPulse, 0.4f, 1000, WeakenAura); return true; // 0x407eb0
                case 0x136: AddRelease(target, 8, SparkPulse, 0.4f, 1000, SlowAura); return true;   // 0x408010
                case 0x139: AddRelease(target, 8, SparkPulse, 0.4f, 1000, FlawAura); return true;   // 0x6916a0
                case 0x129: AddRelease(caster, 2, 6, 0.4f, 1980, FlamingWeaponSpark); return true;
                case 0x13c: AddRelease(caster, 2, 6, 0.4f, 1980, PoisonWeaponSpark); return true;
                case 0x119: AddRelease(target, 8, SparkHealEarth, 0.5f, 100); return true; // Regenerate 0x408760
                case 0x146: AddRelease(target, 8, SparkHealRecover, 0.5f, 100); return true; // Cure 0x4083b0
                case 0x120:
                    AddRelease(target, 8, SparkHealEarth, 0.5f, 100);
                    AddRelease(target, 8, 5, 0.5f, 100, CauteriseSpark); return true;
                case 0x140: AddRelease(target, 8, SparkHealEarth, 0.5f, 100); return true;    // Minor Heal 0x4074e0
                case 0x142: for (int i = 0; i < 2; i++) AddRelease(target, 8, SparkHealEarth, 0.5f, 100); return true;
                case 0x143: for (int i = 0; i < 4; i++) AddRelease(target, 8, SparkHealEarth, 0.5f, 100); return true;
                case 0x109:                                                                   // Recover 0x408170
                    AddRelease(target, 8, SparkHealRecover, 0.5f, 100);
                    AddRelease(target, 8, SparkHealEarth, 0.5f, 100); return true;
                case 0x11c: case 0x112: {                                                     // Shield / Minor Shield
                    FxParticle p = Spawn(spell == 0x11c ? ShieldOrb : MinorShieldOrb, caster.Mover.X, caster.Mover.Y, caster.Mover.Z);
                    if (p != null) p.Owner = target;
                    return true;
                }
            }
            return false;
        }

        void UpdateReleaseEmitters(float dt, IGroundHeight ground)
        {
            for (int i = ReleaseEmitters.Count - 1; i >= 0; i--) {
                ReleaseEmitter e = ReleaseEmitters[i];
                // 0x4f3d40 checks the +0x18 timer before emission and keeps it when it would go negative.
                if (e.Owner == null || e.Remaining - dt < 0) { ReleaseEmitters.RemoveAt(i); continue; }
                e.Remaining -= dt;
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) EmitRelease(e, ground);
            }
        }

        void EmitRelease(ReleaseEmitter e, IGroundHeight ground)
        {
            Fighter o = e.Owner;
            float x, y, z;
            if (e.Behaviour == 2) {
                float[] grip = new float[3], tip = new float[3];
                Soulbringer.Combat.WeaponReach.Blade(o.Anim.Player.Current, o.Anim.Player.Time, o.Blade, grip, tip);
                float f = Roll(100) * 0.01f;
                float forward = tip[0] + (grip[0] - tip[0]) * f;
                float height = tip[1] + (grip[1] - tip[1]) * f;
                float side = tip[2] + (grip[2] - tip[2]) * f;
                float sh = (float)Math.Sin(o.Mover.Heading), ch = (float)Math.Cos(o.Mover.Heading);
                x = o.Mover.X + forward * sh - side * ch;
                y = o.Mover.Y + forward * ch + side * sh;
                z = o.Mover.Z + height;
            } else if (e.Behaviour == 8) {
                x = o.Mover.X + Roll(100) - 50; y = o.Mover.Y + Roll(100) - 50;
                z = (ground != null ? ground.GroundHeight(x, y) : 0) + Roll(256);
            } else {
                o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);
                Vec3[] w = o.Anim.World;
                int point = e.Behaviour == 2 ? 33 : e.Behaviour == 9 ? (Roll(2) != 0 ? 9 : 10) : e.Behaviour == 3 ? Roll(w.Length) : 0;
                if (point >= w.Length) return;
                x = w[point].X; y = w[point].Z; z = w[point].Y;
            }
            ParticleDefinition d;
            switch (e.Spark) {
                case SparkRising: d = e.Behaviour == 9 ? RisingStrength : e.Behaviour == 1 ? RisingRage : RisingHaste; break;
                case SparkHealEarth: d = HealSpark; break;
                case SparkHealRecover: d = RecoverSpark; break;
                default: d = e.Aura ?? StoneSkinAura; break;
            }
            if (e.Spark == 7) d = Pulse(0x4e5e30, 128 + Roll(8) * 16, 16, 16);
            if (e.Spark == SparkBurn) {
                // 0x597ff0: velocity 0, z acceleration +0.4 (+0x20), size 40 + trunc(rand*20/32768).
                FxParticle b = Spawn(BurnSpark, x, y, z);
                if (b != null) b.Owner = e.ParticleOwner ?? o;
                return;
            }
            if (e.Spark == 6 && d == PoisonWeaponSpark && Roll(2) != 0) d = PoisonWeaponSparkAlt;
            FxParticle p = Spawn(d, x, y, z);
            if (p == null) return;
            p.Owner = e.ParticleOwner ?? o;
            if (e.Spark == 6) p.Vz = Roll(10) + 10;
            else if (e.Spark == SparkRising) {
                p.Vz = Roll(10) + 10;
            } else if (e.Spark == SparkPulse || e.Spark == 7) {
                p.Size = 1; p.OrbitTime = 1; // OrbitTime holds the +0x3c growth rate
            } else {
                // 0x4f3150: toward the owner box centre, length 3, vz fixed at 1.
                double dx = o.Mover.X - x, dy = o.Mover.Y - y;
                double dz = (ground != null ? ground.GroundHeight(x, y) : 0) + 128 - z;
                double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (length > 0) { p.Vx = (int)(3 * dx / length); p.Vy = (int)(3 * dy / length); }
                p.Vz = 1;
            }
        }

        void UpdateReleaseParticle(FxParticle p, float dt, IGroundHeight ground)
        {
            uint a = p.Definition.Address;
            if (a == 0x4e6640) {
                // 0x4e6640: size += 2*dt*rate; above 20 -> 20 and rate -2; below 1 -> dies.
                float size = (dt + dt) * p.OrbitTime + p.Size;
                p.Size = size;
                if (size < 1) p.Age = p.Definition.Lifetime;
                else if (size > 20) { p.Size = 20; p.OrbitTime = -2; }
            } else if (a == 0x56e520 && p.Owner != null) {
                // 0x56e520: radius 50 spiral, 300 units down per 100-unit cycle; 0x571070 trail.
                p.OrbitTime += dt;
                while (p.OrbitTime > 100) p.OrbitTime -= 100;
                float z = ground != null ? ground.GroundHeight(p.X, p.Y) : 0;
                p.Height = 300 - p.OrbitTime * 3 + z;
                double angle = 0.31412598 * p.OrbitTime;
                p.X = p.Owner.Mover.X + (float)(Math.Sin(angle) * 50);
                p.Y = p.Owner.Mover.Y + (float)(Math.Cos(angle) * 50);
                float acc = (p.TrailFraction + dt) * 2;
                int steps = (int)acc; p.TrailFraction = acc - steps;
                if (steps != 0) Spawn(OrbTrail[Roll(3)], (int)p.X, (int)p.Y, (int)p.Height);
            }
        }
    }
}
