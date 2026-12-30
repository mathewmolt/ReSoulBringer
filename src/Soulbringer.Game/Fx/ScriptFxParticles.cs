// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // The scripts' story effects that are emitters of the 100-slot pool (g_fx_particles) feeding the 10k pool:
    // the spirits of FX_RevSpiritTo* / Skorn's death, the Well of Souls fountain, FX_UpgradeSword's bolts,
    // FX_Teleport's gathering ring, FX_CircEffect, the orbs, FX_DustSnow, the miners' sparks and FX_WaterFountain.
    // docs/mechanics/script-fx.md. Emission runs before the 0x4f3d40 timer (0x4dfc10), as for the other emitters.
    public enum ScriptEmitterKind
    {
        Spirit,          // fx_spawn_ground_particle_toward (0x519f6c): point, init 0x51a520
        WellOfSouls,     // fx_spawn_particle_at_named_rect_sound_2e4 (0x523984): box 0x4f2490, init 0x524130
        SwordBolt,       // fx_spawn_player_particle (0x524650) / 0x5245a4: behaviour 2 (0x4f1310), init 0x5246a0
        Teleport,        // fx_spawn_teleport_effect_at (0x560ec8): ring 0x683350, init 0x4f3600
        CircFire,        // fx_spawn_circfire_at_ground (0x52990c): ring 0x683350, init 0x4f3470
        SmellyOrb,       // fx_spawn_particle_at_player_with_sound (0x51be60): point, init 0x51cca0
        PrettyOrb,       // fx_spawn_particle_at_player_with_sound_b (0x51c580): point, init 0x51cfa0
        DustSnow,        // fx_spawn_particle_by_obj_name (0x52c750): behaviour 0 (0x4f18e0), init 0x4f3c20
        Miner,           // 0x51e0c4 / 0x51e034 / SlaverStoneEffect: behaviour 1 (0x4f14f0) or a point, init 0x51e5a0 / 0x51e210
        WaterFountain,   // FX_WaterFountain (0x5beb90): point, init 0x51de80
        RainBeetles,     // fx_spawn_particle_box_above_player (0x520530): box, init 0x520b00 (ScriptFxCreatures.cs)
    }

    public partial class ParticleSystem
    {
        public class ScriptEmitter
        {
            public ScriptEmitterKind Kind;
            public float X, Y, Height;            // the point, the ring centre or the box's near corner
            public float EndX, EndY, EndHeight;   // the box's far corner (0x4f2490: upper bounds excluded)
            public float Radius;                  // the ring's radius (+0xc of a type-4 emitter)
            public float TargetX, TargetY;        // a spirit's target (+0xc / +0x10)
            public int Variant;                   // a spirit's element (+0x14); the miners' init (0 = 0x51e5a0)
            public Fighter Owner;                 // owner emitters (+0x1d)
            public float Rate = 1, Fraction, Remaining;
            public bool Permanent;                // +0x28 = 0x4f4e90: the timer never runs out
            public int Serial;
        }
        public List<ScriptEmitter> ScriptEmitters = new List<ScriptEmitter>();

        ScriptEmitter AddScriptEmitter(ScriptEmitterKind kind, float x, float y, float height, float rate, float timer)
        {
            if (PoolCount() >= EmitterLimit) return null;
            ScriptEmitter e = new ScriptEmitter { Kind = kind, X = x, Y = y, Height = height, Rate = rate,
                Remaining = timer, Serial = emitterSerial++ };
            ScriptEmitters.Add(e);
            return e;
        }

        void UpdateScriptEmitters(float dt, IGroundHeight ground)
        {
            for (int i = 0; i < ScriptEmitters.Count; i++) {
                ScriptEmitter e = ScriptEmitters[i];
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++)
                    if (!EmitScript(e, ground)) break;
            }
            for (int i = ScriptEmitters.Count - 1; i >= 0; i--) {
                ScriptEmitter e = ScriptEmitters[i];
                if (e.Permanent) continue;
                // misc_float_timer18_tick_expired (0x4f3d40): done once the timer would drop below 0.
                if (e.Remaining - dt < 0) ScriptEmitters.RemoveAt(i);
                else e.Remaining -= dt;
            }
        }

        bool Full() { return Particles.Count + GroundSprites.Count >= ParticleLimit; }

        // A fresh 10k-pool entry (+0x35 set: it skips its first update), position only.
        FxParticle Entry(ParticleDefinition d, float x, float y, float height)
        {
            if (Full()) return null;
            FxParticle p = new FxParticle { Definition = d, X = x, Y = y, Height = height, Size = d.Size, SkipFirstUpdate = true };
            Particles.Add(p);
            return p;
        }

        static int GroundAt(IGroundHeight ground, float x, float y)
        {
            return ground != null ? (int)ground.GroundHeight((int)x, (int)y) : 0;
        }

        bool EmitScript(ScriptEmitter e, IGroundHeight ground)
        {
            switch (e.Kind) {
                case ScriptEmitterKind.Spirit: return EmitSpirit(e, ground);
                case ScriptEmitterKind.WellOfSouls: return EmitWell(e);
                case ScriptEmitterKind.SwordBolt: return EmitSwordBolt(e, ground);
                case ScriptEmitterKind.Teleport: return EmitTeleport(e, ground);
                case ScriptEmitterKind.CircFire: return EmitCircFire(e, ground);
                case ScriptEmitterKind.SmellyOrb: return EmitSmelly(e);
                case ScriptEmitterKind.PrettyOrb: return EmitPretty(e);
                case ScriptEmitterKind.DustSnow: return EmitDust(e, ground);
                case ScriptEmitterKind.Miner: return EmitMiner(e, ground);
                case ScriptEmitterKind.WaterFountain: return EmitFountain(e);
                case ScriptEmitterKind.RainBeetles: return EmitBeetle(e);
            }
            return false;
        }

        // ---- spirits: FX_RevSpiritToPerson / FX_RevSpiritToPosid / Skorn's death ----

        // 0x51a520: record 0x2b8cafc + 0x22bc = grid record 247 = page 68 (224, 192), one frame, size 50, plain
        // billboard 0x47c5f0, integrated (0x4681c0) without acceleration, rising at 32 + trunc(rand*32/32768); no ground
        // or age kill. +0x5c by kind (0x52e570 / 0x52e4d0 / 0x52e520 / 0x52e430 / 0x52e480): steer to the target
        // (0x4f65f4), the lit element trail (0x572c24 Fire / 0x572124 Air / 0x5726a4 Earth / 0x5711f4 Spirit /
        // 0x571ba4 Water), then the +0x48 countdown from 132 (dies below 0).
        public static readonly ParticleDefinition SpiritOrb = new ParticleDefinition {
            Address = 0x51a520, Page = 68, U = 224, V = 192, Frames = 1, FrameRate = 0, Size = 50,
            Moving = true, Lifetime = float.MaxValue };
        public const float SpiritCountdown = 132;   // 0x43040000
        public const float SpiritTimer = 10;        // 0x41200000 on the emitter
        public const int SpiritSound = 0x280;
        // The script's kind word (0..4) to the trail's element (SpellRules order Air, Earth, Spirit, Water, Fire).
        public static readonly int[] SpiritElement = { 4, 0, 1, 2, 3 };

        // was: fx_spawn_ground_particle_toward (0x519f6c): a point emitter at the source's ground, rate 1
        // (0x3688970), timer 10, target x / y / kind in +0xc / +0x10 / +0x14.
        public ScriptEmitter Spirit(float x, float y, float targetX, float targetY, int kind, IGroundHeight ground)
        {
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.Spirit, (int)x, (int)y, GroundAt(ground, x, y), 1, SpiritTimer);
            if (e == null) return null;
            e.TargetX = (int)targetX; e.TargetY = (int)targetY; e.Variant = kind;
            return e;
        }

        bool EmitSpirit(ScriptEmitter e, IGroundHeight ground)
        {
            // 0x4f2760 allocates at the emitter point; 0x51a520 then rolls the rise and sets the target (ground + 50).
            FxParticle p = Entry(SpiritOrb, e.X, e.Y, e.Height);
            if (p == null) return false;
            p.Vz = Roll(32) + 32;
            p.Destination = new Vec3(e.TargetX, e.TargetY, GroundAt(ground, e.TargetX, e.TargetY) + 50);
            p.Countdown = SpiritCountdown;
            // a kind outside 0..4 keeps the pool's stale +0x5c in the original; the rebuild gives it no trail
            p.Variant = e.Variant >= 0 && e.Variant < 5 ? SpiritElement[e.Variant] : -1;
            return true;
        }

        // misc_obj_vel_steer_to_target (0x4f65f4) per update (not scaled by dt), the trail, then the countdown.
        bool SpiritStep(FxParticle p, float dt)
        {
            p.Vx = (p.Vx + (p.Destination.X - p.X) * 0.01f) * 0.85f;
            p.Vy = (p.Vy + (p.Destination.Y - p.Y) * 0.01f) * 0.85f;
            p.Vz = (p.Vz + (p.Destination.Z - p.Height) * 0.01f) * 0.85f;
            if (p.Variant >= 0) ElementTrail(p, dt, p.Variant);
            p.Countdown -= dt;
            return 0 > p.Countdown;
        }

        // ---- the Well of Souls ----

        // 0x524130: page 91, 16x16, one of the five element rows (rand 5: 0x2b8f7fc v 48, 0x2b8fb5c v 32, 0x2b8fa3c
        // v 64, 0x2b8fc7c v 0, 0x2b8f91c v 16); 8 frames bounced at 0.4 (0x47cad0, no age kill); gravity -2; size
        // 40 + trunc(rand*30/32768); hit 0x524400 (a living person, else below the ground: dies).
        public static readonly ParticleDefinition[] WellSpark = {
            WellArt(48), WellArt(32), WellArt(64), WellArt(0), WellArt(16)
        };
        static ParticleDefinition WellArt(int v)
        {
            return new ParticleDefinition { Address = 0x524130, Page = 91, U = 0, V = v, Width = 16, Height = 16,
                Frames = 8, FrameRate = 0.4f, PingPong = true, Moving = true, Gravity = -2, GroundKill = true,
                Lifetime = float.MaxValue, Size = 0 };
        }
        public const int WellSound = 0x2e4;

        // was: fx_spawn_particle_at_named_rect_sound_2e4 (0x523984): a box emitter (fx_spawn_particle 0x4eed60)
        // centre -/+ 128 (floats 0x36893c0..cc), ground + 25 .. ground + 1025, rate 1 (0x36893d0), timer callback
        // 0x4f4e90 (never expires): the fountain runs until the level unloads.
        public ScriptEmitter WellOfSouls(double cx, double cy, int ground)
        {
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.WellOfSouls, (int)(cx - 128), (int)(cy - 128), ground + 0x19, 1, 0);
            if (e == null) return null;
            e.EndX = (int)(cx + 128); e.EndY = (int)(cy + 128); e.EndHeight = ground + 0x401;
            e.Permanent = true;
            return e;
        }

        // 0x4f2490: a random integer point of the box (upper bounds excluded).
        void BoxPoint(ScriptEmitter e, out float x, out float y, out float z)
        {
            x = e.X + Roll((int)(e.EndX - e.X));
            y = e.Y + Roll((int)(e.EndY - e.Y));
            z = e.Height + Roll((int)(e.EndHeight - e.Height));
        }

        bool EmitWell(ScriptEmitter e)
        {
            float x, y, z;
            BoxPoint(e, out x, out y, out z);
            if (Full()) return false;
            float vx = Roll(5) - 2, vy = Roll(5) - 2, vz = Roll(64) + 32;
            int colour = Roll(5);
            FxParticle p = Entry(WellSpark[colour], x, y, z);
            p.Vx = vx; p.Vy = vy; p.Vz = vz;
            p.Size = Roll(30) + 40;
            return true;
        }

        // ---- FX_UpgradeSword ----

        // 0x5246a0's bolt sprites: one frame of the variant table 0x20941bc (page 87, u 26n, v 234, 25x25) or
        // 0x20942dc (page 91, u 26n, v 137), oriented 0x4f5a90 by the segment drift, size 40, +0x48 = 5 counted down
        // by 0x47c920, never integrated (0x468f50).
        public static readonly ParticleDefinition[] BoltSpark87 = BoltArt(87, 234);
        public static readonly ParticleDefinition[] BoltSpark91 = BoltArt(91, 137);
        static ParticleDefinition[] BoltArt(int page, int v)
        {
            ParticleDefinition[] r = new ParticleDefinition[8];
            for (int i = 0; i < 8; i++)
                r[i] = new ParticleDefinition { Address = 0x5246a0, Page = page, U = 26 * i, V = v, Width = 25, Height = 25,
                    Frames = 1, FrameRate = 0, Size = 40, Oriented = true, Lifetime = float.MaxValue };
            return r;
        }
        public const float SwordBoltTimer = 165;    // 0x43250000
        public const int SwordSound = 0x2d2;

        // was: fx_spawn_player_particle (0x524650) / fx_spawn_particle_for_named_object_sound_2d2 (0x5245a4):
        // fx_spawn_particle_typed(person, 2, 1.0) (behaviour 2 = 0x4f1310), timer 165, init 0x5246a0.
        public ScriptEmitter SwordBolts(Fighter owner)
        {
            if (owner == null) return null;
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.SwordBolt, 0, 0, 0, 1, SwordBoltTimer);
            if (e != null) e.Owner = owner;
            return e;
        }

        // 0x4f1310: nothing unless the person's weapon is drawn (render_slot_first); else a point at
        // f = trunc(rand*1000/32768) * 0.001 along the weapon part's segment, b + (a - b) f (renderer +0x250 index 0 ->
        // +0x248: a = point 29, b = point 30 of the posed skeleton, as the drawn blade). 0x5246a0 then frees that entry
        // and drops a bolt from 3000 above (x/y -/+ 256) down to it.
        bool EmitSwordBolt(ScriptEmitter e, IGroundHeight ground)
        {
            Fighter o = e.Owner;
            if (o == null || o.Anim == null || !o.WeaponVisible || o.Weapon == null) return true;
            if (Full()) return false;
            o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);
            Vec3[] w = o.Anim.World;
            if (w == null || w.Length <= 30) return true;
            Vec3 a = w[29], b = w[30];
            float f = Roll(1000) * 0.001f;
            Vec3 spark = new Vec3(b.X + (a.X - b.X) * f, b.Z + (a.Z - b.Z) * f, b.Y + (a.Y - b.Y) * f);
            SwordBolt(spark);
            return true;
        }

        // was: fx_pool10k_cb30_spawn_lightning_bolt_from_spark (0x5246a0). 11 points from the spark (i = 0) to
        // (x + rand 512 - 256, y + rand 512 - 256, z + 3000) (i = 10); the nine inner ones jittered rand 256 - 128 on
        // each axis; one variant table for the whole bolt (rand 2: 1 = page 91); each segment filled with an entry
        // every 60 units (t = 0, 1, .. while t <= length / 60), a random variant each, drifting 0.01 * the segment.
        public void SwordBolt(Vec3 spark)
        {
            float ex = Roll(512) + spark.X - 256f;
            float ey = Roll(512) + spark.Y - 256f;
            float ez = spark.Z + 3000f;
            float dx = ex - spark.X, dy = ey - spark.Y, dz = ez - spark.Z;
            Vec3[] pts = new Vec3[11];
            for (int i = 0; i <= 10; i++) {
                float t = i * 0.1f;
                Vec3 p = new Vec3(dx * t + spark.X, dy * t + spark.Y, t * dz + spark.Z);
                if (i != 0 && i != 10) {
                    p.X += Roll(256) - 128;
                    p.Y += Roll(256) - 128;
                    p.Z += Roll(256) - 128;
                }
                pts[i] = p;
            }
            ParticleDefinition[] set = Roll(2) == 1 ? BoltSpark91 : BoltSpark87;
            for (int i = 0; i < 10; i++) {
                Vec3 s = new Vec3(pts[i + 1].X - pts[i].X, pts[i + 1].Y - pts[i].Y, pts[i + 1].Z - pts[i].Z);
                double length = Math.Sqrt((double)s.X * s.X + (double)s.Y * s.Y + (double)s.Z * s.Z) * (1.0 / 60.0);
                if (!(length >= 0)) continue;
                double inv = 1.0 / length;
                double px = pts[i].X, py = pts[i].Y, pz = pts[i].Z, t = 0;
                for (;;) {
                    if (Full()) return;
                    int variant = Roll(8);
                    FxParticle p = new FxParticle { Definition = set[variant], X = (float)px, Y = (float)py, Height = (float)pz,
                        Size = 40, Countdown = 5, SkipFirstUpdate = true, Vx = 0.01f * s.X, Vy = 0.01f * s.Y, Vz = 0.01f * s.Z };
                    Particles.Add(p);
                    double tn = t + 1;
                    bool more = length >= tn;
                    t = tn;
                    px += s.X * inv; py += s.Y * inv; pz += s.Z * inv;
                    if (!more) break;
                }
            }
        }

        static bool IsBoltSpark(ParticleDefinition d) { return d.Address == 0x5246a0; }

        // ---- FX_Teleport / FX_CircEffect: the gathering ring ----

        // 0x4f3600: grid record 16 (pick + 1) of 0x2b8cafc = page 65 (0, 64 / 128 / 192); 9 frames at 0.2 held on the
        // last (0x4f6fa0); size 25 + trunc(rand*10/32768); ground kill 0x4f8610; target (+0x24) the emitter's x / y at
        // its own height; +0x48 = 300 and +0x5c 0x4f6c40: the homing step and a trail entry per update.
        public static readonly ParticleDefinition[] TeleportMote = { MoteArt(64), MoteArt(128), MoteArt(192) };
        static ParticleDefinition MoteArt(int v)
        {
            return new ParticleDefinition { Address = 0x4f3600, Page = 65, U = 0, V = v, Frames = 9, FrameRate = 0.2f,
                Moving = true, GroundKill = true, Lifetime = float.MaxValue, Size = 0 };
        }
        // 0x4f6c40's trail (fx_pool10k_spawn_particle): the mote's art, 8 frames at 0.5 aged out (0x4f6f60, 16 ticks),
        // size 10, ground kill, still.
        public static readonly ParticleDefinition[] TeleportTrail = { MoteTrail(64), MoteTrail(128), MoteTrail(192) };
        static ParticleDefinition MoteTrail(int v)
        {
            return new ParticleDefinition { Address = 0x4f6c40, Page = 65, U = 0, V = v, Frames = 8, FrameRate = 0.5f,
                Lifetime = 16, Size = 10, Moving = true, GroundKill = true };
        }
        public const float TeleportRadius = 1024;   // the 0x400 passed to fx_pool100_spawn_type4
        public const float TeleportTimer = 80;      // 0x42a00000
        public const float TeleportMoteLife = 300;  // 0x43960000
        public const int TeleportSound = 0x2e1;

        // was: fx_spawn_teleport_effect_at (0x560ec8): fx_pool100_spawn_type4 (0x4eeb30) at ground + 300, rate 1
        // (0x368d3e4), radius 1024, timer 80, ring callback 0x683350, init 0x4f3600.
        public ScriptEmitter Teleport(int x, int y, IGroundHeight ground)
        {
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.Teleport, x, y, GroundAt(ground, x, y) + 300, 1, TeleportTimer);
            if (e != null) e.Radius = TeleportRadius;
            return e;
        }

        // fx_pool10k_alloc_at_random_ring_point_below_z (0x683350): angle trunc(rand*6282/32768) * 0.001 on the ring,
        // height ground + trunc(rand * (centre height - ground) / 32768).
        bool RingPoint(ScriptEmitter e, IGroundHeight ground, out float x, out float y, out float z)
        {
            x = y = z = 0;
            if (Full()) return false;
            double a = Roll(6282) * 0.001;
            x = (float)(e.X + Math.Sin(a) * e.Radius);
            y = (float)(Math.Cos(a) * e.Radius + e.Y);
            int h = GroundAt(ground, (int)x, (int)y);
            int t = (int)(e.Height - h);
            z = (int)((long)random.Next() * t / 32768) + h;
            return true;
        }

        bool EmitTeleport(ScriptEmitter e, IGroundHeight ground)
        {
            float x, y, z;
            if (!RingPoint(e, ground, out x, out y, out z)) return false;
            int size = Roll(10);
            int pick = Roll(3);
            FxParticle p = Entry(TeleportMote[pick], x, y, z);
            p.Size = size + 25;
            p.Variant = pick;
            p.Destination = new Vec3(e.X, e.Y, z);
            p.Countdown = TeleportMoteLife;
            return true;
        }

        // fx_pool10k_update_homing_to_origin_spawn_trail_particle (0x4f6c40), per update: countdown (dies below 0),
        // acceleration clamp((target - pos) * 0.02, -2, 2) on x / y, x / y velocity * 0.9, then a trail entry at the
        // truncated position.
        bool TeleportStep(FxParticle p, float dt)
        {
            p.Countdown -= dt;
            if (0 > p.Countdown) return true;
            p.Ax = Clamp2((p.Destination.X - p.X) * 0.02f);
            p.Ay = Clamp2((p.Destination.Y - p.Y) * 0.02f);
            p.Vx *= 0.9f; p.Vy *= 0.9f;
            FxParticle t = Entry(TeleportTrail[p.Variant], (int)p.X, (int)p.Y, (int)p.Height);
            return false;
        }

        static float Clamp2(float v)
        {
            if (2 >= v && -2 > v) return -2;
            return 2 >= v ? v : 2;
        }

        // was: fx_spawn_circfire_at_ground (0x52990c): sound 0x2d1, a type-4 ring of radius v around the ground point,
        // rate 1000 (0x368994c), timer 1, init 0x4f3470 (the yellow script fire of FX_YellowFire).
        public ScriptEmitter CircFire(int x, int y, int radius, IGroundHeight ground)
        {
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.CircFire, x, y, GroundAt(ground, x, y), 1000, 1);
            if (e != null) e.Radius = radius;
            return e;
        }

        // 0x4f3470 (flags 0x24, ScriptFireParticles.cs): rising oriented fire, size 50, the sparks start still.
        bool EmitCircFire(ScriptEmitter e, IGroundHeight ground)
        {
            float x, y, z;
            if (!RingPoint(e, ground, out x, out y, out z)) return false;
            FxParticle p = Spawn(ScriptFire[0], x, y, z);
            if (p == null) return false;
            p.SkipFirstUpdate = true;
            return true;
        }

        // ---- FX_SmellyOrb / FX_PrettyOrb ----

        // 0x51cca0: grid record 88 = page 66 (0, 96); 8 frames at 0.5 aged out (16 ticks); size 15 + rand 25; lit
        // billboard 0x4f59a0; no ground kill; x / y -/+ 128 around the point, velocity (rand 7 - 3, rand 7 - 3, 10 + rand 10).
        public static readonly ParticleDefinition SmellySpark = new ParticleDefinition {
            Address = 0x51cca0, Page = 66, U = 0, V = 96, Frames = 8, FrameRate = 0.5f, Lifetime = 16, Size = 0, Moving = true };
        // 0x51cfa0: grid record 16 * rand 4 = page 65 (0, 0 / 64 / 128 / 192); 8 frames at 0.5 (never aged out,
        // 0x468f40), gravity -2, ground kill, size 10 + rand 15; velocity (rand 31 - 15, rand 31 - 15, 30 + rand 20);
        // +0x5c 0x52e5c0 copies it every update as a still trail entry aged out after 16 ticks.
        public static readonly ParticleDefinition[] PrettySpark = { PrettyArt(0), PrettyArt(64), PrettyArt(128), PrettyArt(192) };
        public static readonly ParticleDefinition[] PrettyTrail = { PrettyCopy(0), PrettyCopy(64), PrettyCopy(128), PrettyCopy(192) };
        static ParticleDefinition PrettyArt(int v)
        {
            return new ParticleDefinition { Address = 0x51cfa0, Page = 65, U = 0, V = v, Frames = 8, FrameRate = 0.5f,
                Loop = true, Moving = true, Gravity = -2, GroundKill = true, Lifetime = float.MaxValue, Size = 0 };
        }
        static ParticleDefinition PrettyCopy(int v)
        {
            return new ParticleDefinition { Address = 0x52e5c0, Page = 65, U = 0, V = v, Frames = 8, FrameRate = 0.5f,
                Lifetime = 16, Moving = true, Gravity = -2, GroundKill = true, Size = 0 };
        }
        public const float OrbTimer = 180;          // 0x43340000
        public const int SmellySound = 0x2df, PrettySound = 0x2d9;

        // was: fx_spawn_particle_at_player_with_sound (0x51be60) / _b (0x51c580): a point emitter at the hero's
        // ground + 1, rate 2.0 (0x3688a84) / 1.0 (0x3688ab4), timer 180.
        public ScriptEmitter Orb(bool pretty, int x, int y, IGroundHeight ground)
        {
            return AddScriptEmitter(pretty ? ScriptEmitterKind.PrettyOrb : ScriptEmitterKind.SmellyOrb, x, y,
                GroundAt(ground, x, y) + 1, pretty ? 1 : 2, OrbTimer);
        }

        bool EmitSmelly(ScriptEmitter e)
        {
            FxParticle p = Entry(SmellySpark, e.X, e.Y, e.Height);
            if (p == null) return false;
            p.X += Roll(256) - 128;
            p.Y += Roll(256) - 128;
            p.Vz = Roll(10) + 10;
            p.Vx = Roll(7) - 3;
            p.Vy = Roll(7) - 3;
            p.Size = Roll(25) + 15;
            return true;
        }

        bool EmitPretty(ScriptEmitter e)
        {
            if (Full()) return false;
            float vx = Roll(31) - 15, vy = Roll(31) - 15, vz = Roll(20) + 30;
            int pick = Roll(4);
            FxParticle p = Entry(PrettySpark[pick], e.X, e.Y, e.Height);
            p.Vx = vx; p.Vy = vy; p.Vz = vz;
            p.Variant = pick;
            p.Size = Roll(15) + 10;
            return true;
        }

        // fx_pool10k_add_template (0x52e5c0): a copy of the spark at rest, aged out.
        void PrettyStep(FxParticle p)
        {
            FxParticle c = Entry(PrettyTrail[p.Variant], p.X, p.Y, p.Height);
            if (c == null) return;
            c.Size = p.Size;
        }

        // ---- FX_DustSnow ----

        // 0x4f3c20 (fx_pool10k_entry_init_by_flags): record 0x2b91210 = snow frame 4, page 68 (132, 4) 24x24; size
        // trunc(rand*5/32768) (0..4); one frame; still, gravity -1; ground kill; no age kill.
        public static readonly ParticleDefinition DustFlake = new ParticleDefinition {
            Address = 0x4f3c20, Page = 68, U = 132, V = 4, Width = 24, Height = 24, Frames = 1, FrameRate = 0, Loop = true,
            Moving = true, Gravity = -1, GroundKill = true, Lifetime = float.MaxValue, Size = 0 };
        public const float DustTimer = 100;
        public const float DustRate = 0.1f;          // float 0x36940bc
        public const int DustSound = 0x2d2;

        // was: FX_DustSnow (0x5beb90) -> fx_spawn_particle_by_obj_name (0x52c750) with the snow template: behaviour 0
        // (0x4f18e0), rate 0.1, timer 100, init 0x4f3c20.
        public ScriptEmitter DustSnow(Fighter owner)
        {
            if (owner == null) return null;
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.DustSnow, 0, 0, 0, DustRate, DustTimer);
            if (e != null) e.Owner = owner;
            return e;
        }

        // 0x4f18e0: one of the person's two cached hand points (renderer +0x254 / +0x258, points 10 / 9).
        bool EmitDust(ScriptEmitter e, IGroundHeight ground)
        {
            Fighter o = e.Owner;
            if (o == null || o.Anim == null) return true;
            if (Full()) return false;
            int point = Roll(2) != 0 ? 10 : 9;
            o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);
            if (point >= o.Anim.World.Length) return true;
            Vec3 w = o.Anim.World[point];
            int size = Roll(5);
            FxParticle p = Entry(DustFlake, w.X, w.Z, w.Y);
            p.Size = size;
            return true;
        }

        // ---- MinerEffect / FreeMinerEffect / SlaverStoneEffect ----

        // 0x51e5a0: record 0x2b8f91c = page 91 (0, 16) 16x16, 8 frames at 0.2 aged out (40 ticks), size 5 + rand 10,
        // rising (z acceleration +0.5), ground kill; the spawn point jittered rand 32 - 16 on each axis.
        public static readonly ParticleDefinition MinerSpark = new ParticleDefinition {
            Address = 0x51e5a0, Page = 91, U = 0, V = 16, Width = 16, Height = 16, Frames = 8, FrameRate = 0.2f,
            Lifetime = 40, Moving = true, Gravity = 0.5f, GroundKill = true, Size = 0 };
        // 0x51e210 (FreeMinerEffect): the same art, size and jitter, but at rest under an acceleration of its own,
        // trunc(trunc(rand*4000/32768) / 1000) - 2 (-2 .. 1) on each axis (floats 0x3688dc0.., doubles 0x3688dc8..).
        public static readonly ParticleDefinition FreeMinerSpark = new ParticleDefinition {
            Address = 0x51e210, Page = 91, U = 0, V = 16, Width = 16, Height = 16, Frames = 8, FrameRate = 0.2f,
            Lifetime = 40, Moving = true, Gravity = 0, GroundKill = true, Size = 0 };
        public const float MinerTimer = 165;        // 0x43250000
        public const float MinerRate = 0.5f;        // 0x3688d84 / 0x3688d7c
        public const float SlaverRate = 2.0f;       // 0x3694130

        // was: fx_spawn_particle_for_named_object_variant (0x51e0c4): behaviour 1 (0x4f14f0, the person's render
        // point), rate 0.5, timer 165, init 0x51e5a0.
        // fx_spawn_particle_for_named_object (0x51e034, FreeMinerEffect): the same with init 0x51e210 (free = true).
        public ScriptEmitter MinerSparks(Fighter owner, float rate, bool free)
        {
            if (owner == null) return null;
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.Miner, 0, 0, 0, rate, MinerTimer);
            if (e == null) return null;
            e.Owner = owner;
            e.Variant = free ? 1 : 0;
            return e;
        }

        // SlaverStoneEffect: the same init on a fixed point (the rebuild's stand-in for object 0x3532c24, see the
        // command).
        public ScriptEmitter MinerSparksAt(float x, float y, float height, float rate)
        {
            return AddScriptEmitter(ScriptEmitterKind.Miner, x, y, height, rate, MinerTimer);
        }

        bool EmitMiner(ScriptEmitter e, IGroundHeight ground)
        {
            float x = e.X, y = e.Y, z = e.Height;
            Fighter o = e.Owner;
            if (o != null) {
                if (o.Anim == null) return true;
                o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);
                if (o.Anim.World == null || o.Anim.World.Length == 0) return true;
                // renderer +0x22c (the object's reference point), approximated by animation point 0 (as EmitStatus)
                Vec3 r = o.Anim.World[0];
                x = r.X; y = r.Z; z = r.Y;
            }
            if (Full()) return false;
            x += Roll(32) - 16;
            y += Roll(32) - 16;
            z += Roll(32) - 16;
            float ax = 0, ay = 0, az = 0;
            if (e.Variant == 1) {
                ax = Roll(4000) / 1000 - 2;
                ay = Roll(4000) / 1000 - 2;
                az = Roll(4000) / 1000 - 2;
            }
            int size = Roll(10) + 5;
            FxParticle p = Entry(e.Variant == 1 ? FreeMinerSpark : MinerSpark, x, y, z);
            p.Ax = ax; p.Ay = ay; p.Az = az;
            p.Size = size;
            return true;
        }

        // ---- FX_WaterFountain ----

        // 0x51de80: record 0x2b913c0 = page 68 (0, 96) 32x32 (the rain streak), one frame, oriented 0x4f5a90, size 25,
        // gravity -2, ground kill; velocity (rand 15 - 7, rand 15 - 7, 15 + rand 15); its death 0x52db70 leaves the
        // rain splash.
        public static readonly ParticleDefinition FountainDrop = new ParticleDefinition {
            Address = 0x51de80, Page = 68, U = 0, V = 96, Frames = 1, FrameRate = 0, Loop = true, Oriented = true,
            Moving = true, Gravity = -2, GroundKill = true, Lifetime = float.MaxValue, Size = 25 };

        // was: FX_WaterFountain x y z (0x5beb90): fx_spawn_particle_at (0x4eee40) at (x, y, z), rate 1 (0x3694138),
        // timer callback 0x4f4e90 (never expires), init 0x51de80.
        public ScriptEmitter WaterFountain(int x, int y, int z)
        {
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.WaterFountain, x, y, z, 1, 0);
            if (e != null) e.Permanent = true;
            return e;
        }

        bool EmitFountain(ScriptEmitter e)
        {
            if (Full()) return false;
            float vx = Roll(15) - 7, vy = Roll(15) - 7, vz = Roll(15) + 15;
            FxParticle p = Entry(FountainDrop, e.X, e.Y, e.Height);
            p.Vx = vx; p.Vy = vy; p.Vz = vz;
            return true;
        }

        // ---- FX_BombExplodes ----

        // fx_rect_record_burst_by_name (0x527254), the burst part: 32 entries at the centre -/+ (32, 32, 16) (rand 64 / 64 /
        // 32), velocity (rand 31 - 15, rand 31 - 15, rand 31), grid record 8 = page 65 (0, 32), 8 frames at 0.25 aged
        // out (32 ticks), gravity -2, size 20 + rand 30, ground kill.
        public static readonly ParticleDefinition BombSpark = new ParticleDefinition {
            Address = 0x527254, Page = 65, U = 0, V = 32, Frames = 8, FrameRate = 0.25f, Lifetime = 32,
            Moving = true, Gravity = -2, GroundKill = true, Size = 0 };

        public void BombBurst(double cx, double cy, double cz)
        {
            for (int n = 0; n < 32; n++) {
                if (Full()) return;
                float x = (float)(Roll(64) + cx - 32);
                float y = (float)(Roll(64) + cy - 32);
                float z = (float)(Roll(32) + cz - 16);
                FxParticle p = Entry(BombSpark, x, y, z);
                p.Vx = Roll(31) - 15;
                p.Vy = Roll(31) - 15;
                p.Vz = Roll(31);
                p.Size = Roll(30) + 20;
            }
        }

        // ---- per-update callbacks ----

        // The script effects' +0x54 / +0x5c work after the integration. True: the particle dies.
        bool ScriptParticleStep(FxParticle p, float dt, IGroundHeight ground)
        {
            ParticleDefinition d = p.Definition;
            if (d == SpiritOrb) return SpiritStep(p, dt);
            if (IsBoltSpark(d)) { p.Countdown -= dt; return 0 > p.Countdown; }
            if (d.Address == 0x4f3600) return TeleportStep(p, dt);
            if (d.Address == 0x51cfa0) { PrettyStep(p); return false; }
            return CreatureStep(p, dt, ground);
        }

        // Death callbacks (+0x60) of the script effects, for any removal.
        void ScriptParticleDied(FxParticle p, IGroundHeight ground)
        {
            CreatureDied(p, ground);
        }

        // Removals by the generic ground / age kill also run the deaths (0x52db70 of the fountain drops).
        void ScriptGroundDeath(FxParticle p, IGroundHeight ground)
        {
            if (p.Definition == FountainDrop) RainSplash(p, ground);
        }

        // fx_pool10k_cb60_kill_spawn_ground_mark (0x52db70): the rain's splash (record 0x2b913e4, page 68 (32, 96)) on
        // the ground + 1, still, half the drop's size, gone after two passes of its +0x48 (0x5753e0; Weather.Splash).
        public static readonly ParticleDefinition FountainSplash = new ParticleDefinition {
            Address = 0x52db70, Page = 68, U = 32, V = 96, Frames = 1, FrameRate = 0, Lifetime = 2, Size = 0 };
        void RainSplash(FxParticle p, IGroundHeight ground)
        {
            FxParticle c = Entry(FountainSplash, (int)p.X, (int)p.Y, GroundAt(ground, (int)p.X, (int)p.Y) + 1);
            if (c != null) c.Size = (int)(p.Size * 0.5);
        }
    }
}
