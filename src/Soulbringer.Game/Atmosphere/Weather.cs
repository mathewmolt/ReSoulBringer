// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;

namespace Soulbringer.Atmosphere
{
    // Weather (docs/mechanics/atmosphere.md). Five particle channels driven by script commands, each eased to a
    // density target, plus a wind vector:
    //   1 snow  (CueSnow): flakes 1500 above the look-at point B, falling 5 per tick, ground marks;
    //   2 rain  (CueRain): drops falling 25 per tick, a splash where they land; above density 7 a thunderstorm;
    //   3 hail  (CueHail): stones falling 50 per tick that hop when they land;
    //   4 mist  (CueMist): short streaks in the air drifting with a quarter of the wind;
    //   5 sand  (CueSand): grains sliding over the ground with the wind, sometimes lifted.
    // Particles live in the view window around B and wrap around it. Time is in the original's ticks (30 ms, g_frame_dt).
    // was: fx_weather_update (0x49bd50), fx_update_all_pools (0x4dfc10)
    public class Weather
    {
        public const double TickSeconds = 0.03;
        public const float SpawnHeight = 1500.0f;       // 0x367f70c / 0x367f754 / 0x367f794
        public const float FallPerTick = -5.0f;          // snow vel_z
        public const float RainFallPerTick = -25.0f;     // rain vel_z
        public const float HailFallPerTick = -50.0f;     // hail vel_z
        public const double DensityPerCellSq = 0.01;     // 0x367f6e0 / 738 / 780 / 7c0: particles per tick per level per cell^2
        public const double SandPerCellSq = 0.002;       // 0x367f7d8
        public const float MinFramesPerSecond = 10.0f;   // 0x367f6e8..: nothing spawns at 10 fps or less
        public const float FramesPerTick = 0.5f;         // snow arg_3c
        public const int FrameCount = 16;                // snow type byte 0x10
        public const float SplatScale = 1.5f;            // 0x368d720
        public const float SplatShrinkPerTick = 1.0f / 7.0f;   // 0x368d7f0..808
        public const int MaxParticles = 10000;           // g_fx_pool10k
        public const float ThunderstormDensity = 7.0f;   // 0x367f724: rain above this rolls lightning
        public const int ThunderSound = 0x12;            // wavs.dat 18 WAV_LIGHTNING (IG_268.wav)
        public const string RainLoop = "rain.wav";       // wavs.dat 23 WAV_WS_RAIN4, name record 0x1ffe2b0
        public const string WindLoop = "wind.wav";       // wavs.dat 28 WAV_WS_WIND4, name record 0x1ffe350

        // CueSnow level -> density. was: misc_set_scalar_transition_preset_e (0x55fd08)
        public static readonly float[] SnowLevels = { 0.0f, 0.1f, 0.5f, 1.0f, 1.5f, 2.0f };
        // CueRain / CueHail / CueSand level -> density. was: misc_set_scalar_transition_preset_d (0x55fc28),
        // _c (0x55fb48), misc_set_scalar_transition_preset (0x55f8f8)
        public static readonly float[] RainLevels = { 0.0f, 0.5f, 1.0f, 2.0f, 4.0f, 8.0f };
        // CueMist level -> density. was: misc_set_scalar_transition_preset_b (0x55f9d8)
        public static readonly float[] MistLevels = { 0.0f, 0.25f, 0.5f, 1.0f, 3.0f, 6.0f };
        // CueWind level -> speed in units per tick. was: misc_set_polar_vector_by_level (0x55fabc)
        public static readonly int[] WindLevels = { 0, 5, 10, 20, 30, 50 };

        public byte[] RegionEnabled = new byte[8];    // SetWeather b0..b7, 0x2093454: weather on in region i
        public EasedValue Snow = new EasedValue();    // channel 1 density, 0x209345c
        public EasedValue Rain = new EasedValue();    // channel 2, 0x209346c
        public EasedValue Hail = new EasedValue();    // channel 3, 0x209347c
        public EasedValue Mist = new EasedValue();    // channel 4, 0x209348c
        public EasedValue Sand = new EasedValue();    // channel 5, 0x209349c
        public EasedValue WindX = new EasedValue();   // 0x20934ac / target 0x20934b4
        public EasedValue WindY = new EasedValue();   // 0x20934b0 / target 0x20934b8
        public float WindSpeed;                       // 0x20934c8 (= 0x20934c0): |wind| after the last ease
        public float SandHover;                       // 0x20934c4: 6 x |wind|, the height lifted sand floats at
        public List<SnowFlake> Flakes = new List<SnowFlake>();
        public List<SnowSplat> Splats = new List<SnowSplat>();
        public List<WeatherParticle> Particles = new List<WeatherParticle>(1024);
        // 0x2093450: this region's byte at the last update. 1: weather runs; 0: the weather particles (+0x40 = 0xff)
        // stand still and are not drawn; 2 (set by spell 0x10d): they move and draw, but nothing new spawns.
        public int Enable;
        public bool Active;                           // Enable == 1
        public int RangeCells = DistanceFade.DefaultRangeCells;   // 0x6b8140
        public float FramesPerSecond = 20.0f;         // 0x6b83c8 (start value, misc_init_defaults 0x67c870)
        public bool OneSecond;                        // ONESEC this frame (0x6b8518); consumed by Update
        public int SandVariant;                       // 0x34fa100: sand sprite 0..4 (console `mdrop` cycles it)
        public bool ForceStrike;                      // rebuild dev console `lightning`: the storm's strike at the next update
        // Lightning of the last update, for the host to apply: Flash 1 = visible cell shades +10, 2 = all 0x7f;
        // NewStrikes: bolts to add to the effect list (thunder at their X, Y).
        public int Flash;
        public List<LightningStrike> NewStrikes = new List<LightningStrike>();
        float snowCarry, rainCarry, hailCarry, mistCarry, sandCarry;   // 0x2093468 / 478 / 488 / 498 / 4a8
        CrtRandom random = new CrtRandom(1);

        // UpdateWeather: weather on in region 0 (outdoors) only. was: misc_reset_8_bytes_flag (0x67d0f0)
        public void UpdateWeather()
        {
            for (int i = 0; i < RegionEnabled.Length; i++)
                RegionEnabled[i] = 0;
            RegionEnabled[0] = 1;
        }

        // CueSnow level duration (level 0..5, duration in ~seconds).
        public void CueSnow(int level, int duration)
        {
            if (level < 0 || level >= SnowLevels.Length)
                return;
            Snow.Cue(SnowLevels[level], duration);
        }

        public void CueRain(int level, int duration)
        {
            if (level < 0 || level >= RainLevels.Length)
                return;
            Rain.Cue(RainLevels[level], duration);
        }

        public void CueHail(int level, int duration)
        {
            if (level < 0 || level >= RainLevels.Length)
                return;
            Hail.Cue(RainLevels[level], duration);
        }

        public void CueMist(int level, int duration)
        {
            if (level < 0 || level >= MistLevels.Length)
                return;
            Mist.Cue(MistLevels[level], duration);
        }

        public void CueSand(int level, int duration)
        {
            if (level < 0 || level >= RainLevels.Length)
                return;
            Sand.Cue(RainLevels[level], duration);
        }

        // CueWind level angle duration: angle in degrees, the direction the wind blows towards; 90 = +x (east),
        // 180 = +y (south). was: misc_set_polar_vector (0x4c5f3c), misc_move_vec_ease_update (0x560210)
        public void CueWind(int level, int angle, int duration)
        {
            if (level < 0 || level >= WindLevels.Length)
                return;
            double a = (angle - 90) * 0.017451443333333334;   // 0x36812c8 (pi/180, slightly short)
            int r = WindLevels[level];
            WindX.Cue((float)(r * Math.Cos(a)), duration);
            WindY.Cue((float)(r * Math.Sin(a)), duration);
        }

        // Level load: the effect pool is emptied (the channel levels, wind and region bytes stay, as in the original).
        public void ClearParticles()
        {
            Flakes.Clear();
            Splats.Clear();
            Particles.Clear();
            NewStrikes.Clear();
            Flash = 0;
        }

        public int ParticleCount()
        {
            return Flakes.Count + Splats.Count + Particles.Count;
        }

        // One frame. bx/by/bz = look-at point B; region = current region index (0x2a988b8). The pool pass runs first
        // with the enable byte of the previous frame (fx_update_all_pools: update_pool10k, then fx_weather_update).
        public void Update(double ticks, float bx, float by, float bz, int region, MapWindow window, IGroundHeight ground)
        {
            bool oneSecond = OneSecond;
            OneSecond = false;
            Flash = 0;
            if (Enable != 0)
            {
                StepFlakes(ticks, window, ground);
                StepSplats(ticks);
                StepParticles(ticks, window, ground);
            }
            Enable = region >= 0 && region < RegionEnabled.Length ? RegionEnabled[region] : 0;
            Active = Enable == 1;
            if (!Active)
                return;
            bool spawn = FramesPerSecond > MinFramesPerSecond;
            SpawnSnow(ticks, bx, by, bz, spawn);
            // The thunderstorm roll reads the rain density before this frame's ease.
            if (Rain.Current > ThunderstormDensity && oneSecond)
            {
                if ((int)(random.Next() * 8.0 * (1.0 / 32768.0)) == 1)
                    Lightning(bx, by, ground);
            }
            if (ForceStrike)
            {
                ForceStrike = false;
                Strike(bx, by, ground);
            }
            SpawnRain(ticks, bx, by, bz, spawn);
            SpawnHail(ticks, bx, by, bz, spawn);
            SpawnMist(ticks, bx, by, window, ground, spawn);
            SpawnSand(ticks, bx, by, ground, spawn);
            WindX.Step(ticks, true);
            WindY.Step(ticks, true);
            WindSpeed = (float)Math.Sqrt((double)WindX.Current * WindX.Current + (double)WindY.Current * WindY.Current);
            SandHover = 6.0f * WindSpeed;   // 0x368d2bc
        }

        // n = dt * k * density * R^2 + carry: the whole part spawns (only above 10 fps), the fraction is carried.
        int Count(double ticks, double perCellSq, float density, ref float carry, bool spawn)
        {
            double r = RangeCells;
            double d = ticks * perCellSq * density * r * r + carry;
            int n = (int)d;
            carry = (float)(d - n);
            return spawn ? n : 0;
        }

        // Random offset 0 .. R*512 across the window. was: crt_rand() * (R << 9) / 32768
        int AreaRoll()
        {
            return (int)(random.Next() * (double)(RangeCells << 9) * (1.0 / 32768.0));
        }

        int Roll(float span)
        {
            return (int)(random.Next() * (double)span * (1.0 / 32768.0));
        }

        bool PoolFull()
        {
            return ParticleCount() >= MaxParticles;
        }

        void SpawnSnow(double ticks, float bx, float by, float bz, bool spawn)
        {
            Snow.Step(ticks, false);
            int n = Count(ticks, DensityPerCellSq, Snow.Current, ref snowCarry, spawn);
            float half = RangeCells << 8;
            for (int i = 0; i < n && !PoolFull(); i++)
            {
                int rx = AreaRoll();
                int ry = AreaRoll();
                random.Next();   // vel x draw (overwritten by the wind every tick)
                random.Next();   // vel y draw
                int rl = Roll(10.0f);
                SnowFlake f = new SnowFlake();
                f.X = (int)(rx + bx - half);
                f.Y = (int)(ry + by - half);
                f.Z = (int)(SpawnHeight + bz);
                f.VelZ = FallPerTick;
                f.Size = rl + 10;
                Flakes.Add(f);
            }
        }

        // Channel 2: a drop of size 22..26 at B.z + 1500, falling 25 per tick, frame 0 of the rain records 0x2b913c0.
        void SpawnRain(double ticks, float bx, float by, float bz, bool spawn)
        {
            Rain.Step(ticks, false);
            int n = Count(ticks, DensityPerCellSq, Rain.Current, ref rainCarry, spawn);
            float half = RangeCells << 8;
            for (int i = 0; i < n && !PoolFull(); i++)
            {
                int rx = AreaRoll();
                int ry = AreaRoll();
                int rl = Roll(5.0f);
                WeatherParticle p = new WeatherParticle();
                p.Kind = WeatherParticleKind.RainDrop;
                p.X = (int)(rx + bx - half);
                p.Y = (int)(ry + by - half);
                p.Z = (int)(SpawnHeight + bz);
                p.VelZ = RainFallPerTick;
                p.Size = rl + 22;
                p.Fresh = true;
                Particles.Add(p);
            }
        }

        // Channel 3: a stone of size 12 at B.z + 1500, falling 50 per tick (record 0x2b916fc).
        void SpawnHail(double ticks, float bx, float by, float bz, bool spawn)
        {
            Hail.Step(ticks, false);
            int n = Count(ticks, DensityPerCellSq, Hail.Current, ref hailCarry, spawn);
            float half = RangeCells << 8;
            for (int i = 0; i < n && !PoolFull(); i++)
            {
                int rx = AreaRoll();
                int ry = AreaRoll();
                WeatherParticle p = new WeatherParticle();
                p.Kind = WeatherParticleKind.Hail;
                p.X = (int)(rx + bx - half);
                p.Y = (int)(ry + by - half);
                p.Z = (int)(SpawnHeight + bz);
                p.VelZ = HailFallPerTick;
                p.Size = 12;
                p.Fresh = true;
                Particles.Add(p);
            }
        }

        // Channel 4: a streak 0..1499 above the ground anywhere in the window, rising or sinking at up to the wind
        // speed, living 33 ticks. was: fx_spawn_ambient_particle_in_air (0x49d160)
        void SpawnMist(double ticks, float bx, float by, MapWindow window, IGroundHeight ground, bool spawn)
        {
            Mist.Step(ticks, false);
            int n = Count(ticks, DensityPerCellSq, Mist.Current, ref mistCarry, spawn);
            float half = RangeCells << 8;
            for (int i = 0; i < n && !PoolFull(); i++)
            {
                WeatherParticle p = new WeatherParticle();
                p.Kind = WeatherParticleKind.Mist;
                p.X = (float)(AreaRoll() + (double)bx - half);
                double y = AreaRoll() + (double)by - half;
                p.Y = (float)y;
                int h = Height(ground, (int)p.X, (int)y);
                p.Z = h + Roll(1500.0f);
                int spread = (int)(2.0f * WindSpeed);    // 0x367f89c
                p.VelZ = Roll(spread) - WindSpeed;
                p.Timer = 33.0f;
                p.Size = 3.0f;
                p.Width = 20.0f;
                p.Length = 1.5f;
                p.Fresh = true;
                Particles.Add(p);
            }
        }

        // Channel 5: a grain on the ground anywhere in the window, at rest, living 400 ticks (record 0x2b91918 +
        // 0x34fa100 * 0x24). was: fx_pool10k_spawn_ground_particle_near_camera (0x49da90)
        void SpawnSand(double ticks, float bx, float by, IGroundHeight ground, bool spawn)
        {
            Sand.Step(ticks, false);
            int n = Count(ticks, SandPerCellSq, Sand.Current, ref sandCarry, spawn);
            float half = RangeCells << 8;
            for (int i = 0; i < n && !PoolFull(); i++)
            {
                WeatherParticle p = new WeatherParticle();
                p.Kind = WeatherParticleKind.Sand;
                p.X = (float)(AreaRoll() + (double)bx - half);
                double y = AreaRoll() + (double)by - half;
                p.Y = (float)y;
                p.Z = Height(ground, (int)p.X, (int)y);
                p.Timer = 400.0f;
                p.Size = 5.0f;
                p.Width = 20.0f;
                p.Length = 1.5f;
                p.Variant = SandVariant;
                p.Fresh = true;
                Particles.Add(p);
            }
        }

        static int Height(IGroundHeight ground, int x, int y)
        {
            return (int)ground.GroundHeight(x, y);
        }

        // Thunderstorm tick (1 in 8 seconds above density 7): 2 in 3 nothing strikes, half of those brighten the visible
        // ground by 10; else every visible cell flashes full bright and a bolt strikes a random point within
        // 0x9c * R of B, with thunder there. was: fx_lightning_random_flash_or_strike (0x566410)
        void Lightning(float bx, float by, IGroundHeight ground)
        {
            if (Roll(3.0f) != 0)
            {
                if (Roll(2.0f) != 0)
                    Flash = Math.Max(Flash, 1);
                return;
            }
            Strike(bx, by, ground);
        }

        void Strike(float bx, float by, IGroundHeight ground)
        {
            Flash = 2;
            int reach = RangeCells * 0x138;
            int rx = Roll(reach);
            double x = rx + (double)bx - RangeCells * 0x9c;
            int ry = Roll(reach);
            double y = ry + (double)by - RangeCells * 0x9c;
            int xi = (int)x, yi = (int)y;
            int h = Height(ground, xi, yi);
            LightningStrike s = LightningStrike.WeatherBolt((float)x, (float)y, h, random);
            s.X = xi;
            s.Y = yi;
            NewStrikes.Add(s);
        }

        // Hands the last update's lightning to the play state: the flash on the visible cells' light (restored by the
        // next light pass, so it lasts a tick), the bolts to the effect list and their thunder (3D at the ground).
        public void ApplyLightning(MapWindow window, LightGrid lights, List<LightningStrike> strikes,
            List<Soulbringer.Play.SoundRequest> sounds)
        {
            if (Flash != 0 && lights != null)
            {
                for (int cy = window.MinY; cy <= window.MaxY && cy < lights.Height; cy++)
                {
                    for (int cx = window.MinX; cx <= window.MaxX && cx < lights.Width; cx++)
                    {
                        int i = cy * lights.Width + cx;
                        int v = Flash == 2 ? 0x7f : lights.Shade[i] + 10;
                        lights.Shade[i] = (sbyte)(v > 0x7f ? 0x7f : v);
                    }
                }
                lights.Revision++;
            }
            Flash = 0;
            for (int i = 0; i < NewStrikes.Count; i++)
            {
                LightningStrike s = NewStrikes[i];
                if (strikes != null)
                    strikes.Add(s);
                if (sounds != null)
                    sounds.Add(new Soulbringer.Play.SoundRequest { Index = ThunderSound, X = s.X, Y = s.Y });
            }
            NewStrikes.Clear();
        }

        // The ambient loop while the region has weather: rain.wav while it rains, otherwise wind.wav, with an ease-out
        // of the rain density / 8 or the wind speed / 60: 0.5 * (1 - (1 - x)^2), x clamped to 0..1.
        // was: snd_update_speed_sound (0x5a1680), misc_speed_ease_out_factor (0x5a1890)
        public bool AmbienceRaining()
        {
            return Rain.Current != 0;
        }

        public float AmbienceVolume()
        {
            float x = AmbienceRaining() ? 0.125f * Rain.Current : WindSpeed * 0.016666668f;
            if (x < 0) x = 0;
            if (x > 1) x = 1;
            float r = 1.0f - x;
            return (1.0f - r * r) * 0.5f;
        }

        // Integrate with the wind, wrap into the view window, kill on the ground (leaving a splat), animate.
        // was: fx_particle_integrate_global_drift (0x5678f0), fx_pool10k_cb54_hit_check_ground (0x4f8610),
        // map_wrap_xy_into_vis_cell_window (0x5686e0), misc_accum_wrap_by_period (0x4f6ef0)
        void StepFlakes(double ticks, MapWindow window, IGroundHeight ground)
        {
            float wx = WindX.Current, wy = WindY.Current;
            for (int i = Flakes.Count - 1; i >= 0; i--)
            {
                SnowFlake f = Flakes[i];
                f.X = (float)(f.X + wx * ticks);
                f.Y = (float)(f.Y + wy * ticks);
                f.Z = (float)(f.Z + f.VelZ * ticks);
                float h = ground.GroundHeight((int)f.X, (int)f.Y);
                if ((int)(f.Z - h) < 0)
                {
                    float s = f.Size * SplatScale;
                    SnowSplat sp = new SnowSplat();
                    sp.X0 = (int)(f.X - s);
                    sp.Y0 = (int)(f.Y - s);
                    sp.X1 = (int)(f.X + s);
                    sp.Y1 = (int)(f.Y + s);
                    sp.Frame = (int)f.Frame;
                    sp.Z = h;
                    Splats.Add(sp);
                    Flakes[i] = Flakes[Flakes.Count - 1];
                    Flakes.RemoveAt(Flakes.Count - 1);
                    continue;
                }
                window.Wrap(ref f.X, ref f.Y);
                f.Frame = (float)(f.Frame + ticks * FramesPerTick);
                while (f.Frame >= FrameCount)
                    f.Frame -= FrameCount;
                Flakes[i] = f;
            }
        }

        void StepSplats(double ticks)
        {
            float k = (float)(SplatShrinkPerTick * ticks);
            for (int i = Splats.Count - 1; i >= 0; i--)
            {
                SnowSplat s = Splats[i];
                s.X0 += k; s.Y0 += k; s.X1 -= k; s.Y1 -= k;
                if (s.X0 >= s.X1 || s.Y0 >= s.Y1)
                {
                    Splats[i] = Splats[Splats.Count - 1];
                    Splats.RemoveAt(Splats.Count - 1);
                    continue;
                }
                Splats[i] = s;
            }
        }

        // The pool pass over rain, hail, mist and sand: move (+0x50), then the ground test (+0x54), then the timer or
        // the window wrap (+0x58 / +0x5c); a particle the tests kill runs its death callback (+0x60), which for drops and
        // stones adds the splash / the hop. Entries added during the pass wait for the next one (+0x35).
        void StepParticles(double ticks, MapWindow window, IGroundHeight ground)
        {
            int i = 0;
            while (i < Particles.Count)
            {
                WeatherParticle p = Particles[i];
                if (p.Fresh)
                {
                    p.Fresh = false;
                    Particles[i] = p;
                    i++;
                    continue;
                }
                if (Step(ref p, ticks, window, ground))
                {
                    Particles[i] = p;
                    i++;
                    continue;
                }
                // killed: the last entry is copied over it and looked at next (a splash or hop just added is fresh)
                Particles[i] = Particles[Particles.Count - 1];
                Particles.RemoveAt(Particles.Count - 1);
            }
        }

        // One particle for `ticks`; false when it dies.
        bool Step(ref WeatherParticle p, double ticks, MapWindow window, IGroundHeight ground)
        {
            switch (p.Kind)
            {
                case WeatherParticleKind.RainDrop:
                case WeatherParticleKind.Hail:
                    return StepFalling(ref p, ticks, window, ground);
                case WeatherParticleKind.RainSplash:
                    return StepSplash(ref p, ticks);
                case WeatherParticleKind.HailBounce:
                    return StepBounce(ref p, ticks, ground);
                case WeatherParticleKind.Mist:
                    return StepMist(ref p, ticks, window, ground);
                case WeatherParticleKind.Sand:
                    return StepSand(ref p, ticks, window, ground);
            }
            return false;
        }

        // Drops and stones: x/y velocity = the wind every tick (0x5678f0), death below the ground (0x4f8610), wrapped
        // into the window (0x5686e0).
        bool StepFalling(ref WeatherParticle p, double ticks, MapWindow window, IGroundHeight ground)
        {
            p.VelX = WindX.Current;
            p.VelY = WindY.Current;
            p.X = (float)(p.X + p.VelX * ticks);
            p.Y = (float)(p.Y + p.VelY * ticks);
            p.Z = (float)(p.Z + p.VelZ * ticks);
            int h = Height(ground, (int)p.X, (int)p.Y);
            if ((int)(p.Z - h) < 0)
            {
                if (p.Kind == WeatherParticleKind.RainDrop)
                    Splash(p, ground);
                else
                    Hop(p, ground);
                return false;
            }
            window.Wrap(ref p.X, ref p.Y);
            return true;
        }

        // The splash of a drop: on the ground + 1, still, half the drop's size, record 1 of the rain set, gone after
        // two passes (its +0x48 goes 1 -> 0 -> -1, one per frame; per tick here).
        // was: fx_pool10k_cb60_kill_spawn_ground_mark (0x52db70), fx_pool10k_cb5c_ground_mark_life48_tick (0x5753e0)
        void Splash(WeatherParticle drop, IGroundHeight ground)
        {
            if (PoolFull())
                return;
            int x = (int)drop.X, y = (int)drop.Y;
            WeatherParticle p = new WeatherParticle();
            p.Kind = WeatherParticleKind.RainSplash;
            p.X = x;
            p.Y = y;
            p.Z = Height(ground, x, y) + 1;
            p.Size = (int)(drop.Size * 0.5);
            p.Timer = 1.0f;
            p.Fresh = true;
            Particles.Add(p);
        }

        bool StepSplash(ref WeatherParticle p, double ticks)
        {
            p.Timer = (float)(p.Timer - ticks);
            return p.Timer >= 0;
        }

        // A stone that lands hops: x/y -10..9, z 0..4 per tick, gravity -2, on for 64..319 ticks.
        // was: fx_pool10k_spawn_droplet_at_entry_ground (0x567bd0)
        void Hop(WeatherParticle stone, IGroundHeight ground)
        {
            if (PoolFull())
                return;
            int x = (int)stone.X, y = (int)stone.Y;
            WeatherParticle p = new WeatherParticle();
            p.Kind = WeatherParticleKind.HailBounce;
            p.X = x;
            p.Y = y;
            p.Z = Height(ground, x, y) + 1;
            p.VelX = Roll(20.0f) - 10;
            p.VelY = Roll(20.0f) - 10;
            p.VelZ = Roll(5.0f);
            p.AccZ = -2.0f;
            p.Size = (int)stone.Size;
            p.Timer = Roll(256.0f) + 64;
            p.Fresh = true;
            Particles.Add(p);
        }

        // Move with gravity (0x4681c0); on the ground the vertical speed reverses at half, and once it would rise slower
        // than 10 per tick the stone is gone (0x568de0); otherwise the timer (0x47c920).
        bool StepBounce(ref WeatherParticle p, double ticks, IGroundHeight ground)
        {
            p.X = (float)(p.X + p.VelX * ticks);
            p.Y = (float)(p.Y + p.VelY * ticks);
            p.Z = (float)(p.Z + p.VelZ * ticks);
            p.VelZ = (float)(p.VelZ + p.AccZ * ticks);
            int h = Height(ground, (int)p.X, (int)p.Y);
            int d = (int)(p.Z - h);
            if (d <= 0)
            {
                float vz = p.VelZ * -0.5f;
                p.VelZ = vz;
                p.Z = h - d;
                if (vz < 10.0f)
                    return false;
            }
            p.Timer = (float)(p.Timer - ticks);
            return p.Timer >= 0;
        }

        // Mist: x/y velocity = a quarter of the wind (0x5626b0), death below the ground, wrap, 33-tick timer.
        bool StepMist(ref WeatherParticle p, double ticks, MapWindow window, IGroundHeight ground)
        {
            p.VelX = 0.25f * WindX.Current;
            p.VelY = 0.25f * WindY.Current;
            p.X = (float)(p.X + p.VelX * ticks);
            p.Y = (float)(p.Y + p.VelY * ticks);
            p.Z = (float)(p.Z + p.VelZ * ticks);
            if ((int)(p.Z - Height(ground, (int)p.X, (int)p.Y)) < 0)
                return false;
            window.Wrap(ref p.X, ref p.Y);
            p.Timer = (float)(p.Timer - ticks);
            return p.Timer >= 0;
        }

        // Sand slides on the ground towards a third of the wind; where the ground drops away under it, 1 in 100 per
        // tick it is lifted and then floats towards the wind at 6 x |wind| above the ground until it touches down
        // again. The wrap keeps its height over the ground; 400-tick timer. The velocity blends and the 0.99 damping
        // run once per frame in the original; once per tick here.
        // was: fx_pool10k_cb50_slide_on_ground_until_lifted (0x565430),
        // fx_pool10k_cb50_drift_toward_ease_vec_hover_above_ground (0x564d20),
        // map_wrap_xy_into_vis_cell_window_keep_ground_offset (0x562c30)
        bool StepSand(ref WeatherParticle p, double ticks, MapWindow window, IGroundHeight ground)
        {
            double k = 0.01 * ticks;
            if (k > 1)
                k = 1;
            if (!p.Hovering)
            {
                p.X = (float)(p.X + p.VelX * ticks);
                p.Y = (float)(p.Y + p.VelY * ticks);
                p.VelX = (float)(p.VelX + (0.33333334f * WindX.Current - p.VelX) * k);
                p.VelY = (float)(p.VelY + (0.33333334f * WindY.Current - p.VelY) * k);
                int h = Height(ground, (int)p.X, (int)p.Y);
                if (!(p.Z > h))
                    p.Z = h;
                else if (!(Roll(100.0f) >= ticks))
                    p.Hovering = true;
            }
            else
            {
                p.X = (float)(p.X + p.VelX * ticks);
                p.Y = (float)(p.Y + p.VelY * ticks);
                p.Z = (float)(p.Z + p.VelZ * ticks);
                int h = Height(ground, (int)p.X, (int)p.Y);
                if (!(p.Z >= h))
                {
                    p.Z = h;
                    p.VelZ = 0;
                    p.Hovering = false;
                }
                double above = p.Z - h;
                double damp = Math.Pow(0.99, ticks);
                p.VelX = (float)(p.VelX + (WindX.Current - p.VelX) * k);
                p.VelY = (float)(p.VelY + (WindY.Current - p.VelY) * k);
                p.VelZ = (float)(p.VelZ + (SandHover - above) * k);
                p.VelY = (float)(p.VelY * damp);
                p.VelZ = (float)(p.VelZ * damp);
                p.VelX = (float)(p.VelX * damp);
            }
            WrapKeepingHeight(ref p, window, ground);
            p.Timer = (float)(p.Timer - ticks);
            return p.Timer >= 0;
        }

        static void WrapKeepingHeight(ref WeatherParticle p, MapWindow window, IGroundHeight ground)
        {
            float x = p.X, y = p.Y;
            window.Wrap(ref x, ref y);
            if (x != p.X)
            {
                int h0 = Height(ground, (int)p.X, (int)p.Y);
                int h1 = Height(ground, (int)x, (int)p.Y);
                p.X = x;
                p.Z = p.Z + (h1 - h0);
            }
            if (y != p.Y)
            {
                int h0 = Height(ground, (int)p.X, (int)p.Y);
                int h1 = Height(ground, (int)p.X, (int)y);
                p.Y = y;
                p.Z = p.Z + (h1 - h0);
            }
        }

        // UV rectangle (in 0..256 texels of page 68) of animation frame 0..15: 24x24 cells on a 32-texel grid,
        // frames 0..7 in the top row (v 4..28), 8..15 below (v 36..60).
        // was: map_edit_tile_uv_tables_init (0x685c60), records 0x2b91180, page tag 0x44
        public const int TexturePage = 0x44;
        public static void FrameUv(int frame, out int u0, out int v0, out int u1, out int v1)
        {
            int col = frame & 7;
            int row = frame >> 3;
            u0 = 4 + col * 32;
            u1 = 28 + col * 32;
            v0 = 4 + row * 32;
            v1 = 28 + row * 32;
        }

        // Sprite of a rain/hail/mist/sand particle: page and texel rectangle (map_edit_tile_uv_tables_init 0x685c60).
        //   rain drop   0x2b913c0 record 0: page 68 (0, 96)-(32, 128)    the streak
        //   rain splash 0x2b913e4 record 1: page 68 (32, 96)-(64, 128)   the splash
        //   hail        0x2b916fc (0x2b91600 record 7): page 68 (224, 64)-(256, 96)
        //   mist        0x2b91864: page 71 (202, 145)-(206, 157)
        //   sand        0x2b91918 + n * 0x24: page 71 (147 + 7n, 145)-(152 + 7n, 150)
        public const int StreakPage = 0x47;
        public static int SpriteUv(WeatherParticle p, out int u0, out int v0, out int u1, out int v1)
        {
            switch (p.Kind)
            {
                case WeatherParticleKind.RainDrop:
                    u0 = 0; v0 = 96; u1 = 32; v1 = 128;
                    return TexturePage;
                case WeatherParticleKind.RainSplash:
                    u0 = 32; v0 = 96; u1 = 64; v1 = 128;
                    return TexturePage;
                case WeatherParticleKind.Hail:
                case WeatherParticleKind.HailBounce:
                    u0 = 224; v0 = 64; u1 = 256; v1 = 96;
                    return TexturePage;
                case WeatherParticleKind.Mist:
                    u0 = 202; v0 = 145; u1 = 206; v1 = 157;
                    return StreakPage;
                default:
                    u0 = 147 + 7 * p.Variant; v0 = 145; u1 = 152 + 7 * p.Variant; v1 = 150;
                    return StreakPage;
            }
        }
    }
}
