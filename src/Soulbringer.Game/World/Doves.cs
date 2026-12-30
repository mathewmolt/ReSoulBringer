// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Atmosphere;

namespace Soulbringer.World
{
    // One dove record (g_dove_table, 0x54 bytes; docs/mechanics/doves.md A). Positions are map units, z = height.
    public class Dove
    {
        public string Name;
        public int X, Y, Z;                 // +0 / +4 / +8
        public int TargetX, TargetY, TargetZ;   // +0xc / +0x10 / +0x14 (anchor, circle centre)
        public float Heading;               // +0x18
        public float Mode;                  // +0x1c: pi/8 placed, 8 circle-on-arrival, orbit phase, target heading
        public float Rate;                  // +0x20: turn rate (state 4) / orbit radius (state 5)
        public byte State;                  // +0x24
        public int Countdown;               // +0x28
        public float Wing;                  // +0x2c
        public float FlapRate;              // +0x30

        public bool Flying
        {
            get { return State == 0; }
        }

        // Drawn with the flapping body + wings (states 0, 3, 5), else the sitting model. was: dove_draw_all (0x477d80)
        public bool Flapping
        {
            get { return State == 0 || State == 3 || State == 5; }
        }
    }

    // The level's doves: the script commands PlaceDove / MoveDove / CircleDove / RemoveDove, the FLYING- query and the
    // per-tick update (docs/mechanics/doves.md). Cleared on every level load (level_finish_load_and_init 0x58f810).
    public class DoveFlock
    {
        public const float Pi = 3.1412598f;          // the original's pi
        public const float TwoPi = 6.2825196f;
        public const float QuarterPi = 0.785315f;    // 0x3f490a67
        public const float EighthPi = 0.392657f;     // 0x3ec90a67
        public const float SixteenthPi = 0.196329f;  // 0x3e490a67
        public const float ThirtySecondPi = 0.0981644f;   // 0x3dc90a67
        public const float CircleMode = 8.0f;        // 0x367d1b0 / 0x367d1b4
        public const float FlySpeed = 16.0f;         // units per tick (0x367d158 / 0x367d160)
        public const float ClimbRate = 10.0f;        // 0x367d168
        public const float WingLimit = 1.2565039f;   // 0x367d048 / 0x367d058
        public const float OrbitRadius = 256.0f;     // 0x367ce48
        public const double OrbitRate = 0.09816436875;   // 0x367ce50

        public readonly List<Dove> Doves = new List<Dove>();
        readonly IGroundHeight ground;
        readonly int maxX, maxY;
        readonly CrtRandom rand;

        public DoveFlock(IGroundHeight ground, int mapWidth, int mapHeight, uint seed = 1)
        {
            this.ground = ground;
            maxX = (mapWidth - 2) * 256;
            maxY = (mapHeight - 2) * 256;
            rand = new CrtRandom(seed);
        }

        public Dove Find(string name)
        {
            foreach (Dove d in Doves)
            {
                if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            return null;
        }

        int Ground(int x, int y)
        {
            return ground == null ? 0 : (int)ground.GroundHeight(Clamp(x, maxX), Clamp(y, maxY));
        }

        static int Clamp(int v, int max)
        {
            return v < 0 ? 0 : v > max ? max : v;
        }

        // rand() * scale / 32768, truncated (the original's FILD/FMUL/FMUL then truncation)
        int Rand(float scale)
        {
            return (int)(rand.Next() * scale * (1.0f / 32768.0f));
        }

        // PlaceDove: a new record at (x, y), sitting and flapping in place. was: dove_spawn_at_ground (0x47bdbc)
        public Dove Place(string name, int x, int y)
        {
            Dove d = new Dove();
            d.Name = name;
            d.X = x;
            d.Y = y;
            d.Z = Ground(x, y) + 10;
            d.TargetX = d.X;
            d.TargetY = d.Y;
            d.TargetZ = d.Z;
            d.Heading = 0;
            d.Wing = 0;
            d.State = 3;
            d.Countdown = Rand(100);
            d.Mode = EighthPi;
            d.Rate = ThirtySecondPi;
            d.FlapRate = QuarterPi;
            Doves.Add(d);
            return d;
        }

        // MoveDove: fly to (x, y), ground + 10; the mode is kept. was: dove_move_to_map_position (0x4775b8)
        public bool Move(string name, int x, int y)
        {
            Dove d = Find(name);
            if (d == null)
                return false;
            d.TargetX = x;
            d.TargetY = y;
            d.TargetZ = Ground(x, y) + 10;
            d.FlapRate = QuarterPi;
            d.State = 0;
            return true;
        }

        // CircleDove: fly to (x, y) at ground + 10 + dz and circle there. was: dove_circle_at_map_position (0x476ecc),
        // dove_circle (0x4774fc)
        public bool Circle(string name, int x, int y, int dz)
        {
            Dove d = Find(name);
            if (d == null)
                return false;
            d.TargetX = x;
            d.TargetY = y;
            d.TargetZ = Ground(x, y) + 10 + dz;
            d.FlapRate = QuarterPi;
            d.State = 0;
            d.Mode = CircleMode;
            return true;
        }

        // RemoveDove: the last record takes the slot. was: misc_remove_named_record_by_name (0x476e34)
        public bool Remove(string name)
        {
            for (int i = 0; i < Doves.Count; i++)
            {
                if (string.Equals(Doves[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    Doves[i] = Doves[Doves.Count - 1];
                    Doves.RemoveAt(Doves.Count - 1);
                    return true;
                }
            }
            return false;
        }

        // FLYING-name: state 0 only; a name with no dove counts as flying. was: script_query_flying_handler (0x5f12b0)
        public bool IsFlying(string name)
        {
            Dove d = Find(name);
            return d == null || d.State == 0;
        }

        // Whole 30 ms ticks of game time (g_frame_dt = 0x355912c = 1 per step). was: dove_update_all (0x478300)
        public void Update(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                for (int i = 0; i < Doves.Count; i++)
                    Step(Doves[i]);
            }
        }

        void Step(Dove d)
        {
            switch (d.State)
            {
                case 0:
                    Flap(d);
                    FlyToTarget(d);
                    break;
                case 1:
                    Walk(d);
                    Countdown(d);
                    break;
                case 2:
                    d.Z = Ground(d.X, d.Y) + 10;   // dove_snap_z_to_terrain (0x479c74)
                    Countdown(d);
                    break;
                case 3:
                    Flap(d);
                    Countdown(d);
                    break;
                case 4:
                    {
                        // the original wraps the rate (+0x20), not the heading
                        float r = d.Rate;
                        d.Heading += r;
                        while (r < 0) { r += TwoPi; d.Rate = r; }
                        while (r >= TwoPi) { r -= TwoPi; d.Rate = r; }
                        if (Math.Abs(d.Heading - d.Mode) < 0.1963287375f)
                            NextState(d);
                        Countdown(d);
                    }
                    break;
                case 5:
                    Flap(d);
                    Orbit(d);
                    break;
            }
        }

        // was: dove_update_wing_flap (0x479bf4)
        static void Flap(Dove d)
        {
            d.Wing += d.FlapRate;
            if (d.Wing > WingLimit)
            {
                d.Wing = WingLimit;
                d.FlapRate = -d.FlapRate;
            }
            else if (d.Wing < -WingLimit)
            {
                d.Wing = -WingLimit;
                d.FlapRate = -d.FlapRate;
            }
        }

        // was: misc_slot_countdown_step
        void Countdown(Dove d)
        {
            d.Countdown -= 1;
            if (d.Countdown < 1)
                NextState(d);
        }

        // was: dove_update_fly_to_target (0x47a914)
        void FlyToTarget(Dove d)
        {
            int dx = d.X - d.TargetX, dy = d.Y - d.TargetY;
            int dist = (int)Math.Sqrt((double)dx * dx + (double)dy * dy);
            if (dist < 25)
            {
                Arrive(d);
                return;
            }
            int g = Ground(d.X, d.Y);
            if (dist >= 512)
            {
                if (d.Z - g < 512)
                    d.Z = (int)(d.Z + ClimbRate);
            }
            else
            {
                double t = dist * (1.0 / 512);
                double z = t * d.Z + (1.0 - t) * d.TargetZ;
                if (d.Z < z)
                    z = d.Z;
                int zi = (int)z;
                if (zi <= g + 10)
                    zi = g + 10;
                d.Z = zi;
            }
            float h = (float)Math.Atan2(d.TargetX - d.X, d.TargetY - d.Y);
            float turn = Math.Abs(h - d.Heading);
            if (turn > 3.0412598f && dist < 64)
            {
                Arrive(d);
                return;
            }
            d.Heading = h;
            d.X = Clamp((int)(d.X + Math.Sin(h) * FlySpeed), maxX);
            d.Y = Clamp((int)(d.Y + Math.Cos(h) * FlySpeed), maxY);
        }

        // was: dove_step_state (0x47bce4)
        void Arrive(Dove d)
        {
            d.X = d.TargetX;
            d.Y = d.TargetY;
            d.Z = d.TargetZ;
            if (d.Mode < CircleMode)
            {
                NextState(d);
                return;
            }
            if (d.Mode != CircleMode)
                return;
            d.State = 5;
            d.Rate = 0;
            d.FlapRate = SixteenthPi;
            d.Mode = 0;
        }

        // was: dove_update_circle_orbit (state 5 of dove_update_all)
        static void Orbit(Dove d)
        {
            d.Rate += 2;
            if (d.Rate > OrbitRadius)
                d.Rate = OrbitRadius;
            double phase = OrbitRate + d.Mode;
            while (phase > TwoPi)
                phase -= TwoPi;
            d.Mode = (float)phase;
            double h = TwoPi - phase;
            if (h > TwoPi)
                h -= TwoPi;
            d.Heading = (float)h;
            d.X = (int)(d.TargetX + Math.Cos(d.Mode) * d.Rate);
            d.Y = (int)(d.TargetY + Math.Sin(d.Mode) * d.Rate);
            d.Z = d.TargetZ;
        }

        // was: dove_update_ground_walk (0x47a0d4)
        void Walk(Dove d)
        {
            int nx = (int)(d.X + Math.Sin(d.Heading) * 5.0);
            int ny = (int)(d.Y + Math.Cos(d.Heading) * 5.0);
            double away = Math.Sqrt((double)(d.TargetX - nx) * (d.TargetX - nx) + (double)(d.TargetY - ny) * (d.TargetY - ny));
            if (away > 256.0)
            {
                d.Heading = (float)Math.Atan2(d.TargetX - d.X, d.TargetY - d.Y);
                nx = (int)(d.X + Math.Sin(d.Heading) * 10.0);
                ny = (int)(d.Y + Math.Cos(d.Heading) * 10.0);
            }
            nx = Clamp(nx, maxX);
            ny = Clamp(ny, maxY);
            int g = Ground(nx, ny) + 20;
            if (Math.Abs(d.Z - g) > 50)
                return;
            d.X = nx;
            d.Y = ny;
            d.Z = g;
        }

        // was: dove_choose_next_state (0x478f94)
        void NextState(Dove d)
        {
            if (d.State == 5)
                d.State = 0;
            else
                d.State = (byte)(1 + Rand(4));
            switch (d.State)
            {
                case 0:
                    PickRandomTarget(d);
                    break;
                case 1:
                    d.Countdown = Rand(500);
                    break;
                case 2:
                    d.Countdown = Rand(100);
                    break;
                case 3:
                    d.FlapRate = QuarterPi;
                    d.Countdown = Rand(25);
                    break;
                case 4:
                    d.Countdown = Rand(50);
                    int a = Rand(6282);
                    int n = Rand(32);
                    d.Rate = (a / 1000 - Pi) / (n + 32);
                    d.Mode = Rand(6282) / 1000;
                    break;
            }
        }

        // was: dove_pick_random_target (0x479554)
        void PickRandomTarget(Dove d)
        {
            int x = Clamp(d.X + Rand(14096) - 7048, maxX);
            int y = Clamp(d.Y + Rand(14096) - 7048, maxY);
            d.TargetX = x;
            d.TargetY = y;
            d.TargetZ = Ground(x, y) + 10;
            d.FlapRate = QuarterPi;
            d.State = 0;
        }
    }
}
