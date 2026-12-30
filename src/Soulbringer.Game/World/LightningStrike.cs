// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Atmosphere;
using Soulbringer.Character;
using Soulbringer.Maths;

namespace Soulbringer.World
{
    // FX_Obelisk: a jagged bolt from 3000 above the ground down onto a point, a screen-wide flash and thunder
    // (docs/mechanics/doves.md E); also the cart arcs and the thunderstorm's bolts. All three fill their segments with
    // the same fx-pool sparks: one of the eight page-87 variants 0x20941bc + n * 0x24, size 40 (+0x44), timer 5 ticks
    // of the real 30 ms effect clock (+0x48, +0x5c misc_float_timer_tick_expired 0x47c920 at g_frame_dt), no motion
    // (+0x50 is the no-op 0x468f50; the stored velocity only orients the sprite in the draw 0x4f5a90).
    // was: fx_spawn_lightning_strike_at_named_rect (0x525134)
    public class LightningStrike
    {
        public const int ThunderSound = 0x2d8;     // wavs.dat index
        public const float Height = 3000.0f;       // 0x3689568
        public const float WeatherHeight = 2000.0f;
        public const float Spacing = 60.0f;        // 1 / 0.016666 (0x3689590)
        public const float Drift = 0.01f;          // 0x36895a0 / 0x36895b0: the orientation vector, not a motion
        public const float Life = 5.0f;            // fx pool +0x48 (0x40a00000)
        public const float Size = 40.0f;           // fx pool +0x44 (0x42200000)
        public const int FlashTicks = 3;

        public class Spark
        {
            public Vec3 Position;      // x, y, z (map units, z = height)
            public Vec3 Velocity;      // segment direction * 0.01 (sprite orientation only)
            public float Age;          // ticks
            public int Variant;        // 0..7 (sprite variant 0x20941bc + n * 0x24)
        }

        public readonly Vec3[] Points = new Vec3[11];
        public readonly List<Spark> Sparks = new List<Spark>();
        public float Age;
        public bool Flash;         // FX_Obelisk only: the screen-wide flash (cart arcs and weather bolts have none)
        public float X, Y;

        public bool Done
        {
            get { return Age >= Life; }
        }

        // The original sets the shade of every visible cell to 0x7f once, at the spawn; the rebuild holds it for
        // FlashTicks of the light grid.
        public bool Flashing
        {
            get { return Flash && Age < FlashTicks; }
        }

        public static LightningStrike At(float cx, float cy, float ground, CrtRandom rand)
        {
            LightningStrike s = Bolt(cx, cy, (int)ground, Height, rand);
            s.Flash = true;
            return s;
        }

        // A bolt straight down from `height` above the ground at (x, y): the nine inner points jittered x/y +-128 and
        // z -100..+155, each segment filled with a spark at t = 0, 1, .. while t <= length / 60 (do/while: at least
        // one; a NaN length is skipped). Shared by 0x525134 (3000) and 0x566410 (2000).
        static LightningStrike Bolt(float x, float y, int ground, float height, CrtRandom rand)
        {
            LightningStrike s = new LightningStrike();
            s.X = x;
            s.Y = y;
            float top = ground + height;
            float drop = ground - top;
            for (int i = 0; i <= 10; i++)
            {
                float f = i * 0.1f;
                Vec3 p = new Vec3(x, y, f * drop + top);
                if (i != 0 && i != 10)
                {
                    p.X += (int)(rand.Next() * 256.0f / 32768.0f) - 128;
                    p.Y += (int)(rand.Next() * 256.0f / 32768.0f) - 128;
                    p.Z += (int)(rand.Next() * 256.0f / 32768.0f) - 100;
                }
                s.Points[i] = p;
            }
            for (int i = 0; i < 10; i++)
            {
                Vec3 a = s.Points[i];
                Vec3 d = VecMath.Sub(s.Points[i + 1], a);
                float length = VecMath.Length(d) / Spacing;
                if (!(length >= 0))
                    continue;
                Vec3 step = VecMath.Scale(d, 1.0f / length);
                Vec3 vel = VecMath.Scale(d, Drift);
                Vec3 p = a;
                float t = 0;
                bool more;
                do
                {
                    Spark sp = new Spark();
                    sp.Position = p;
                    sp.Velocity = vel;
                    sp.Variant = (int)(rand.Next() * 8.0f / 32768.0f);
                    s.Sparks.Add(sp);
                    t += 1;
                    more = length >= t;
                    p = VecMath.Add(p, step);
                } while (more);
            }
            return s;
        }

        // was: fx_pool10k_spawn_jagged_arc_to_xform (0x48d894), shatter callback (0x51e7d0).
        // No screen flash, five 30ms ticks, 40-unit sprite, page 87, eight random variants.
        public static LightningStrike CartArc(Vec3 start, Vec3 end, CrtRandom rand)
        {
            LightningStrike arc = new LightningStrike();
            arc.X = end.X; arc.Y = end.Y;
            Vec3 delta = VecMath.Sub(end, start);
            for (int i = 0; i <= 10; i++)
            {
                Vec3 p = VecMath.Add(start, VecMath.Scale(delta, i * 0.1f));
                if (i != 0 && i != 10)
                {
                    p.X += (int)(rand.Next() * 256.0f / 32768) - 128;
                    p.Y += (int)(rand.Next() * 256.0f / 32768) - 128;
                    p.Z += (int)(rand.Next() * 256.0f / 32768) - 128;
                }
                arc.Points[i] = p;
            }
            for (int i = 0; i < 10; i++)
            {
                Vec3 d = VecMath.Sub(arc.Points[i+1], arc.Points[i]);
                float count = VecMath.Length(d) / 60;
                if (count == 0) continue;
                Vec3 step = VecMath.Scale(d, 1/count);
                Vec3 p = arc.Points[i];
                for (int k = 0; k <= count; k++)
                {
                    arc.Sparks.Add(new Spark { Position = p, Velocity = VecMath.Scale(d, 0.01f), Variant = (int)(rand.Next()*8.0f/32768) });
                    p = VecMath.Add(p, step);
                }
            }
            return arc;
        }

        // The thunderstorm's bolt (weather channel 2 above density 7): straight down from 2000 above the ground.
        // was: fx_lightning_random_flash_or_strike (0x566410)
        public static LightningStrike WeatherBolt(float x, float y, int ground, CrtRandom rand)
        {
            return Bolt(x, y, ground, WeatherHeight, rand);
        }

        // Ticks of the real 30 ms effect clock; the sparks do not move.
        public void Update(float ticks)
        {
            Age += ticks;
            foreach (Spark sp in Sparks)
                sp.Age += ticks;
        }
    }
}
