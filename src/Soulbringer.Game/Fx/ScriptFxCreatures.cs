// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // The scripts' small creatures, all 10k-pool entries (docs/mechanics/script-fx.md): FX_RainBeetles' beetles,
    // PlaceBeehive's swarm, PlaceFFlys' fireflies, PlaceBFlys' butterflies and PlaceFrog's frogs. Their touches of
    // persons (beetle bites, bee stings) and the well sparks' person test are CombatSystem's (CombatScriptFx.cs).
    public partial class ParticleSystem
    {
        // What the creatures look at, set by the owner before each Update: the hero's map point, the camera
        // (g_camera_a_cur eye, g_camera_b_cur look-at) and the map size in cells.
        public Vec3 PlayerPosition, CameraEye, CameraTarget;
        public int MapWidth, MapHeight;
        // Sounds the creatures start (the owner moves them to the session's queue).
        public List<SoundRequest> Sounds = new List<SoundRequest>();

        // ---- FX_RainBeetles ----

        // 0x520b00: record 0x21f81b0 = page 91 (137, 103) 24x24, one frame, lit billboard 0x47c6f0, size 12, falling
        // from rest with z acceleration -1; +0x54 0x520b70 lands it.
        public static readonly ParticleDefinition BeetleFall = new ParticleDefinition {
            Address = 0x520b00, Page = 91, U = 137, V = 103, Width = 24, Height = 24, Frames = 1, FrameRate = 0, Loop = true,
            Size = 12, Moving = true, Gravity = -1, Keyed = true, Lifetime = float.MaxValue };
        // Landed (0x520b70): drawn as a 35-unit ground decal of the same record turned by the heading (0x521c30), no
        // integration, +0x5c the wander 0x5216a0, +0x54 the bite 0x521200.
        public static readonly ParticleDefinition BeetleLanded = new ParticleDefinition {
            Address = 0x520b70, Page = 91, U = 137, V = 103, Width = 24, Height = 24, Frames = 1, FrameRate = 0, Loop = true,
            Keyed = true, Lifetime = float.MaxValue };
        // After a bite (0x521200): the box grown by 5 on every side, still, +0x48 = 330 counted down (0x47c920).
        public static readonly ParticleDefinition BeetleSquashed = new ParticleDefinition {
            Address = 0x521200, Page = 91, U = 137, V = 103, Width = 24, Height = 24, Frames = 1, FrameRate = 0, Loop = true,
            Keyed = true, Lifetime = float.MaxValue };
        public const float BeetleRate = 0.1f;        // 0x3689020
        public const float BeetleTimer = 330;        // 0x43a50000
        public const int BeetleSound = 0x2dd;

        // was: fx_spawn_particle_box_above_player (0x520530): a box emitter (fx_spawn_particle 0x4eed60) from
        // (x - 1024, y - 1024, ground + 2000) to (x + 1024, y + 1024, ground + 2500) around the hero.
        public ScriptEmitter RainBeetles(int x, int y, IGroundHeight ground)
        {
            int h = GroundAt(ground, x, y);
            ScriptEmitter e = AddScriptEmitter(ScriptEmitterKind.RainBeetles, x - 0x400, y - 0x400, h + 2000, BeetleRate, BeetleTimer);
            if (e == null) return null;
            e.EndX = x + 0x400; e.EndY = y + 0x400; e.EndHeight = h + 2500;
            return e;
        }

        bool EmitBeetle(ScriptEmitter e)
        {
            float x, y, z;
            BoxPoint(e, out x, out y, out z);
            return Entry(BeetleFall, x, y, z) != null;
        }

        // fx_pool10k_cb54_land_and_become_wanderer (0x520b70): once trunc(z - ground) <= 0 the beetle sits on the ground,
        // its box (x - 20, y - 20) .. (+35, +35), heading trunc(rand*1000/32768) * 0.0062825196, state rand 4.
        void BeetleLand(FxParticle p, IGroundHeight ground)
        {
            int h = GroundAt(ground, p.X, p.Y);
            if ((int)(p.Height - h) > 0) return;
            p.Height = h;
            p.X -= 20; p.HomeX = p.X + 35;
            p.Y -= 20; p.HomeY = p.Y + 35;
            p.Heading = (float)(Roll(1000) * 0.0062825196);
            p.State = Roll(4);
            p.Definition = BeetleLanded;
            BeetleCorners(p, ground);
        }

        // fx_pool10k_cb5c_wander_and_dart_at_player (0x5216a0), per update: 1 in 50 a new state (0..8); 1 / 2 turn
        // left / right 0.05 rad per tick and step 3 (per update), 3 / 4 and 5 / 6 the same and dart (state 8) once
        // facing the hero within 0.1 rad; 7 / 8 run 5 / 10 per tick along the heading.
        void BeetleWander(FxParticle p, float dt)
        {
            if (!(Roll(50) >= dt))
                p.State = Roll(9);
            const double Turn = 0.05, Full = 6.2825196;
            double h;
            switch ((int)p.State) {
                case 1:
                case 3:
                case 4:
                    h = p.Heading - Turn * dt;
                    p.Heading = (float)h;
                    while (0 > p.Heading) p.Heading = (float)(p.Heading + Full);
                    if ((int)p.State != 1) BeetleFace(p);
                    BeetleStep(p, 3);
                    break;
                case 2:
                case 5:
                case 6:
                    h = Turn * dt + p.Heading;
                    p.Heading = (float)h;
                    while (!(Full >= p.Heading)) p.Heading = (float)(p.Heading - Full);
                    if ((int)p.State != 2) BeetleFace(p);
                    BeetleStep(p, 3);
                    break;
                case 7:
                    BeetleStep(p, 5 * dt);
                    break;
                case 8:
                    BeetleStep(p, 10 * dt);
                    break;
            }
        }

        // The box (both corners) moves by (sin h, cos h) * step.
        void BeetleStep(FxParticle p, float step)
        {
            float dx = (float)(Math.Sin(p.Heading) * step), dy = (float)(Math.Cos(p.Heading) * step);
            p.X += dx; p.HomeX += dx;
            p.Y += dy; p.HomeY += dy;
        }

        // |atan2(corner - hero) + pi - heading| < 0.1: dart (the box's near corner, not its centre, as the original).
        void BeetleFace(FxParticle p)
        {
            double d = Math.Atan2(p.X - (int)PlayerPosition.X, p.Y - (int)PlayerPosition.Y) + 3.1412598 - p.Heading;
            if (0 > d) d = -d;
            if (!(d >= 0.1)) p.State = 8;
        }

        // The ground decal 0x521c30: the record over the entry box (x, y) .. (+0x24, +0x28), turned by the heading
        // about the box centre, its head (the record's bottom edge) forward. Corner heights follow the ground.
        static readonly float[] CornerU = { -1, 1, 1, -1 }, CornerV = { -1, -1, 1, 1 };

        void BeetleCorners(FxParticle p, IGroundHeight ground)
        {
            float cx = (p.X + p.HomeX) * 0.5f, cy = (p.Y + p.HomeY) * 0.5f;
            float half = (p.HomeX - p.X) * 0.5f;
            float s = (float)Math.Sin(p.Heading), c = (float)Math.Cos(p.Heading);
            if (p.Corners == null) p.Corners = new Vec3[4];
            for (int i = 0; i < 4; i++) {
                // right = (cos h, -sin h), forward = (sin h, cos h)
                float x = cx + half * (CornerU[i] * c + CornerV[i] * s);
                float y = cy + half * (-CornerU[i] * s + CornerV[i] * c);
                p.Corners[i] = new Vec3(x, y, GroundAt(ground, x, y) + 1);
            }
        }

        // The squash after a bite (0x521200): the box grows by 5 on every side and stays 330 ticks.
        public void BeetleSquash(FxParticle p, IGroundHeight ground)
        {
            p.X -= 5; p.Y -= 5; p.HomeX += 5; p.HomeY += 5;
            p.Countdown = BeetleTimer;
            p.Definition = BeetleSquashed;
            BeetleCorners(p, ground);
        }

        // ---- PlaceBeehive ----

        // The hive's leader (fx_pool10k_spawn_type1 0x47167c): record 0x3540488 + 0x24 = page 71 (16, 160) 16x16, size
        // 15, lit billboard 0x47c6f0, integrated, +0x5c 0x471e70 (its buzz, the chase step, retargeting).
        public static readonly ParticleDefinition HiveLeader = new ParticleDefinition {
            Address = 0x47167c, Page = 71, U = 16, V = 160, Width = 16, Height = 16, Frames = 1, FrameRate = 0, Loop = true,
            Size = 15, Moving = true, Keyed = true, Lifetime = float.MaxValue };
        // The bees (0x46c658 / fx_pool10k_spawn_type1_scaled 0x470f1c): record 0x3540488 = page 71 (0, 160), size 10,
        // index i in +0x48, +0x5c 0x474160 (chase table[i / 2]), +0x54 0x474700 (Air sting 25), +0x60 0x471780.
        public static readonly ParticleDefinition HiveBee = new ParticleDefinition {
            Address = 0x470f1c, Page = 71, U = 0, V = 160, Width = 16, Height = 16, Frames = 1, FrameRate = 0, Loop = true,
            Size = 10, Moving = true, Keyed = true, Lifetime = float.MaxValue };
        public const int HiveBees = 0x100;
        public const string HiveSound = "IG_319.wav";
        // The swarm's chase table (0x3554d94, 12-byte stride) and the hive point (0x3555998 / 9c / a0).
        public Vec3[] HiveTable = new Vec3[HiveBees];
        public Vec3 HivePoint;

        // was: PlaceBeehive pos z (0x46c658) / PlaceBeehive x y z (0x5beb90): the hive point, the leader, then 255 bees
        // (index 1..255) at the point, all at rest.
        public void Beehive(int x, int y, int z)
        {
            HivePoint = new Vec3(x, y, z);
            FxParticle leader = Entry(HiveLeader, x, y, z);
            if (leader != null) { leader.HomeX = x; leader.HomeY = y; leader.HomeZ = z; leader.Variant = 0; }
            for (int i = 1; i < HiveBees; i++)
                SpawnBee(x, y, z, i);
        }

        FxParticle SpawnBee(float x, float y, float z, int index)
        {
            FxParticle p = Entry(HiveBee, x, y, z);
            if (p != null) p.Variant = index;
            return p;
        }

        // misc_vec3_jitter_chase_step (0x474188) for the leader (scale 0.1), misc_vec3_jitter_chase_table_step (0x4743f8)
        // for bee i (scale 1 / ((i & 7) + 3), towards table[i / 2]): velocity = clamp((rand 257 - 128 + target - pos)
        // * scale, -50, 50) per axis; then table[i] = position.
        void HiveChase(FxParticle p, Vec3 target, double scale)
        {
            p.Vx = HiveClamp((Roll(257) - 128 + target.X - p.X) * scale);
            p.Vy = HiveClamp((Roll(257) - 128 + target.Y - p.Y) * scale);
            p.Vz = HiveClamp((Roll(257) - 128 + target.Z - p.Height) * scale);
            int i = p.Variant & (HiveBees - 1);
            HiveTable[i] = new Vec3(p.X, p.Y, p.Height);
        }

        static float HiveClamp(double v)
        {
            if (!(50 >= v)) return 50;
            if (-50 > v) return -50;
            return (float)v;
        }

        // fx_pool10k_cb_swarm_buzz_and_retarget_around_home (0x471e70), per update.
        void HiveLeaderStep(FxParticle p, float dt, IGroundHeight ground)
        {
            Sounds.Add(new SoundRequest { Name = HiveSound, X = p.X, Y = p.Y, MovingLoop = true });
            HiveChase(p, new Vec3(p.HomeX, p.HomeY, p.HomeZ), 0.1);
            if (Roll(50) > dt) return;
            double dy = HivePoint.Y - (int)PlayerPosition.Y, dx = HivePoint.X - (int)PlayerPosition.X;
            int d2 = (int)(dy * dy + dx * dx);
            int r = Roll(2048);
            p.HomeX += Roll(2049) - 0x400;
            p.HomeY += Roll(2049) - 0x400;
            p.HomeZ += Roll(257) - 0x80;
            if (d2 < r * r && (r & 1) != 0) {
                p.HomeX = (int)PlayerPosition.X;
                p.HomeY = (int)PlayerPosition.Y;
                p.HomeZ = GroundAt(ground, p.HomeX, p.HomeY) + 100;
                return;
            }
            if (d2 > 0x400000 || (r >= 100 && r < 500)) {
                p.HomeX = HivePoint.X; p.HomeY = HivePoint.Y; p.HomeZ = HivePoint.Z;
                return;
            }
            float maxX = MapWidth > 4 ? (MapWidth - 4) << 8 : float.MaxValue;
            float maxY = MapHeight > 4 ? (MapHeight - 4) << 8 : float.MaxValue;
            if (r < 100) {
                // (5 * eye + look-at) / 6, x / y kept on the map, at least ground + 50
                p.HomeX = Math.Max(1024, Math.Min(maxX, (5 * CameraEye.X + CameraTarget.X) * (1.0f / 6)));
                p.HomeY = Math.Max(1024, Math.Min(maxY, (5 * CameraEye.Y + CameraTarget.Y) * (1.0f / 6)));
                p.HomeZ = (5 * CameraEye.Z + CameraTarget.Z) * (1.0f / 6);
                float t = GroundAt(ground, p.HomeX, p.HomeY) + 50;
                if (!(p.HomeZ >= t)) p.HomeZ = t;
                return;
            }
            p.HomeX = Math.Max(1024, Math.Min(maxX, p.HomeX));
            p.HomeY = Math.Max(1024, Math.Min(maxY, p.HomeY));
            int b = Math.Max(GroundAt(ground, p.HomeX, p.HomeY), GroundAt(ground, p.X, p.Y));
            p.HomeZ = Math.Max(b + 50, Math.Min(b + 512, p.HomeZ));
        }

        // fx_pool10k_cb60_kill_respawn_copy_falling_to_ground_and_spawn_type1_scaled (0x471780): a falling copy (the swarm's
        // InsectFall: still, gravity -2, 256 ticks, lands at ground + 10) and a new bee of the same index at the hive.
        public void BeeDied(FxParticle p)
        {
            FxParticle c = Entry(InsectFall, p.X, p.Y, p.Height);
            if (c != null) c.Size = p.Size;
            SpawnBee((int)HivePoint.X, (int)HivePoint.Y, (int)HivePoint.Z, p.Variant);
        }

        // ---- PlaceFFlys / PlaceBFlys ----

        // Fireflies (fx_pool10k_spawn_type8 0x4749ec): record 0x353fdc8 + (i & 3) * 0x120 = page 71 (0, 112) or
        // (128, 128) 16x16, 8 frames, size 20, plain billboard 0x47c5f0; +0x54 0x4755a0 wanders in the 512 box around
        // the spawn point; +0x58 0x47c950 lights them up at random.
        public static readonly ParticleDefinition[] Firefly = { FlyArt(0x4749ec, 0, 112, 20, false), FlyArt(0x4749ec, 128, 128, 20, false) };
        // Butterflies (fx_pool10k_spawn_type8_alt 0x474afc): record 0x353f708 + i * 0x120 = page 71 (128 (i & 1),
        // 64 + 16 (i >> 1)), 8 frames bounced at 2.0 (0x47cad0), size 10, lit billboard 0x47c6f0; +0x54 0x474c00.
        public static readonly ParticleDefinition[] Butterfly = {
            FlyArt(0x474afc, 0, 64, 10, true), FlyArt(0x474afc, 128, 64, 10, true), FlyArt(0x474afc, 0, 80, 10, true),
            FlyArt(0x474afc, 128, 80, 10, true), FlyArt(0x474afc, 0, 96, 10, true), FlyArt(0x474afc, 128, 96, 10, true)
        };
        static ParticleDefinition FlyArt(uint address, int u, int v, float size, bool butterfly)
        {
            return new ParticleDefinition { Address = address, Page = 71, U = u, V = v, Width = 16, Height = 16,
                Frames = 8, FrameRate = butterfly ? 2 : 0.5f, PingPong = butterfly, Loop = !butterfly, Size = size,
                Keyed = butterfly, ManualFrame = true, Lifetime = float.MaxValue };
        }
        public const float FlyBox = 512;     // +0x2c

        // was: fx_spawn_type8_scattered_at (0x46ed68, 8 fireflies) / fx_spawn_type8_alt_scattered_at (0x46ce18,
        // 6 butterflies): each at (x, y) + trunc(rand*2049/32768) - 1024 on its ground, home there, flag 0.
        public void Flies(int x, int y, bool butterflies, IGroundHeight ground)
        {
            int n = butterflies ? 6 : 8;
            for (int i = 0; i < n; i++) {
                int px = x + Roll(2049) - 0x400;
                int py = y + Roll(2049) - 0x400;
                ParticleDefinition d = butterflies ? Butterfly[i] : Firefly[i & 1];
                FxParticle p = Entry(d, px, py, GroundAt(ground, px, py));
                if (p == null) return;
                p.HomeX = px; p.HomeY = py; p.Half = FlyBox;
                p.State = 0;
                p.FrameStep = butterflies ? 2 : 0.5f;
            }
        }

        // 0x4755a0 (fireflies) / 0x474c00 (butterflies): flag 0 -> velocity rand 31 - 15 on each axis, flag 1.
        // Otherwise z += dt vz kept within ground + 32 .. ground + 2048, a candidate x / y = pos + dt v; fireflies
        // speed up x 1.5 per update, butterflies jitter rand 11 - 5; a candidate outside the box clears the flag.
        void FlyStep(FxParticle p, float dt, IGroundHeight ground, bool butterfly)
        {
            if (p.State == 0) {
                p.State = 1;
                p.Vx = Roll(31) - 15;
                p.Vy = Roll(31) - 15;
                p.Vz = Roll(31) - 15;
                return;
            }
            p.Height = dt * p.Vz + p.Height;
            int h = GroundAt(ground, p.X, p.Y);
            float hi = h + 2048, lo = h + 32;
            float z = p.Height;
            float cand = z > hi ? hi : z;
            p.Height = !(cand >= lo) ? lo : hi >= z ? z : hi;
            double cx = (double)dt * p.Vx + p.X, cy = (double)dt * p.Vy + p.Y;
            if (butterfly) {
                p.Vx += Roll(11) - 5;
                p.Vy += Roll(11) - 5;
            } else {
                p.Vx = (float)(p.Vx * 1.5);
                p.Vy = (float)(1.5 * p.Vy);
            }
            if (p.HomeX - p.Half > cx || p.HomeY - p.Half > cy || !(p.HomeX + p.Half >= cx) || !(p.HomeY + p.Half >= cy)) {
                p.State = 0;
                return;
            }
            p.X = (float)cx; p.Y = (float)cy;
        }

        // fx_pool10k_cb58_random_ping_pong_frame_step (0x47c950): resting on frame 0 the firefly lights up (rate +1)
        // when trunc(rand*100/32768) <= the frame's ticks; on frame 7 it dims (rate -1) when trunc(rand*50/32768) <=
        // ticks; otherwise the bounce (misc_frame_pos_bounce_update 0x47cad4). The frame is held in Age / FrameRate.
        void FireflyFrame(FxParticle p, float dt)
        {
            float pos = p.FramePos;
            if (pos == 0) {
                if (Roll(100) > (int)Math.Max(1, dt)) return;
                p.FrameStep = 1;
            } else if (pos == 7) {
                if (Roll(50) > (int)Math.Max(1, dt)) return;
                p.FrameStep = -1;
            }
            FrameBounce(p, dt, 8);
        }

        // misc_frame_pos_bounce_update (0x47cad4): pos += dt * rate; past the last frame or below 0 it is clamped and
        // the rate turns.
        static void FrameBounce(FxParticle p, float dt, int frames)
        {
            int limit = frames - 1;
            float pos = dt * p.FrameStep + p.FramePos;
            if (!(limit > pos)) { p.FrameStep = -p.FrameStep; pos = limit; }
            if (!(pos >= 0)) { pos = 0; p.FrameStep = -p.FrameStep; }
            p.FramePos = pos;
        }

        // ---- PlaceFrog ----

        // Sitting (0x475eb4, 0x476500): record 0x354053c = page 71 (104, 216) 56x40, size 20, lit billboard 0x47c6f0,
        // still; +0x5c 0x476ab0. Hopping (0x476ab0): record 0x3540518 = page 71 (0, 203) 53x53, size 40, oriented lit
        // billboard 0x47c7e0, integrated with gravity -2, +0x54 0x476500 lands it at ground + 20.
        public static readonly ParticleDefinition FrogSitting = new ParticleDefinition {
            Address = 0x475eb4, Page = 71, U = 104, V = 216, Width = 56, Height = 40, Frames = 1, FrameRate = 0, Loop = true,
            Size = 20, Keyed = true, Lifetime = float.MaxValue };
        public static readonly ParticleDefinition FrogHopping = new ParticleDefinition {
            Address = 0x476ab0, Page = 71, U = 0, V = 203, Width = 53, Height = 53, Frames = 1, FrameRate = 0, Loop = true,
            Size = 40, Oriented = true, Moving = true, Gravity = -2, Keyed = true, Lifetime = float.MaxValue };
        public const string FrogHopSound = "IG_316.wav", FrogLandSound = "IG_317.wav";

        // was: fx_spawn_falling_effect_at_named_rect (0x46c594) -> fx_pool10k_spawn_falling_effect_at_ground (0x475eb4):
        // a sitting frog at the rect centre, ground + 20.
        public FxParticle Frog(float x, float y, IGroundHeight ground)
        {
            return Entry(FrogSitting, x, y, GroundAt(ground, (int)x, (int)y) + 20);
        }

        // fx_pool10k_cb5c_rest_then_hop_near_player (0x476ab0): more than 256 from the hero on x or y it hops only when
        // trunc(rand*1000/32768) <= dt; near him on every update. The hop: velocity (rand 41 - 20, rand 41 - 20, rand 25),
        // 1 in 1000 IG_316.wav.
        void FrogRest(FxParticle p, float dt)
        {
            double dx = p.X - (int)PlayerPosition.X, dy = p.Y - (int)PlayerPosition.Y;
            if (Math.Abs(dx) > 256 || Math.Abs(dy) > 256) {
                if (Roll(1000) > dt) return;
            }
            p.Vx = Roll(41) - 20;
            p.Vy = Roll(41) - 20;
            p.Vz = Roll(25);
            p.Definition = FrogHopping;
            p.Size = 40;
            if (Roll(1000) == 0)
                Sounds.Add(new SoundRequest { Name = FrogHopSound, X = p.X, Y = p.Y });
        }

        // fx_pool10k_cb54_land_plus20_settle_rare_sound (0x476500): below ground + 20 it sits there again (1 in 1000
        // IG_317.wav); then fx_missile_hit_check_ground: below the bare ground it dies.
        bool FrogLand(FxParticle p, IGroundHeight ground)
        {
            int h = GroundAt(ground, p.X, p.Y) + 20;
            if (!(p.Height >= h)) {
                p.Definition = FrogSitting;
                p.Vx = p.Vy = p.Vz = 0;
                p.Height = h;
                p.Size = 20;
                if (Roll(1000) == 0)
                    Sounds.Add(new SoundRequest { Name = FrogLandSound, X = p.X, Y = p.Y });
            }
            return (int)(p.Height - GroundAt(ground, p.X, p.Y)) < 0;
        }

        // ---- the creatures' per-update callbacks ----

        bool CreatureStep(FxParticle p, float dt, IGroundHeight ground)
        {
            ParticleDefinition d = p.Definition;
            if (d == BeetleFall) { BeetleLand(p, ground); return false; }
            if (d == BeetleLanded) {
                // fx_missile_hit_check_ground (the bite is CombatSystem's): below the ground it dies
                if ((int)(p.Height - GroundAt(ground, p.X, p.Y)) < 0) return true;
                BeetleWander(p, dt);
                BeetleCorners(p, ground);
                return false;
            }
            if (d == BeetleSquashed) { p.Countdown -= dt; return 0 > p.Countdown; }
            if (d == HiveLeader) { HiveLeaderStep(p, dt, ground); return false; }
            if (d == HiveBee) {
                int i = p.Variant & (HiveBees - 1);
                HiveChase(p, HiveTable[i / 2], 1.0 / ((i & 7) + 3));
                return false;
            }
            if (d.Address == 0x4749ec) { FlyStep(p, dt, ground, false); FireflyFrame(p, dt); return false; }
            if (d.Address == 0x474afc) { FlyStep(p, dt, ground, true); FrameBounce(p, dt, 8); return false; }
            if (d == FrogSitting) { FrogRest(p, dt); return false; }
            if (d == FrogHopping) return FrogLand(p, ground);
            return false;
        }

        void CreatureDied(FxParticle p, IGroundHeight ground)
        {
        }
    }
}
