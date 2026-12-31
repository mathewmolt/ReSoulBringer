// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Magic;
using Soulbringer.Maths;
using Soulbringer.World;
namespace Soulbringer.Fx
{
    // Shared original pool model: animated particle descriptors and owner-attached emitters.
    // Position convention: X, map Y, Height. No renderer or MonoGame dependency.
    public partial class ParticleSystem
    {
        public const int ParticleLimit = 10000, EmitterLimit = 100;
        public List<FxParticle> Particles = new List<FxParticle>();
        public List<ParticleEmitter> Emitters = new List<ParticleEmitter>();
        CrtRandom random = new CrtRandom(1);
        int Roll(int range) { return (int)((long)random.Next() * range / 32768); }

        public FxParticle Spawn(ParticleDefinition definition, float x, float y, float height)
        {
            if (Particles.Count + GroundSprites.Count >= ParticleLimit) return null;
            FxParticle p = new FxParticle();
            p.Definition = definition; p.X = x; p.Y = y; p.Height = height;
            p.Size = definition.Size + Roll((int)definition.SizeRandom);
            Particles.Add(p);
            return p;
        }

        // was: spell_play_cast_effects_from_str (0x4180c0): cycle all school bits until >=5 attempts.
        public void BeginCast(Fighter owner, SpellCast cast)
        {
            uint mask = cast.Action.Flags & 31;
            if (!SpellFxTable.HasCasting(cast.Action.Id, mask)) return;
            int left = 5;
            while (left > 0) {
                for (int i = 0; i < 5; i++) {
                    if ((mask & (1u << i)) == 0) continue;
                    AddEmitter(owner, cast, SpellFxTable.Casting[i], SpellFxTable.Casting[i].EmissionRate, 0, true);
                    left--;
                }
            }
        }
        void AddEmitter(Fighter owner, SpellCast cast, ParticleDefinition definition, float rate, float remaining, bool castDuration)
        {
            if (Emitters.Count >= EmitterLimit) return;
            if (owner == null || owner.Anim.World.Length <= 10) return;
            Emitters.Add(new ParticleEmitter { Owner = owner, Cast = cast, Definition = definition,
                PreviousRightHand = owner.Anim.World[9], PreviousLeftHand = owner.Anim.World[10],
                Rate = rate, Remaining = remaining, CastDuration = castDuration });
        }
        // was: FX_Sprinkle -> 0x52c750: 100 ticks at one emission/tick, alternating animated hands.
        public void Sprinkle(Fighter owner)
        {
            AddEmitter(owner, null, SpellFxTable.Sprinkle, SpellFxTable.Sprinkle.EmissionRate, 100, false);
        }
        // was: 0x407450: 66 FX units, 0.2 emissions/unit, even for a living target.
        public void Recollect(Fighter caster, Fighter target)
        {
            int count = Emitters.Count;
            AddEmitter(caster, null, SpellFxTable.Recollection[0], 0.2f, 66, false);
            if (Emitters.Count > count) Emitters[count].RecollectionTarget = target;
        }
        void RecollectionTrail(FxParticle p, float dt)
        {
            ElementTrail(p, dt, 2);
        }
        // The lit trail callbacks 0x5711f4 / 0x571ba4 / 0x572124 / 0x5726a4 / 0x572c24 (rate 2.0): a still tail entry
        // back along the velocity and a falling spark copied from it, per whole emission.
        void ElementTrail(FxParticle p, float dt, int element)
        {
            float acc = (p.TrailFraction + dt) * 2;
            int count = (int)acc; p.TrailFraction = acc - count;
            for (int i = 0; i < count; i++) {
                float back = dt * i / count;
                FxParticle tail = Spawn(SpellFxTable.ElementTail[element], p.X - p.Vx * back, p.Y - p.Vy * back, p.Height - p.Vz * back);
                if (tail == null) return;
                FxParticle spark = Spawn(MovingTail[element], tail.X, tail.Y, tail.Height);
                if (spark == null) return;
                spark.Size = 25;
                spark.Vx = p.Vx * 0.5f + Roll(33) - 16;
                spark.Vy = p.Vy * 0.5f + Roll(33) - 16;
                spark.Vz = p.Vz * 0.5f + Roll(33) - 16;
            }
        }
        public void Update(float dt, IGroundHeight ground)
        {
            if (dt <= 0 || !float.IsFinite(dt)) return;
            UpdateGroundSprites(dt);
            UpdatePointEmitters(dt);
            UpdateScriptEmitters(dt, ground);
            UpdateHexStonePulses(dt);
            UpdateArea(dt, ground); UpdateGlyph(dt, ground); UpdateWeather(dt, ground);
            UpdateReleaseEmitters(dt, ground);
            for (int i = Particles.Count - 1; i >= 0; i--) {
                FxParticle p = Particles[i]; ParticleDefinition d = p.Definition;
                if (p.Expired) { Particles.RemoveAt(i); continue; }   // owner skipped its hit pass
                if (p.SkipFirstUpdate) { p.SkipFirstUpdate = false; continue; }
                if (d.Moving) {
                    p.X += dt * p.Vx; p.Y += dt * p.Vy; p.Height += dt * p.Vz;
                    p.Vx += dt * p.Ax; p.Vy += dt * p.Ay;
                    p.Vz += dt * (d.Gravity + p.Az);
                }
                if (d.Address == 0x4ee160 || d.Address == 0x4ed6c0) {
                    // 0x4f65f4: per-update steering follows integration, not scaled by dt.
                    p.Vx = (p.Vx + (p.Destination.X - p.X) * 0.01f) * 0.85f;
                    p.Vy = (p.Vy + (p.Destination.Y - p.Y) * 0.01f) * 0.85f;
                    p.Vz = (p.Vz + (p.Destination.Z - p.Height) * 0.01f) * 0.85f;
                    RecollectionTrail(p, dt);
                }
                UpdateScrollParticle(p, dt, ground);
                UpdateReleaseParticle(p, dt, ground);
                UpdateUtilityParticle(p, dt, ground);
                StakeBloodUpdate(p);
                UpdateStatusParticle(p, dt);
                if (LockDoorStep(p, dt)) { Particles.RemoveAt(i); continue; }
                if (ClashSparkDone(p, ground)) { Particles.RemoveAt(i); continue; }
                if (ScriptParticleStep(p, dt, ground)) { Particles.RemoveAt(i); ScriptParticleDied(p, ground); continue; }
                p.Age += dt;
                if (d.DeferExpiry && p.Age >= d.Lifetime) { p.Expired = true; continue; }
                if (((!d.Loop || d.Address == 0x402540 || d.Address == 0x4ea7e0 || d.Address == 0x4eb100 || d.Address == 0x4ebb60) && p.Age >= d.Lifetime) ||
                    (d.GroundKill && ground != null && (int)(p.Height - ground.GroundHeight((int)p.X, (int)p.Y)) < 0))
                {
                    StakeBloodGround(p);
                    ChildGround(p);
                    Particles.RemoveAt(i);
                    ScriptGroundDeath(p, ground);
                    if (d.Address == 0x4f39a0)
                        AddPulseLight(p);
                    if (d.Address == 0x4e9ae0)
                        BoulderSplit(p.X, p.Y, p.Vx, p.Vy, p.Vz, p.Size, ground);
                }
            }
            UpdateFire(dt);
            UpdatePuzzle(dt);
            UpdateLockDoor(dt, ground);
            UpdateFlashes(dt);
            UpdateBladeChains(dt, ground);
            UpdateStatusEmitters(dt, ground);
            UpdatePulseLights(dt);
            for (int i = Emitters.Count - 1; i >= 0; i--) {
                ParticleEmitter e = Emitters[i];
                if (e.Owner == null || (e.CastDuration && (e.Owner.Casting != e.Cast || e.Owner.Anim.Action == null || !e.Owner.Alive()))) {
                    Emitters.RemoveAt(i); continue;
                }
                e.Owner.Anim.Pose(e.Owner.Mover.X, e.Owner.Mover.Y, e.Owner.Mover.Heading, ground);
                if (!e.HasPreviousPose) {
                    e.PreviousRightHand = e.Owner.Anim.World[9]; e.PreviousLeftHand = e.Owner.Anim.World[10];
                    e.HasPreviousPose = true;
                }
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) {
                    if (e.IsPassage) { EmitPassage(e.Owner, e.PassageObjects, ground, e.PassageLevel); continue; }
                    if (e.IsHexStake) { EmitHexStake(e.Owner, ground); continue; }
                    int point = Roll(2) == 0 ? 10 : 9;
                    if (point >= e.Owner.Anim.World.Length) continue;
                    Vec3 pos = e.Owner.Anim.World[point];
                    Fighter target = e.RecollectionTarget;
                    ParticleDefinition definition = target != null ? SpellFxTable.Recollection[Roll(2)] : e.Definition;
                    float x = target != null ? target.Mover.X : pos.X;
                    float y = target != null ? target.Mover.Y : pos.Z;
                    float height = target != null ? (ground != null ? ground.GroundHeight(x, y) : 0) + 50 : pos.Y;
                    if (e.GroundBox) {
                        x = e.Owner.Mover.X + Roll(100) - 50;
                        y = e.Owner.Mover.Y + Roll(100) - 50;
                        height = (ground != null ? ground.GroundHeight(x, y) : 0) + Roll(256);
                    }
                    FxParticle p = Spawn(definition, x, y, height);
                    if (p == null) break;
                    p.SourcePoint = point;
                    if (target != null) {
                        p.Destination = new Vec3(pos.X, pos.Z, pos.Y);
                        p.Vx = Roll(41) - 20; p.Vy = Roll(41) - 20; p.Vz = Roll(41) - 20;
                    } else {
                        p.Vx = Roll((int)e.Definition.VelocityRandom) + e.Definition.VelocityBias;
                        p.Vy = Roll((int)e.Definition.VelocityRandom) + e.Definition.VelocityBias;
                        p.Vz = Roll((int)e.Definition.VelocityRandom) + e.Definition.VelocityBias;
                    }
                    if (e.GroundBox) {
                        double dx = e.Owner.Mover.X - x, dy = e.Owner.Mover.Y - y;
                        double dz = (ground != null ? ground.GroundHeight(x, y) : 0) + 128 - height;
                        double length = System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (length > 0) { p.Vx = (int)(3 * dx / length); p.Vy = (int)(3 * dy / length); }
                        p.Vz = 1;
                    }
                    if (e.CastDuration) {
                        // 0x4f15b0: inherit current minus previous hand position, without dividing by dt.
                        Vec3 previous = point == 9 ? e.PreviousRightHand : e.PreviousLeftHand;
                        p.Vx += pos.X - previous.X; p.Vy += pos.Z - previous.Z; p.Vz += pos.Y - previous.Y;
                    }
                }
                e.PreviousRightHand = e.Owner.Anim.World[9]; e.PreviousLeftHand = e.Owner.Anim.World[10];
                if (!e.CastDuration) { e.Remaining -= dt; if (e.Remaining < 0) Emitters.RemoveAt(i); }
            }
        }
        // was: 0x574d40 and 0x5711f4..0x572c24. Interpolate emissions over the travelled segment.
        public void Trail(MagicProjectile projectile, float dt)
        {
            if (projectile.ActionId == 0x121) { FireballTrail(projectile, dt); return; }
            if (projectile.ActionId == 0x14b) { ArrowTrail(projectile, Soulbringer.Magic.SpellRules.Water, dt); return; }
            if (projectile.ActionId == 0x14c) { ArrowTrail(projectile, Soulbringer.Magic.SpellRules.Spirit, dt); return; }
            BoltTrail(projectile);
            bool elemental = projectile.ActionId == 0x104;
            if (!elemental && projectile.ActionId != 0x122) return;
            ParticleDefinition d = elemental ? SpellFxTable.ElementTail[projectile.Element] : SpellFxTable.FireTail;
            // Preserve original (fraction + dt) * rate, rather than fraction + dt * rate.
            float acc = (projectile.TrailTime + dt) * d.EmissionRate;
            int count = (int)acc; projectile.TrailTime = acc - count;
            for (int i = 0; i < count; i++) {
                float back = (float)i / count * (elemental ? dt : 1);
                FxParticle p = Spawn(d, projectile.X - projectile.Vx * back, projectile.Y - projectile.Vy * back, projectile.Height - projectile.Vz * back);
                if (p == null) return;
                p.Vx = projectile.Vx; p.Vy = projectile.Vy; p.Vz = projectile.Vz;
                if (!elemental) continue;
                FxParticle spark = Spawn(d, p.X, p.Y, p.Height);
                if (spark == null) return;
                // Same art and age ramp, but the secondary descriptor integrates velocity and gravity.
                spark.Definition = MovingTail[projectile.Element]; spark.Size = 25;
                spark.Vx = projectile.Vx * 0.5f + Roll(33) - 16;
                spark.Vy = projectile.Vy * 0.5f + Roll(33) - 16;
                spark.Vz = projectile.Vz * 0.5f + Roll(33) - 16;
            }
        }
        static readonly ParticleDefinition[] MovingTail = BuildMovingTails();
        static ParticleDefinition[] BuildMovingTails()
        {
            ParticleDefinition[] result = new ParticleDefinition[5];
            for (int i = 0; i < 5; i++) {
                ParticleDefinition d = SpellFxTable.ElementTail[i];
                result[i] = new ParticleDefinition { Address = d.Address, Page = d.Page, U = d.U, V = d.V,
                    Size = 25, FrameRate = d.FrameRate, Lifetime = d.Lifetime, Moving = true, Gravity = -2, GroundKill = true, Oriented = d.Oriented };
            }
            return result;
        }
        public void Impact(MagicProjectile p)
        {
            if (p.ActionId != 0x122 && p.ActionId != 0x104) return;
            for (int i = 0; i < SpellFxTable.FireImpact.BurstCount; i++) {
                FxParticle spark = Spawn(SpellFxTable.FireImpact, p.X, p.Y, p.Height);
                if (spark == null) return;
                spark.Vx = Roll(31) - 15; spark.Vy = Roll(31) - 15;
                // Original uses trunc(rand * -2 / 32768), so this component is 0 or -1.
                spark.Vz = (int)(random.Next() * -2.0 / 32768);
            }
        }
    }
}
